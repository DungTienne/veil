using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels;

/// <summary>
/// The paste text page (F18): cleans the typed or pasted text automatically and shows the result with the
/// replacements highlighted. One <see cref="TextCleaner"/> serves the whole session, so pseudonyms stay the same
/// until "start over", also when the profile in use is changed or edited (the text is then cleaned again at once). Neither
/// the text nor any value from it is ever logged.
/// </summary>
public sealed partial class PasteTextViewModel : ViewModelBase, IDisposable
{
    private const int MaxListedAllowedValues = 3;

    private static readonly TimeSpan _defaultDebounce = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan _defaultCopiedNoticeDuration = TimeSpan.FromSeconds(2);

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _characterCountFormat = CompositeFormat.Parse(Strings.PasteText_CharacterCount_Format);
    private static readonly CompositeFormat _chipFormat = CompositeFormat.Parse(Strings.PasteText_Chip_Format);
    private static readonly CompositeFormat _allowlistValuesFormat = CompositeFormat.Parse(Strings.PasteText_Allowlist_Values_Format);
    private static readonly CompositeFormat _allowlistCountFormat = CompositeFormat.Parse(Strings.PasteText_Allowlist_Count_Format);
    private static readonly CompositeFormat _invalidRulesFormat = CompositeFormat.Parse(Strings.PasteText_RuleWarning_Invalid_Format);
    private static readonly CompositeFormat _timedOutRulesFormat = CompositeFormat.Parse(Strings.PasteText_RuleWarning_TimedOut_Format);

    private readonly IClipboardService _clipboard;
    private readonly INavigationService _navigation;
    private readonly IActiveProfileService _profiles;
    private readonly ILogger<PasteTextViewModel> _logger;
    private readonly TimeSpan _debounce;
    private readonly TimeSpan _copiedNoticeDuration;
    private Dictionary<string, string> _ruleNames;
    private readonly TextCleaner _cleaner;

    // TextCleaner is not thread-safe: only one scan or reset runs at a time.
    private readonly SemaphoreSlim _cleanerGate = new(1, 1);

    // Cancelled and replaced on every change of the input, so only the latest input can show a result.
    // Not disposed: a source nobody waits on holds no unmanaged resources, and a late Cancel() must not throw.
    private CancellationTokenSource? _cleanCancellation;
    private CancellationTokenSource? _noticeCancellation;
    private Task _latestClean = Task.CompletedTask;
    private Task _latestNotice = Task.CompletedTask;
    private string _cleanedText = string.Empty;

    // 1 when "start over" was requested and the next scan must begin with an empty pseudonym map.
    private int _resetPending;

    // A new profile for the cleaner; applied under the gate by the next scan, because the cleaner is not thread-safe.
    private Profile? _pendingProfile;

    // Replacing the list of names makes the drop-down clear and restore its selection; none of that is a choice by the user.
    private bool _suppressProfileChange;
    private Task _profileChange = Task.CompletedTask;
    /// <summary>Initializes the page with the profile in use and the default timings.</summary>
    /// <param name="clipboard">Reads and writes the clipboard.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="profiles">The profile in use by the whole app.</param>
    /// <param name="logger">Receives counts only, never text.</param>
    public PasteTextViewModel(
        IClipboardService clipboard,
        INavigationService navigation,
        IActiveProfileService profiles,
        ILogger<PasteTextViewModel> logger)
        : this(clipboard, navigation, profiles, logger, _defaultDebounce, _defaultCopiedNoticeDuration)
    {
    }

    /// <summary>Initializes the page with explicit timings (tests pass a zero debounce).</summary>
    /// <param name="clipboard">Reads and writes the clipboard.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="profiles">The profile in use by the whole app.</param>
    /// <param name="logger">Receives counts only, never text.</param>
    /// <param name="debounce">How long the input must stay unchanged before it is cleaned.</param>
    /// <param name="copiedNoticeDuration">How long the "copied" notice stays visible.</param>
    internal PasteTextViewModel(
        IClipboardService clipboard,
        INavigationService navigation,
        IActiveProfileService profiles,
        ILogger<PasteTextViewModel> logger,
        TimeSpan debounce,
        TimeSpan copiedNoticeDuration)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(logger);

        _clipboard = clipboard;
        _navigation = navigation;
        _profiles = profiles;
        _logger = logger;
        _debounce = debounce;
        _copiedNoticeDuration = copiedNoticeDuration;

        Profile profile = profiles.Current;
        _ruleNames = profile.Rules.ToDictionary(rule => rule.Id, rule => rule.Name);
        _cleaner = new TextCleaner(profile);

