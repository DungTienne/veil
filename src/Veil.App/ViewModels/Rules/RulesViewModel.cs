using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels.Dialogs;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Rules;

/// <summary>
/// The rules page: the profile in use (shared with the other pages), the built-in kinds, the custom rules and the allowlist.
/// Every change is saved at once; a switch or a drop-down shows the new value first and goes back when the save fails.
/// Rule names and values are never logged.
/// </summary>
public sealed partial class RulesViewModel : ViewModelBase, IRuleRowOwner, IDisposable
{
    private static readonly Dictionary<FindingKind, int> _builtInIndex = FindingKinds.BuiltInOrder
        .Select((kind, index) => (kind, index))
        .ToDictionary(item => item.kind, item => item.index);

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _deleteProfileFormat = CompositeFormat.Parse(Strings.Rules_DeleteProfile_Message_Format);
    private static readonly CompositeFormat _importedFormat = CompositeFormat.Parse(Strings.Rules_Notice_Imported_Format);
    private static readonly CompositeFormat _importedUpgradedFormat = CompositeFormat.Parse(Strings.Rules_Notice_ImportedUpgraded_Format);
    private static readonly CompositeFormat _exportedFormat = CompositeFormat.Parse(Strings.Rules_Notice_Exported_Format);
    private static readonly CompositeFormat _ruleDeletedFormat = CompositeFormat.Parse(Strings.Rules_Notice_RuleDeleted_Format);
    private static readonly CompositeFormat _allowlistRemovedFormat = CompositeFormat.Parse(Strings.Rules_Notice_AllowlistRemoved_Format);
    private static readonly CompositeFormat _allowlistDuplicateFormat = CompositeFormat.Parse(Strings.Rules_Allowlist_Duplicate_Format);
    private static readonly CompositeFormat _copyNameFormat = CompositeFormat.Parse(Strings.Rules_Duplicate_Name_Format);
    private static readonly CompositeFormat _copyNumberedFormat = CompositeFormat.Parse(Strings.Rules_Duplicate_NameNumbered_Format);

    private readonly IActiveProfileService _profiles;
    private readonly IDialogService _dialogs;
    private readonly IFilePickerService _filePicker;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RulesViewModel> _logger;

    // The changes that are being saved, so tests (and shutdown) can wait for them.
    private readonly HashSet<Task> _pending = [];

    private Task? _initialization;

    // Replacing the list of names makes the drop-down clear and restore its selection; none of that is a choice by the user.
    private bool _suppressProfileChange;

    // What the undo button of the notice does; null when the notice has no undo.
    private Func<Task>? _undo;

    /// <summary>Initializes the page with the profile in use.</summary>
    /// <param name="profiles">The profile in use by the whole app.</param>
    /// <param name="dialogs">Shows the rule form and the questions.</param>
    /// <param name="filePicker">Picks the file of an import or an export.</param>
    /// <param name="timeProvider">The clock of the pause before the rule form tries the rule.</param>
    /// <param name="logger">Receives counts and error codes only, never rule content.</param>
    public RulesViewModel(
        IActiveProfileService profiles,
        IDialogService dialogs,
        IFilePickerService filePicker,
        TimeProvider timeProvider,
        ILogger<RulesViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _profiles = profiles;
        _dialogs = dialogs;
        _filePicker = filePicker;
        _timeProvider = timeProvider;
        _logger = logger;

        Profiles = profiles.Names;
        SelectedProfileName = profiles.Current.Name;
        ApplyProfile(profiles.Current);

        // The page lives as long as the app (the shell caches it), but the subscriptions are removed on Dispose all the same.
        profiles.CurrentChanged += OnProfileChanged;
        profiles.NamesChanged += OnProfileNamesChanged;
    }

    /// <summary>Gets the names of the profiles the user can choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Profiles { get; private set; }

    /// <summary>Gets or sets the name of the selected profile. Choosing another one makes it the profile in use of the whole app.</summary>
    [ObservableProperty]
    public partial string? SelectedProfileName { get; set; }

    /// <summary>Gets a value indicating whether the profile in use is the default one (only then it can be restored).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreDefaultCommand))]
    public partial bool IsDefaultProfile { get; private set; }

    /// <summary>Gets the rows of all built-in kinds in display order (the sections of <see cref="BuiltInGroups"/> hold the same rows).</summary>
    public ObservableCollection<BuiltInRuleRowViewModel> BuiltInRules { get; } = [];

    /// <summary>Gets the built-in kinds in sections: contact, identity documents, finance, other. A section without a rule is left out.</summary>
    public ObservableCollection<BuiltInRuleGroupViewModel> BuiltInGroups { get; } = [];

    /// <summary>Gets the rows of the custom rules, in the order of the profile.</summary>
    public ObservableCollection<CustomRuleRowViewModel> CustomRules { get; } = [];

