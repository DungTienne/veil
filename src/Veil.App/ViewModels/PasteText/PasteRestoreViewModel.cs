using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels.Restore;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.PasteText;

/// <summary>
/// The "restore the answer of the AI" area of the paste text page (F19): the user pastes the answer, and every pseudonym of this
/// session (<c>[SĐT_001]</c>) goes back to the value it replaced. Bent codes are listed for the user to accept or skip. The codes
/// are those of the session of the page, taken again each time the answer or the session changes (the map grows as more text is
/// cleaned); nothing is stored, and neither the answer nor any value is ever logged.
/// </summary>
public sealed partial class PasteRestoreViewModel : ObservableObject, IFuzzyReviewHost, IDisposable
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _restoredFormat = CompositeFormat.Parse(Strings.Restore_Text_Restored_Format);
    private static readonly CompositeFormat _pendingFormat = CompositeFormat.Parse(Strings.Restore_Text_Pending_Format);
    private static readonly CompositeFormat _unknownFormat = CompositeFormat.Parse(Strings.Restore_Text_Unknown_Format);
    private static readonly CompositeFormat _reviewTitleFormat = CompositeFormat.Parse(Strings.Restore_Text_ReviewTitle_Format);
    private static readonly CompositeFormat _reviewCountsFormat = CompositeFormat.Parse(Strings.Restore_Review_Counts_Format);
    private static readonly CompositeFormat _codeCountFormat = CompositeFormat.Parse(Strings.PasteText_Restore_Codes_Format);

    private readonly IClipboardService _clipboard;
    private readonly ILogger _logger;
    private readonly Func<CancellationToken, Task<PseudonymLookup>> _snapshot;
    private readonly CancellationTokenSource _lifetime = new();

    // Bumped by every change of the answer or of the session and by "start over": only the latest run may show its result.
    private int _version;
    private Task _latest = Task.CompletedTask;
    private TextRestorer? _restorer;
    private string _computedText = string.Empty;
    private TextRestoreResult? _result;

    /// <summary>Initializes the area.</summary>
    /// <param name="clipboard">Reads the pasted answer and copies the restored text.</param>
    /// <param name="logger">Receives counts only.</param>
    /// <param name="snapshot">Takes a snapshot of the pseudonyms of the session as they are now.</param>
    /// <param name="hideValues">Whether the restored values start hidden behind bullets.</param>
    internal PasteRestoreViewModel(
        IClipboardService clipboard,
        ILogger logger,
        Func<CancellationToken, Task<PseudonymLookup>> snapshot,
        bool hideValues)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(snapshot);

        _clipboard = clipboard;
        _logger = logger;
        _snapshot = snapshot;
        HideValues = hideValues;
    }

    /// <summary>Gets or sets the answer of the AI that the user pasted. Never logged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswer))]
    public partial string AnswerInput { get; set; } = string.Empty;

    /// <summary>Gets the restored answer as runs: the text as it is, and the restored values (hidden behind bullets on request).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OutputPiece> Pieces { get; private set; } = [];

    /// <summary>Gets a value indicating whether the restored answer is shown (an answer was pasted).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial bool HasOutput { get; private set; }

    /// <summary>Gets or sets a value indicating whether restored values are hidden behind bullets (the eye button).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HideValuesText))]
    public partial bool HideValues { get; set; }

    /// <summary>Gets how many pseudonyms the session holds now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCodes), nameof(HasNoCodes), nameof(CodesText))]
    public partial int CodeCount { get; private set; }

    /// <summary>Gets or sets a value indicating whether "allow restore" is on (the page sets it); it only changes the wording of the note shown when there is no code.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoCodesText))]
    public partial bool AllowRestore { get; set; } = true;

    /// <summary>Gets how many codes the restored answer has replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestoredText))]
    public partial int RestoredCount { get; private set; }

    /// <summary>Gets how many bent codes are not accepted (waiting or skipped).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingText), nameof(HasPending))]
    public partial int PendingCount { get; private set; }

    /// <summary>Gets how many codes of the right shape the session does not hold.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnknownText), nameof(HasUnknown))]
    public partial int UnknownCount { get; private set; }

    /// <summary>Gets the message of the last paste or copy (an error or a confirmation); null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Notice"/> is an error.</summary>
    [ObservableProperty]
    public partial bool IsNoticeError { get; private set; }

    /// <summary>Gets the bent codes of the answer (they stay listed after they are accepted, so a click can be undone).</summary>
    public ObservableCollection<RestoreFuzzyItemViewModel> Items { get; } = [];

    /// <summary>Gets a value indicating whether an answer was pasted.</summary>
    public bool HasAnswer => AnswerInput.Length > 0;

    /// <summary>Gets a value indicating whether the session holds at least one code.</summary>
    public bool HasCodes => CodeCount > 0;

    /// <summary>Gets a value indicating whether the session holds no code yet (nothing cleaned, or "allow restore" was off).</summary>
    public bool HasNoCodes => CodeCount == 0;

    /// <summary>Gets <c>Dùng 4 mã của phiên này</c>.</summary>
    public string CodesText => string.Format(CultureInfo.CurrentCulture, _codeCountFormat, FileSizeFormatter.FormatCount(CodeCount));

    /// <summary>Gets the note shown when the session has no code, with the reason that fits the switch.</summary>
    public string NoCodesText => AllowRestore ? Strings.PasteText_Restore_NoCodes_Text : Strings.PasteText_Restore_NoCodesOff_Text;

    /// <summary>Gets <c>Đã thay 3 mã</c>.</summary>
    public string RestoredText => string.Format(CultureInfo.CurrentCulture, _restoredFormat, FileSizeFormatter.FormatCount(RestoredCount));

    /// <summary>Gets <c>2 mã cần xem lại</c>.</summary>
    public string PendingText => string.Format(CultureInfo.CurrentCulture, _pendingFormat, FileSizeFormatter.FormatCount(PendingCount));

    /// <summary>Gets <c>1 mã lạ, giữ nguyên</c>.</summary>
    public string UnknownText => string.Format(CultureInfo.CurrentCulture, _unknownFormat, FileSizeFormatter.FormatCount(UnknownCount));

    /// <summary>Gets a value indicating whether some bent codes are not accepted.</summary>
    public bool HasPending => PendingCount > 0;

    /// <summary>Gets a value indicating whether the answer has codes the session does not hold.</summary>
    public bool HasUnknown => UnknownCount > 0;

    /// <summary>Gets a value indicating whether <see cref="Notice"/> has text.</summary>
    public bool HasNotice => Notice is not null;

    /// <summary>Gets a value indicating whether the answer has bent codes to review.</summary>
    public bool HasItems => Items.Count > 0;

    /// <summary>Gets the title of the review list: <c>2 mã viết lệch</c>.</summary>
    public string ReviewTitleText => string.Format(CultureInfo.CurrentCulture, _reviewTitleFormat, FileSizeFormatter.FormatCount(Items.Count));

    /// <summary>Gets the counts of the decisions on the bent codes.</summary>
    public string ReviewCountsText
    {
        get
        {
            int accepted = Items.Count(static item => item.IsAccepted);
            int skipped = Items.Count(static item => item.IsSkipped);
            return string.Format(
                CultureInfo.CurrentCulture,
                _reviewCountsFormat,
                FileSizeFormatter.FormatCount(Items.Count - accepted - skipped),
                FileSizeFormatter.FormatCount(accepted),
                FileSizeFormatter.FormatCount(skipped));
        }
    }

    /// <summary>Gets the accessible name and tooltip of the eye button.</summary>
    public string HideValuesText => HideValues ? Strings.Restore_Review_ShowValues_Button : Strings.Restore_Review_HideValues_Button;

    /// <summary>Gets the restored answer as text; empty until an answer was restored. It holds original values.</summary>
    internal string RestoredAnswer => _result?.Text ?? string.Empty;

    /// <summary>Gets a task that completes when the latest restore has finished or was superseded.</summary>
    internal Task WhenIdleAsync() => _latest;

    /// <summary>
    /// Takes the pseudonyms of the session again and restores the answer with them; the decisions on bent codes that still stand are kept.
    /// The page calls this when the session changed (more text was cleaned, or "start over").
    /// </summary>
    /// <returns>A task that completes when the answer is restored again.</returns>
    internal Task RefreshSessionAsync() => Schedule(keepDecisions: true);

    /// <summary>Forgets the answer and everything restored from it ("start over"); the codes of the session are counted again by the next refresh.</summary>
    internal void Reset()
    {
        Interlocked.Increment(ref _version);
        _latest = Task.CompletedTask;
        _restorer = null;
        _computedText = string.Empty;
        AnswerInput = string.Empty;
        ClearResult();
        Notice = null;
        CodeCount = 0;
    }

    partial void OnAnswerInputChanged(string value)
    {
        Notice = null;
        _ = Schedule(keepDecisions: false);
    }

    partial void OnHideValuesChanged(bool value)
    {
        foreach (RestoreFuzzyItemViewModel item in Items)
        {
            item.SetHidden(value);
        }

        if (_result is not null)
        {
            Pieces = RestoredTextPresenter.BuildPieces(_result, value);
        }
    }

    ICommand IFuzzyReviewHost.AcceptItemCommand => AcceptItemCommand;

    ICommand IFuzzyReviewHost.SkipItemCommand => SkipItemCommand;

    private Task Schedule(bool keepDecisions)
    {
        int version = Interlocked.Increment(ref _version);
        _latest = RecomputeAsync(version, AnswerInput, keepDecisions);
        return _latest;
    }

    private async Task RecomputeAsync(int version, string text, bool keepDecisions)
    {
        try
        {
            PseudonymLookup lookup = await _snapshot(_lifetime.Token);
            if (version != _version)
            {
                return;
            }

            CodeCount = lookup.Count;
            if (text.Length == 0)
            {
                _restorer = null;
                _computedText = string.Empty;
                ClearResult();
                return;
            }

            var restorer = new TextRestorer(lookup);
            TextRestoreResult first = await Task.Run(() => restorer.Restore(text, FuzzyAcceptance.None), _lifetime.Token);
            if (version != _version)
            {
                return;
            }

            // The decisions of the user survive a change of the session, as long as the same code stands at the same place.
            Dictionary<(int Start, string Pseudonym), RestoreFuzzyDecision>? kept = keepDecisions && _computedText == text
                ? Items.Where(static item => item.Decision != RestoreFuzzyDecision.Pending).ToDictionary(static item => (item.InputStart, item.Pseudonym), static item => item.Decision)
                : null;

            Items.Clear();
            foreach (RestoreFuzzyItemViewModel item in RestoredTextPresenter.BuildItems(first.Pending, lookup, HideValues))
            {
                if (kept is not null && kept.TryGetValue((item.InputStart, item.Pseudonym), out RestoreFuzzyDecision decision))
                {
                    item.Decision = decision;
                }

                Items.Add(item);
            }

            _restorer = restorer;
            _computedText = text;
            _result = Items.Any(static item => item.IsAccepted) ? restorer.Restore(text, RestoredTextPresenter.Acceptance(Items)) : first;
            ShowResult();
        }
        catch (OperationCanceledException)
        {
            // Superseded or disposed: nothing to show.
        }
        catch (ObjectDisposedException)
        {
            // The page was disposed while the snapshot waited for the cleaner.
        }
        catch (Exception exception)
        {
            LogRestoreFailed(exception);
        }
    }

    // Restores the answer again with the codes the user accepted so far.
    private void RefreshAcceptance()
    {
        if (_restorer is null || _computedText.Length == 0)
        {
            return;
        }

        _result = _restorer.Restore(_computedText, RestoredTextPresenter.Acceptance(Items));
        ShowResult();
    }

    private void ShowResult()
    {
        if (_result is not { } result)
        {
            ClearResult();
            return;
        }

        RestoredCount = result.ExactCount + result.AcceptedFuzzyCount;
        PendingCount = Items.Count(static item => !item.IsAccepted);
        UnknownCount = result.Unknown.Count;
        Pieces = RestoredTextPresenter.BuildPieces(result, HideValues);
        HasOutput = true;
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(ReviewTitleText));
        OnPropertyChanged(nameof(ReviewCountsText));
        LogRestored(RestoredCount, PendingCount, UnknownCount);
    }

    private void ClearResult()
    {
        _result = null;
        Items.Clear();
        RestoredCount = 0;
        PendingCount = 0;
        UnknownCount = 0;
        Pieces = [];
        HasOutput = false;
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(ReviewTitleText));
        OnPropertyChanged(nameof(ReviewCountsText));
    }

    private void SetNotice(string text, bool isError)
    {
        Notice = text;
        IsNoticeError = isError;
    }

    [RelayCommand]
    private async Task PasteAsync()
    {
        try
        {
            string? text = await _clipboard.GetTextAsync();
            if (!string.IsNullOrEmpty(text))
            {
                AnswerInput = text;
            }
        }
        catch (Exception exception)
        {
            LogClipboardFailed(exception);
            SetNotice(Strings.Restore_Text_PasteFailed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void Clear() => AnswerInput = string.Empty;

    [RelayCommand(CanExecute = nameof(HasOutput))]
    private async Task CopyAsync()
    {
        if (_result is not { } result)
        {
            return;
        }

        try
        {
            await _clipboard.SetTextAsync(result.Text);
            SetNotice(Strings.Restore_Text_Copied_Text, isError: false);
        }
        catch (Exception exception)
        {
            LogClipboardFailed(exception);
            SetNotice(Strings.Restore_Text_CopyFailed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void ToggleHideValues() => HideValues = !HideValues;

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    [RelayCommand]
    private void AcceptItem(RestoreFuzzyItemViewModel? item) => Decide(item, RestoreFuzzyDecision.Accepted);

    [RelayCommand]
    private void SkipItem(RestoreFuzzyItemViewModel? item) => Decide(item, RestoreFuzzyDecision.Skipped);

    private void Decide(RestoreFuzzyItemViewModel? item, RestoreFuzzyDecision decision)
    {
        if (item is null)
        {
            return;
        }

        item.Toggle(decision);
        RefreshAcceptance();
    }

    [RelayCommand]
    private void AcceptAll()
    {
        foreach (RestoreFuzzyItemViewModel item in Items)
        {
            item.Decision = RestoreFuzzyDecision.Accepted;
        }

        RefreshAcceptance();
    }

    // Log messages carry counts only, never the answer or a value.
    [LoggerMessage(Level = LogLevel.Debug, Message = "Restore answer: {Restored} codes replaced, {Pending} bent codes left, {Unknown} unknown")]
    private partial void LogRestored(int restored, int pending, int unknown);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The clipboard failed while restoring an answer")]
    private partial void LogClipboardFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Restoring the answer failed")]
    private partial void LogRestoreFailed(Exception exception);

    /// <inheritdoc />
    public void Dispose()
    {
        Interlocked.Increment(ref _version);
        _lifetime.Cancel();
    }
}