        ProfileName = profile.Name;
        ProfileSummary = ProfileSummaryFormatter.Format(profile);
        Profiles = profiles.Names;
        SelectedProfileName = profile.Name;

        // The page lives as long as the app (the shell caches it), but the subscriptions are removed on Dispose all the same.
        profiles.CurrentChanged += OnProfileChanged;
        profiles.NamesChanged += OnProfileNamesChanged;
    }

    /// <summary>Gets the name of the profile in use.</summary>
    [ObservableProperty]
    public partial string ProfileName { get; private set; }

    /// <summary>Gets the one-line description of what the profile does.</summary>
    [ObservableProperty]
    public partial string ProfileSummary { get; private set; }

    /// <summary>Gets the names of the profiles the user can choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Profiles { get; private set; }

    /// <summary>
    /// Gets or sets the name of the selected profile. Choosing another one makes it the profile in use of the whole app and
    /// cleans the text again.
    /// </summary>
    [ObservableProperty]
    public partial string? SelectedProfileName { get; set; }
    /// <summary>Gets or sets the text the user typed or pasted; changing it schedules a cleaning.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharacterCountText))]
    public partial string InputText { get; set; } = string.Empty;

    /// <summary>Gets the localized character count of <see cref="InputText"/>.</summary>
    public string CharacterCountText =>
        string.Format(CultureInfo.CurrentCulture, _characterCountFormat, InputText.Length);

    /// <summary>Gets the cleaned text as runs, replacements marked for highlighting. Empty without output.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OutputPiece> OutputPieces { get; private set; } = [];

    /// <summary>Gets a value indicating whether there is a cleaned text to show and copy.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial bool HasOutput { get; private set; }

    /// <summary>Gets one chip per kind of data that was replaced.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<KindChip> KindChips { get; private set; } = [];

    /// <summary>Gets the note about values left alone because they are on the allowlist, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAllowlistNote))]
    public partial string? AllowlistNote { get; private set; }

    /// <summary>Gets the warning about rules that were skipped or ran out of time, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRuleWarning))]
    public partial string? RuleWarning { get; private set; }

    /// <summary>Gets a value indicating whether the "copied" notice is visible.</summary>
    [ObservableProperty]
    public partial bool IsCopiedNoticeVisible { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="AllowlistNote"/> has text.</summary>
    public bool HasAllowlistNote => AllowlistNote is not null;

    /// <summary>Gets a value indicating whether <see cref="RuleWarning"/> has text.</summary>
    public bool HasRuleWarning => RuleWarning is not null;

    /// <summary>Gets a task that completes when the latest scheduled cleaning has finished or was superseded.</summary>
    internal Task WhenCleanedAsync() => _latestClean;

    /// <summary>Gets a task that completes when the latest "copied" notice has been hidden.</summary>
    internal Task WhenNoticeHiddenAsync() => _latestNotice;

    /// <summary>Gets a task that completes when the latest choice of a profile in the list is done.</summary>
    internal Task WhenProfileChangedAsync() => _profileChange;

    /// <summary>Waits until the profile in use is read, so the list and the cleaner start with the real profile. Safe to call more than once.</summary>
    /// <returns>A task that completes when the profile in use is known.</returns>
    public Task InitializeAsync() => _profiles.InitializeAsync();

    partial void OnInputTextChanged(string value) => _ = ScheduleClean(_debounce);

    partial void OnSelectedProfileNameChanged(string? oldValue, string? newValue)
    {
        if (_suppressProfileChange || newValue is null || string.Equals(newValue, _profiles.Current.Name, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _profileChange = SelectProfileAsync(oldValue, newValue);
    }

    private async Task SelectProfileAsync(string? previous, string name)
    {
        try
        {
            ProfileOperationResult result = await _profiles.SelectAsync(name);
            if (!result.IsSuccess)
            {
                LogProfileSelectFailed(result.Error);
                ShowSelection(previous);
            }

            // On success the service has announced the new profile and OnProfileChanged applied it.
        }
        catch (Exception exception)
        {
            LogProfileSelectCrashed(exception);
            ShowSelection(previous);
        }
    }

    // Called on the UI thread when the profile in use changed anywhere in the app (also by the page itself).
    private void OnProfileChanged(object? sender, ProfileChangedEventArgs e)
    {
        Profile profile = e.Profile;
        _ruleNames = profile.Rules.ToDictionary(rule => rule.Id, rule => rule.Name);
        ProfileName = profile.Name;
        ProfileSummary = ProfileSummaryFormatter.Format(profile);
        Profiles = _profiles.Names;
        ShowSelection(profile.Name);
        LogProfileChanged(e.Reason);

        // The pseudonyms of the session stay; the text is cleaned again with the new rules at once.
        Interlocked.Exchange(ref _pendingProfile, profile);
        _ = ScheduleClean(TimeSpan.Zero);
    }

    private void OnProfileNamesChanged(object? sender, EventArgs e)
    {
        Profiles = _profiles.Names;
        ShowSelection(ProfileName);
    }

    private void ShowSelection(string? name)
    {
        _suppressProfileChange = true;
        try
        {
            SelectedProfileName = name;
        }
        finally
        {
            _suppressProfileChange = false;
        }
    }

    [RelayCommand]
    private async Task PasteAsync()
    {
        string? text;
        try
        {
            text = await _clipboard.GetTextAsync();
        }
        catch (Exception exception)
        {
            LogClipboardReadFailed(exception);
            return;
        }

        if (!string.IsNullOrEmpty(text))
        {
            LogPasted(text.Length);
            InputText = text;
        }
    }

    // Clears the input only: the pseudonym numbering is kept (use "start over" to reset it).
    [RelayCommand]
    private void Clear() => InputText = string.Empty;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task CleanNowAsync() => ScheduleClean(TimeSpan.Zero);

    [RelayCommand(CanExecute = nameof(HasOutput))]
    private async Task CopyAsync()
    {
        try
        {
            await _clipboard.SetTextAsync(_cleanedText);
        }
        catch (Exception exception)
        {
            LogClipboardWriteFailed(exception);
            return;
        }

        ShowCopiedNotice();
    }

    [RelayCommand]
    private Task StartOverAsync()
    {
        // The reset happens inside the next scan, under the gate, so it cannot interleave with a running scan
        // and it survives the next scan being superseded.
        Interlocked.Exchange(ref _resetPending, 1);
        return ScheduleClean(TimeSpan.Zero);
    }

    [RelayCommand]
    private void OpenRules() => _navigation.NavigateTo(NavKey.Rules);

    private Task ScheduleClean(TimeSpan delay)
    {
        _cleanCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _cleanCancellation = cancellation;

        string text = InputText;
        if (string.IsNullOrWhiteSpace(text))
        {
            ClearOutput();
            _latestClean = Task.CompletedTask;
        }
        else
        {
            _latestClean = CleanAsync(text, delay, cancellation.Token);
        }

        return _latestClean;
    }

    private async Task CleanAsync(string text, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }

            TextCleanResult result;
            await _cleanerGate.WaitAsync(cancellationToken);
            try
            {
                if (Interlocked.Exchange(ref _resetPending, 0) == 1)
                {
                    _cleaner.Reset();
                }

                if (Interlocked.Exchange(ref _pendingProfile, null) is { } pendingProfile)
                {
                    _cleaner.UpdateProfile(pendingProfile);
                }

                // The scan runs off the UI thread; a cancelled scan leaves the pseudonym map untouched.
                result = await Task.Run(() => _cleaner.Clean(text, cancellationToken), cancellationToken);
            }
            finally
            {
                _cleanerGate.Release();
            }

            // Only the latest input may show its result.
            cancellationToken.ThrowIfCancellationRequested();
            ShowResult(text.Length, result);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer input: nothing to show.
        }
        catch (Exception exception)
        {
            LogCleaningFailed(exception);
        }
    }

    private void ShowResult(int inputLength, TextCleanResult result)
    {
        _cleanedText = result.CleanedText;
        OutputPieces = BuildPieces(result);
        KindChips = BuildChips(result);
        AllowlistNote = BuildAllowlistNote(result);
        RuleWarning = BuildRuleWarning(result);
        HasOutput = result.CleanedText.Length > 0;
        HideCopiedNotice();

        LogCleaned(inputLength, result.Replacements.Count, result.AllowedCount);
    }

    private void ClearOutput()
    {
        _cleanedText = string.Empty;
        OutputPieces = [];
        KindChips = [];
        AllowlistNote = null;
        RuleWarning = null;
        HasOutput = false;
        HideCopiedNotice();
    }

    private static List<OutputPiece> BuildPieces(TextCleanResult result)
    {
        string text = result.CleanedText;
        var pieces = new List<OutputPiece>();
        var position = 0;
        foreach (CleanedSpan span in result.Replacements.OrderBy(span => span.Start))
        {
            // Empty replacements (the Remove method) have nothing to highlight; the bounds check is a safety net.
            if (span.Length <= 0 || span.Start < position || span.Start + span.Length > text.Length)
            {
                continue;
            }

            if (span.Start > position)
            {
                pieces.Add(new OutputPiece(text[position..span.Start], IsReplacement: false));
            }

            pieces.Add(new OutputPiece(text.Substring(span.Start, span.Length), IsReplacement: true, span.Kind));
            position = span.Start + span.Length;
        }

        if (position < text.Length)
        {
            pieces.Add(new OutputPiece(text[position..], IsReplacement: false));
        }

        return pieces;
    }

    private List<KindChip> BuildChips(TextCleanResult result)
    {
        var chips = new List<KindChip>();
        foreach (FindingKind kind in new[] { FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId, FindingKind.LegacyId })
        {
            if (result.CountsByKind.TryGetValue(kind, out int count) && count > 0)
            {
                chips.Add(CreateChip(kind, count, ProfileSummaryFormatter.KindName(kind)));
            }
        }

        // Custom rules get one chip each, named after the rule, in order of first appearance in the text.
        foreach (var group in result.Replacements.Where(span => span.Kind == FindingKind.Custom).GroupBy(span => span.RuleId))
        {
            string name = group.Key is not null && _ruleNames.TryGetValue(group.Key, out string? ruleName)
                ? ruleName
                : Strings.Kind_Custom_Name;
            chips.Add(CreateChip(FindingKind.Custom, group.Count(), name));
        }

        return chips;
    }

    private static KindChip CreateChip(FindingKind kind, int count, string name) =>
        new(kind, string.Format(CultureInfo.CurrentCulture, _chipFormat, count, name));

    private static string? BuildAllowlistNote(TextCleanResult result)
    {
        // These are values the user put on the allowlist themselves, so listing them is not a leak.
        var values = result.Allowed.Select(finding => finding.Value).Distinct(StringComparer.Ordinal).ToList();
        if (values.Count == 0)
        {
            return null;
        }

        return values.Count <= MaxListedAllowedValues
            ? string.Format(CultureInfo.CurrentCulture, _allowlistValuesFormat, string.Join(Strings.Common_ListSeparator_Text, values))
            : string.Format(CultureInfo.CurrentCulture, _allowlistCountFormat, values.Count);
    }

    private string? BuildRuleWarning(TextCleanResult result)
    {
        var parts = new List<string>();
        if (result.InvalidRules.Count > 0)
        {
            parts.Add(string.Format(
                CultureInfo.CurrentCulture,
                _invalidRulesFormat,
                JoinRuleNames(result.InvalidRules.Select(rule => rule.RuleId))));
        }

        if (result.TimedOutRuleIds.Count > 0)
        {
            parts.Add(string.Format(
                CultureInfo.CurrentCulture,
                _timedOutRulesFormat,
                JoinRuleNames(result.TimedOutRuleIds)));
        }

        return parts.Count == 0 ? null : string.Join(' ', parts);
    }

    private string JoinRuleNames(IEnumerable<string> ruleIds) =>
        string.Join(
            Strings.Common_ListSeparator_Text,
            ruleIds.Select(id => _ruleNames.GetValueOrDefault(id, id)).Distinct(StringComparer.Ordinal));

    private void ShowCopiedNotice()
    {
        _noticeCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _noticeCancellation = cancellation;
        IsCopiedNoticeVisible = true;
        _latestNotice = HideCopiedNoticeLaterAsync(cancellation.Token);
    }

    private async Task HideCopiedNoticeLaterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_copiedNoticeDuration, cancellationToken);
            IsCopiedNoticeVisible = false;
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer notice or hidden early.
        }
    }

    private void HideCopiedNotice()
    {
        _noticeCancellation?.Cancel();
        IsCopiedNoticeVisible = false;
    }

    // Log messages carry counts only, never text or values.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the clipboard failed")]
    private partial void LogClipboardReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Writing the clipboard failed")]
    private partial void LogClipboardWriteFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cleaning the pasted text failed")]
    private partial void LogCleaningFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Choosing the profile failed ({Error})")]
    private partial void LogProfileSelectFailed(ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Choosing the profile failed")]
    private partial void LogProfileSelectCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Profile in use changed ({Reason}); the text is cleaned again")]
    private partial void LogProfileChanged(ProfileChangeReason reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pasted {Length} characters")]
    private partial void LogPasted(int length);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Cleaned {Length} characters: {Replacements} replacements, {Allowed} allowed")]
    private partial void LogCleaned(int length, int replacements, int allowed);

    /// <inheritdoc />
    public void Dispose()
    {
        _profiles.CurrentChanged -= OnProfileChanged;
        _profiles.NamesChanged -= OnProfileNamesChanged;
        _cleanCancellation?.Cancel();
        _noticeCancellation?.Cancel();
        _cleanerGate.Dispose();
    }
}