    /// <summary>Gets a value indicating whether the profile has custom rules.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCustomRules))]
    public partial bool HasCustomRules { get; private set; }

    /// <summary>Gets a value indicating whether the profile has no custom rules (the page shows an empty state).</summary>
    public bool HasNoCustomRules => !HasCustomRules;

    /// <summary>Gets the values of the allowlist.</summary>
    public ObservableCollection<AllowlistEntryViewModel> AllowlistEntries { get; } = [];

    /// <summary>Gets a value indicating whether the allowlist has values.</summary>
    [ObservableProperty]
    public partial bool HasAllowlistEntries { get; private set; }

    /// <summary>Gets or sets the value the user types to add to the allowlist.</summary>
    [ObservableProperty]
    public partial string NewAllowlistValue { get; set; } = string.Empty;

    /// <summary>Gets or sets the note the user types for the new value.</summary>
    [ObservableProperty]
    public partial string NewAllowlistNote { get; set; } = string.Empty;

    /// <summary>Gets the message under the allowlist fields ("already in the list"), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAllowlistError))]
    public partial string? AllowlistError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="AllowlistError"/> has text.</summary>
    public bool HasAllowlistError => AllowlistError is not null;

    /// <summary>Gets the kind of the message in the notice bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsErrorNotice))]
    public partial RulesNoticeKind NoticeKind { get; private set; }

    /// <summary>Gets the text of the notice bar, or null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? NoticeText { get; private set; }

    /// <summary>Gets a value indicating whether the notice bar is shown.</summary>
    public bool HasNotice => NoticeText is not null;

    /// <summary>Gets a value indicating whether the notice is an error.</summary>
    public bool IsErrorNotice => NoticeKind == RulesNoticeKind.Error;

    /// <summary>Gets a value indicating whether the notice offers an undo.</summary>
    public bool CanUndoNotice => _undo is not null;

    /// <summary>Reads the profile in use and shows it; call it when the page is shown. Safe to call more than once.</summary>
    /// <returns>A task that completes when the profile in use is shown.</returns>
    public Task InitializeAsync() => _initialization ??= InitializeCoreAsync();

    /// <summary>Stops listening to the profile in use.</summary>
    public void Dispose()
    {
        _profiles.CurrentChanged -= OnProfileChanged;
        _profiles.NamesChanged -= OnProfileNamesChanged;
    }

    /// <summary>Gets a task that completes when every change that is being saved has finished.</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] running;
            lock (_pending)
            {
                running = [.. _pending.Where(task => !task.IsCompleted)];
            }

            if (running.Length == 0)
            {
                return;
            }

            await Task.WhenAll(running);
        }
    }

    partial void OnSelectedProfileNameChanged(string? oldValue, string? newValue)
    {
        if (_suppressProfileChange || newValue is null || string.Equals(newValue, _profiles.Current.Name, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Track(SelectProfileAsync(oldValue, newValue));
    }

    partial void OnNewAllowlistValueChanged(string value) => AllowlistError = null;

    private async Task InitializeCoreAsync()
    {
        try
        {
            await _profiles.InitializeAsync();
        }
        catch (Exception exception)
        {
            LogInitializeFailed(exception);
        }

        ApplyProfile(_profiles.Current);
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
                ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(result.Error!.Value));
            }

            // On success the service has announced the new profile and OnProfileChanged showed it.
        }
        catch (Exception exception)
        {
            LogProfileSelectCrashed(exception);
            ShowSelection(previous);
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(ProfileErrorCode.WriteFailed));
        }
    }

    // Called on the UI thread when the profile in use changed anywhere in the app (also by the page itself).
    private void OnProfileChanged(object? sender, ProfileChangedEventArgs e)
    {
        if (e.Reason == ProfileChangeReason.Selected && _undo is not null)
        {
            // An undo belongs to the profile it was made in.
            ClearNotice();
        }

        ApplyProfile(e.Profile);
    }

    private void OnProfileNamesChanged(object? sender, EventArgs e)
    {
        Profiles = _profiles.Names;
        ShowSelection(_profiles.Current.Name);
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

    // Shows a profile. Rows that are still the same rule are updated in place, so a drop-down or a switch that was just used
    // does not lose focus when its own save comes back.
    private void ApplyProfile(Profile profile)
    {
        Profiles = _profiles.Names;
        ShowSelection(profile.Name);
        IsDefaultProfile = string.Equals(profile.Name, Strings.Profile_Default_Name, StringComparison.OrdinalIgnoreCase);

        ShowBuiltInRules(profile);
        ShowCustomRules(profile);
        ShowAllowlist(profile);
    }

    private void ShowBuiltInRules(Profile profile)
    {
        List<BuiltInRule> rules =
        [
            .. profile.Rules
                .OfType<BuiltInRule>()
                .Where(rule => _builtInIndex.ContainsKey(rule.Kind))
                .GroupBy(rule => rule.Kind)
                .Select(group => group.First())
                .OrderBy(rule => _builtInIndex[rule.Kind]),
        ];

        if (BuiltInRules.Select(row => row.RuleId).SequenceEqual(rules.Select(rule => rule.Id)))
        {
            for (int index = 0; index < rules.Count; index++)
            {
                BuiltInRules[index].Apply(rules[index]);
            }

            return;
        }

        BuiltInRules.Clear();
        BuiltInGroups.Clear();
        foreach (BuiltInRule rule in rules)
        {
            BuiltInRules.Add(new BuiltInRuleRowViewModel(rule, this));
        }

        foreach (IGrouping<FindingCategory, BuiltInRuleRowViewModel> section in BuiltInRules.GroupBy(row => FindingKinds.CategoryOf(row.Kind)).OrderBy(group => group.Key))
        {
            BuiltInGroups.Add(new BuiltInRuleGroupViewModel(section.Key, [.. section]));
        }
    }

    private void ShowCustomRules(Profile profile)
    {
        List<Rule> rules = [.. profile.Rules.Where(rule => CustomRuleTypeInfo.Of(rule) is not null)];
        if (CustomRules.Select(row => row.RuleId).SequenceEqual(rules.Select(rule => rule.Id)))
        {
            for (int index = 0; index < rules.Count; index++)
            {
                CustomRules[index].Apply(rules[index]);
            }
        }
        else
        {
            CustomRules.Clear();
            foreach (Rule rule in rules)
            {
                CustomRules.Add(new CustomRuleRowViewModel(rule, this));
            }
        }

        HasCustomRules = CustomRules.Count > 0;
    }

    private void ShowAllowlist(Profile profile)
    {
        if (!AllowlistEntries.Select(entry => entry.Entry).SequenceEqual(profile.Allowlist))
        {
            AllowlistEntries.Clear();
            foreach (AllowlistEntry entry in profile.Allowlist)
            {
                AllowlistEntries.Add(new AllowlistEntryViewModel(entry, this));
            }
        }

        HasAllowlistEntries = AllowlistEntries.Count > 0;
    }

    // Keeps a task in the list of running changes until it ends. The task must not throw.
    private Task Track(Task task)
    {
        lock (_pending)
        {
            _pending.Add(task);
        }

        _ = task.ContinueWith(
            finished =>
            {
                lock (_pending)
                {
                    _pending.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return task;
    }

    // Saves a change of the profile in use. Returns the error, or null when it is saved.
    private async Task<ProfileErrorCode?> SaveAsync(Func<Profile, Profile> change)
    {
        try
        {
            ProfileOperationResult result = await _profiles.UpdateAsync(change);
            if (!result.IsSuccess)
            {
                LogSaveFailed(result.Error);
                return result.Error;
            }

            return null;
        }
        catch (Exception exception)
        {
            LogSaveCrashed(exception);
            return ProfileErrorCode.WriteFailed;
        }
    }

    private void ShowNotice(RulesNoticeKind kind, string text, Func<Task>? undo = null)
    {
        _undo = undo;
        NoticeKind = kind;
        NoticeText = text;
        OnPropertyChanged(nameof(CanUndoNotice));
    }

    private void ClearNotice()
    {
        _undo = null;
        NoticeKind = RulesNoticeKind.None;
        NoticeText = null;
        OnPropertyChanged(nameof(CanUndoNotice));
    }

    [RelayCommand]
    private void DismissNotice() => ClearNotice();

    [RelayCommand]
    private async Task UndoNoticeAsync()
    {
        if (_undo is not { } undo)
        {
            return;
        }

        // The notice goes first, so a second click cannot undo twice; the undo shows an error of its own.
        ClearNotice();
        await undo();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Reading the profile in use failed")]
    private partial void LogInitializeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Choosing the profile failed ({Error})")]
    private partial void LogProfileSelectFailed(ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Choosing the profile failed")]
    private partial void LogProfileSelectCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving a change of the profile failed ({Error})")]
    private partial void LogSaveFailed(ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Saving a change of the profile failed")]
    private partial void LogSaveCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The profile operation {Operation} failed ({Error})")]
    private partial void LogProfileOperationFailed(string operation, ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The profile operation {Operation} failed")]
    private partial void LogProfileOperationCrashed(string operation, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The file picker failed")]
    private partial void LogPickerFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Custom rule deleted; undo offered")]
    private partial void LogRuleDeleted();

    [LoggerMessage(Level = LogLevel.Information, Message = "Allowlist value removed; undo offered")]
    private partial void LogAllowlistValueRemoved();
}
