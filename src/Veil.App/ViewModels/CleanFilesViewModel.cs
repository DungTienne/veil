using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels.Export;
using Veil.App.ViewModels.Review;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels;

/// <summary>
/// The clean files page (F01, F09): collects files and folders, scans them in parallel with the selected profile and shows
/// the progress, the counts and the problems per file. Scanning starts as soon as files are added. Neither file content
/// nor any value found is logged; the log has file counts and codes only.
/// </summary>
/// <remarks>
/// <para>
/// Scanning runs in rounds: a single loop takes all waiting files, scans them with one <see cref="BatchRunner.ScanAsync"/>
/// call, and starts another round when files were added meanwhile. A file dropped from the list while waiting is skipped
/// by the runner (<see cref="FileItemViewModel.IsRemoved"/>). The loop keeps running when the user leaves the page, because
/// the shell keeps the page alive.
/// </para>
/// <para>
/// Threading: the view model belongs to the UI thread. Progress reports come from worker threads and are posted to the
/// <see cref="SynchronizationContext"/> that was current when the view model was created (the UI thread in the app). Without
/// a context (unit tests) they are applied at once, one at a time, so tests need no sleeps.
/// </para>
/// </remarks>
public sealed partial class CleanFilesViewModel : ViewModelBase, IDisposable
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _upgradedFormat = CompositeFormat.Parse(Strings.CleanFiles_ProfileUpgraded_Message_Format);
    private static readonly CompositeFormat _batchTitleFormat = CompositeFormat.Parse(Strings.CleanFiles_Batch_Title_Format);
    private static readonly CompositeFormat _parallelFormat = CompositeFormat.Parse(Strings.CleanFiles_Batch_Parallel_Format);
    private static readonly CompositeFormat _progressFilesFormat = CompositeFormat.Parse(Strings.CleanFiles_Progress_Files_Format);
    private static readonly CompositeFormat _progressFilesSheetsFormat = CompositeFormat.Parse(Strings.CleanFiles_Progress_FilesSheets_Format);
    private static readonly CompositeFormat _skippedFormat = CompositeFormat.Parse(Strings.CleanFiles_Notice_Skipped_Format);
    private static readonly CompositeFormat _duplicateJoinedFormat = CompositeFormat.Parse(Strings.CleanFiles_Notice_DuplicateJoined_Format);
    private static readonly CompositeFormat _duplicateOnlyFormat = CompositeFormat.Parse(Strings.CleanFiles_Notice_DuplicateOnly_Format);
    private static readonly CompositeFormat _invalidRulesFormat = CompositeFormat.Parse(Strings.CleanFiles_RuleWarning_Invalid_Format);
    private static readonly CompositeFormat _timedOutRulesFormat = CompositeFormat.Parse(Strings.CleanFiles_RuleWarning_TimedOut_Format);
    private static readonly CompositeFormat _rescanMessageFormat = CompositeFormat.Parse(Strings.CleanFiles_Rescan_Message_Format);

    private readonly BatchRunner _runner;
    private readonly IActiveProfileService _activeProfile;
    private readonly ISettingsService _settings;
    private readonly IFilePickerService _filePicker;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly ReviewViewModelFactory _reviewFactory;
    private readonly ExportViewModelFactory _exportFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CleanFilesViewModel> _logger;
    private readonly SynchronizationContext? _uiContext;
    private readonly ScanEstimate _estimate;

    // Ends everything when the page is disposed. Not disposed itself: a late Cancel() must not throw.
    private readonly CancellationTokenSource _pageCancellation = new();

    // Without a UI context, progress reports of different worker threads are applied one at a time.
    private readonly Lock _progressLock = new();

    // Adding files and changing the profile are one at a time. Not disposed: they hold no unmanaged resources.
    private readonly SemaphoreSlim _addGate = new(1, 1);
    private readonly SemaphoreSlim _profileGate = new(1, 1);

    // The full rules, not only the ids: the report of the export lists them as warnings.
    private readonly Dictionary<string, InvalidRule> _invalidRules = new(StringComparer.Ordinal);
    private readonly HashSet<string> _timedOutRuleIds = new(StringComparer.Ordinal);

    private Profile _profile;
    private Dictionary<string, string> _ruleNames = [];
    private Task? _initialization;
    private Task _profileChange = Task.CompletedTask;
    private bool _suppressProfileChange;
    private bool _initialized;
    private bool _selectingProfile;
    private bool _reviewHintDismissed;
    private Task _exportFinishing = Task.CompletedTask;
    private Task _recentLoad = Task.CompletedTask;
    private int _recentVersion;

    // The scan loop. All of this belongs to the UI thread; _stopRequested is also read by the loop after an await.
    private bool _loopRunning;
    private Task _loopTask = Task.CompletedTask;
    private CancellationTokenSource? _roundCancellation;
    private PauseGate _pause = new();
    private volatile bool _stopRequested;

    /// <summary>Initializes the page; call <see cref="InitializeAsync"/> when the page is shown.</summary>
    /// <param name="runner">Scans the files.</param>
    /// <param name="activeProfile">The profile in use by the whole app: lists, selects and announces the profiles.</param>
    /// <param name="settings">Gives the number of parallel files (read at the start of every scan round) and the recent files.</param>
    /// <param name="filePicker">Lets the user pick files and folders.</param>
    /// <param name="dialogs">Asks the user to confirm a rescan.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="reviewFactory">Creates the review of the scanned files.</param>
    /// <param name="exportFactory">Creates the export screen of the reviewed files.</param>
    /// <param name="timeProvider">The clock of the time estimate.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    public CleanFilesViewModel(
        BatchRunner runner,
        IActiveProfileService activeProfile,
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        INavigationService navigation,
        ReviewViewModelFactory reviewFactory,
        ExportViewModelFactory exportFactory,
        TimeProvider timeProvider,
        ILogger<CleanFilesViewModel> logger)
        : this(runner, activeProfile, settings, filePicker, dialogs, navigation, reviewFactory, exportFactory, timeProvider, logger, SynchronizationContext.Current)
    {
    }

    /// <summary>Initializes the page with an explicit UI context (tests pass null to apply progress at once).</summary>
    /// <param name="runner">Scans the files.</param>
    /// <param name="activeProfile">The profile in use by the whole app: lists, selects and announces the profiles.</param>
    /// <param name="settings">Gives the number of parallel files (read at the start of every scan round) and the recent files.</param>
    /// <param name="filePicker">Lets the user pick files and folders.</param>
    /// <param name="dialogs">Asks the user to confirm a rescan.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="reviewFactory">Creates the review of the scanned files.</param>
    /// <param name="exportFactory">Creates the export screen of the reviewed files.</param>
    /// <param name="timeProvider">The clock of the time estimate.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    /// <param name="uiContext">Where progress reports are posted; null applies them on the reporting thread.</param>
    internal CleanFilesViewModel(
        BatchRunner runner,
        IActiveProfileService activeProfile,
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        INavigationService navigation,
        ReviewViewModelFactory reviewFactory,
        ExportViewModelFactory exportFactory,
        TimeProvider timeProvider,
        ILogger<CleanFilesViewModel> logger,
        SynchronizationContext? uiContext)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(activeProfile);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(reviewFactory);
        ArgumentNullException.ThrowIfNull(exportFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _runner = runner;
        _activeProfile = activeProfile;
        _settings = settings;
        _filePicker = filePicker;
        _dialogs = dialogs;
        _navigation = navigation;
        _reviewFactory = reviewFactory;
        _exportFactory = exportFactory;
        _timeProvider = timeProvider;
        _logger = logger;
        _uiContext = uiContext;
        _estimate = new ScanEstimate(timeProvider);

        // Until the profiles are read the service holds the built-in default profile.
        _profile = activeProfile.Current;
        ApplyProfile(_profile);
        SelectWithoutChange(_profile.Name);
        Profiles = activeProfile.Names;
        RefreshSummary();

        ShowUpgradeNotice();
        activeProfile.CurrentChanged += OnActiveProfileChanged;
        activeProfile.NamesChanged += OnActiveProfileNamesChanged;
        activeProfile.PendingUpgradeChanged += OnPendingUpgradeChanged;
    }

    /// <summary>Gets the files of the list, in the order they were added.</summary>
    public ObservableCollection<FileItemViewModel> Files { get; } = [];

    /// <summary>Gets the names of the profiles the user can choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Profiles { get; private set; }

    /// <summary>
    /// Gets or sets the name of the selected profile. Changing it by the user loads that profile and, when there are
    /// results, first asks whether to scan again; "no" puts the old selection back.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileName))]
    public partial string? SelectedProfileName { get; set; }

    /// <summary>Gets the name of the profile in use.</summary>
    public string ProfileName => _profile.Name;

    /// <summary>
    /// Gets a value indicating whether the profile in use was changed (edited, or another one chosen elsewhere) after files were
    /// scanned, so the results are of the old rules. Files added later use the new rules; "scan again" (<see cref="RescanCommand"/>)
    /// scans everything with them.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    public partial bool IsProfileStale { get; private set; }

    /// <summary>
    /// Gets the text of the bar that says a profile got new built-in kinds (it was written by an older version), or null when
    /// there is nothing to say.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpgradeNotice))]
    public partial string? UpgradeNoticeText { get; private set; }

    /// <summary>Gets a value indicating whether the bar about the new built-in kinds is shown.</summary>
    public bool HasUpgradeNotice => UpgradeNoticeText is not null;

    /// <summary>Gets one line per enabled built-in kind of the profile in use, with what happens to it.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ProfileKindLine> ProfileLines { get; private set; } = [];

    /// <summary>Gets the number of enabled custom rules of the profile in use.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomRuleCountText), nameof(HasCustomRules))]
    public partial int CustomRuleCount { get; private set; }

    /// <summary>Gets the text "N quy tắc riêng".</summary>
    public string CustomRuleCountText => ProfileSummaryFormatter.CustomRulesText(CustomRuleCount);

    /// <summary>Gets a value indicating whether the profile in use has custom rules.</summary>
    public bool HasCustomRules => CustomRuleCount > 0;

    /// <summary>Gets the profile the results in <see cref="ScannedResults"/> were found with (for the review step).</summary>
    public Profile ScanProfile => _profile;

    /// <summary>Gets the results of the files that were scanned completely, in list order (for the review step).</summary>
    public IReadOnlyList<FileScanResult> ScannedResults =>
        [.. Files.Where(file => file.State == FileScanState.Scanned && file.Result is not null).Select(file => file.Result!)];

    /// <summary>Gets a value indicating whether the list has no files, so the page shows the drop area.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Step1Current), nameof(Step1Done), nameof(Step2Pending), nameof(Step2Current), nameof(Step3Pending))]
    public partial bool IsEmpty { get; private set; } = true;

    /// <summary>Gets a value indicating whether a scan is running (also while paused).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseResumeCommand), nameof(CancelCommand))]
    public partial bool IsScanning { get; private set; }

    /// <summary>Gets a value indicating whether the running scan is paused.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseResumeText))]
    public partial bool IsPaused { get; private set; }

    /// <summary>Gets a value indicating whether every file is scanned or failed and nothing is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Step2Current), nameof(Step2Done), nameof(Step3Pending), nameof(Step3Current))]
    public partial bool IsFinished { get; private set; }

    /// <summary>Gets the text of the pause button: "Tạm dừng", or "Tiếp tục" while paused.</summary>
    public string PauseResumeText => IsPaused ? Strings.CleanFiles_Resume_Button : Strings.CleanFiles_Pause_Button;

    /// <summary>Gets a value indicating whether step 1 (choose files) is the current step.</summary>
    public bool Step1Current => IsEmpty;

    /// <summary>Gets a value indicating whether step 1 is done.</summary>
    public bool Step1Done => !IsEmpty;

    /// <summary>Gets a value indicating whether step 2 (scan) has not started.</summary>
    public bool Step2Pending => IsEmpty;

    /// <summary>Gets a value indicating whether step 2 is the current step (files are scanning, waiting or were cancelled).</summary>
    public bool Step2Current => !IsEmpty && !IsFinished;

    /// <summary>Gets a value indicating whether step 2 is done.</summary>
    public bool Step2Done => IsFinished;

    /// <summary>Gets a value indicating whether step 3 (review) has not started.</summary>
    public bool Step3Pending => !IsFinished;

    /// <summary>Gets a value indicating whether step 3 is the current step.</summary>
    public bool Step3Current => IsFinished;

    /// <summary>Gets the batch title, for example "6 file · 412 MB".</summary>
    [ObservableProperty]
    public partial string BatchTitle { get; private set; } = string.Empty;

    /// <summary>Gets the line under the title: "Đang quét song song N file", "Đang tạm dừng", "Đã quét xong" or "Đã hủy quét".</summary>
    [ObservableProperty]
    public partial string BatchStatusText { get; private set; } = string.Empty;

    /// <summary>Gets the progress text, for example "Đã quét 3/6 file · 41/78 sheet" (files only when no workbook is known).</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets the progress of the whole batch from 0 to 100.</summary>
    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    /// <summary>Gets the rounded time left, for example "Còn khoảng 25 giây"; null while it is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemainingText))]
    public partial string? RemainingText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="RemainingText"/> has text.</summary>
    public bool HasRemainingText => RemainingText is not null;

    /// <summary>Gets the number of phone numbers found, as text with the thousands separator ("8.412").</summary>
    [ObservableProperty]
    public partial string PhoneCountText { get; private set; } = "0";

    /// <summary>Gets the number of email addresses found, as text.</summary>
    [ObservableProperty]
    public partial string EmailCountText { get; private set; } = "0";

    /// <summary>Gets the number of identity documents found (citizen id, passport, tax code and so on), as text.</summary>
    [ObservableProperty]
    public partial string IdCountText { get; private set; } = "0";

    /// <summary>Gets the number of bank accounts and payment cards found, as text.</summary>
    [ObservableProperty]
    public partial string FinanceCountText { get; private set; } = "0";

    /// <summary>Gets the number of birth dates, plates, IP and MAC addresses and secrets found, as text.</summary>
    [ObservableProperty]
    public partial string OtherCountText { get; private set; } = "0";

    /// <summary>Gets the number of values found by custom rules, as text.</summary>
    [ObservableProperty]
    public partial string CustomCountText { get; private set; } = "0";

    /// <summary>Gets the total number of findings, as text; files being scanned count with what they found so far.</summary>
    [ObservableProperty]
    public partial string TotalFindingsText { get; private set; } = "0";

    /// <summary>Gets a value indicating whether the hint "you can already review finished files" is shown.</summary>
    [ObservableProperty]
    public partial bool HasReviewHint { get; private set; }

    /// <summary>Gets a value indicating whether some files were cancelled and can be scanned again.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueScanCommand))]
    public partial bool CanContinueScan { get; private set; }

    /// <summary>Gets a value indicating whether the list can be cleared (it has files and nothing is scanning).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearListCommand))]
    public partial bool CanClearList { get; private set; }

    /// <summary>Gets the one-line note about files that were left out (unsupported or already listed), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Notice"/> has text.</summary>
    public bool HasNotice => Notice is not null;

    /// <summary>Gets the warning about rules that were skipped or ran out of time, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRuleWarning))]
    public partial string? RuleWarning { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="RuleWarning"/> has text.</summary>
    public bool HasRuleWarning => RuleWarning is not null;

    /// <summary>Gets a value indicating whether at least one file is scanned completely, so it can be reviewed (also while the others are scanned).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReviewCommand))]
    public partial bool CanReview { get; private set; }

    /// <summary>
    /// Gets the review of the scanned files; null until the user opens it for the first time, and again after the files were
    /// scanned with another profile. It keeps the decisions of the user while the page shows something else.
    /// </summary>
    [ObservableProperty]
    public partial ReviewViewModel? ActiveReview { get; private set; }

    /// <summary>Gets a value indicating whether the page shows the review instead of the list of files.</summary>
    [ObservableProperty]
    public partial bool IsReviewing { get; private set; }

    /// <summary>
    /// Gets the export screen of the reviewed files; null until the user continues from the review, and again after the user
    /// went back to the review or finished. The page shows it before the review and the list of files.
    /// </summary>
    [ObservableProperty]
    public partial ExportViewModel? ActiveExport { get; private set; }

    /// <summary>Gets a value indicating whether the page shows the export screen.</summary>
    [ObservableProperty]
    public partial bool IsExporting { get; private set; }

    /// <summary>Gets the files cleaned recently that still exist, newest first; shown on the empty page.</summary>
    public ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    /// <summary>Gets a value indicating whether <see cref="RecentFiles"/> has entries.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearRecentCommand))]
    public partial bool HasRecentFiles { get; private set; }

    /// <summary>Gets a task that completes when the scan loop is idle (everything queued has been scanned).</summary>
    internal Task WhenScanFinishedAsync() => _loopTask;

    /// <summary>Gets a task that completes when the latest reading of the recent files is done.</summary>
    internal Task WhenRecentLoadedAsync() => _recentLoad;

    /// <summary>Gets a task that completes when the page is cleared after the export.</summary>
    internal Task WhenExportFinishedAsync() => _exportFinishing;

    /// <summary>Gets a task that completes when the latest change of profile (prompt, reload, rescan start) is done.</summary>
    internal Task WhenProfileChangedAsync() => _profileChange;

    /// <summary>
    /// Recalculates the remaining time from the current state. The estimate is also updated at every progress report; call
    /// this from a timer (about once a second) so it keeps moving while a long sheet is read. Does nothing when no scan runs.
    /// </summary>
    public void RefreshEstimate()
    {
        if (IsScanning)
        {
            RefreshSummary();
        }
    }

    /// <summary>
    /// Reads the settings and the profiles, and selects the profile used last (or the default one). Safe to call more than
    /// once: later calls return the same task. Failures fall back to the built-in default profile.
    /// </summary>
    /// <returns>A task that completes when the page is ready.</returns>
    public Task InitializeAsync() => _initialization ??= InitializeCoreAsync();

    /// <summary>
    /// Adds files and folders to the list and starts scanning what is new. Folders are searched including subfolders. This
    /// is also the entry point of drag and drop.
    /// </summary>
    /// <param name="paths">The paths the user gave.</param>
    /// <returns>A task that completes when the files are in the list and the scan has been started (not when it is done).</returns>
    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        List<string> requested = [.. paths];
        if (requested.Count == 0)
        {
            return;
        }

        await InitializeAsync();
        await _addGate.WaitAsync(_pageCancellation.Token);
        try
        {
            HashSet<string> existing = Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Walking folders and reading sizes is file system work: keep it off the UI thread.
            (CollectedInputFiles collected, List<(string Path, long Size)> sizes) = await Task.Run(() =>
            {
                CollectedInputFiles found = InputFileCollector.Collect(requested, existing);
                return (found, found.Accepted.Select(path => (path, ReadSize(path))).ToList());
            });

            foreach ((string path, long size) in sizes)
            {
                Files.Add(new FileItemViewModel(path, size) { IsPaused = IsPaused });
            }

            Notice = BuildNotice(collected);
            LogFilesAdded(sizes.Count, collected.UnsupportedCount, collected.DuplicateCount);
            RefreshSummary();
            EnsureLoopRunning();
        }
        finally
        {
            _addGate.Release();
        }
    }

    partial void OnSelectedProfileNameChanged(string? oldValue, string? newValue)
    {
        if (_suppressProfileChange || newValue is null)
        {
            return;
        }

        _profileChange = ChangeProfileAsync(oldValue, newValue);
    }

    [RelayCommand]
    private async Task PickFilesAsync()
    {
        IReadOnlyList<string> paths;
        try
        {
            paths = await _filePicker.PickFilesAsync(_pageCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            return;
        }

        await AddPathsAsync(paths);
    }

    [RelayCommand]
    private async Task PickFolderAsync()
    {
        string? folder;
        try
        {
            folder = await _filePicker.PickFolderAsync(_pageCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
            return;
        }

        if (!string.IsNullOrEmpty(folder))
        {
            await AddPathsAsync([folder]);
        }
    }

    [RelayCommand(CanExecute = nameof(IsScanning))]
    private void PauseResume()
    {
        if (IsPaused)
        {
            _pause.Resume();
            _estimate.Resume();
            SetPaused(false);
        }
        else
        {
            _pause.Pause();
            _estimate.Pause();
            SetPaused(true);
        }

        RefreshSummary();
    }

    [RelayCommand(CanExecute = nameof(IsScanning))]
    private async Task CancelAsync()
    {
        await StopLoopAsync();

        // Files that were added during the last round never started; they count as cancelled too.
        foreach (FileItemViewModel file in Files.Where(file => file.State == FileScanState.Queued))
        {
            file.MarkCancelled();
        }

        LogCancelled();
        RefreshSummary();
    }

    [RelayCommand(CanExecute = nameof(CanContinueScan))]
    private void ContinueScan()
    {
        foreach (FileItemViewModel file in Files.Where(file => file.State == FileScanState.Cancelled))
        {
            file.ResetToWaiting();
        }

        RefreshSummary();
        EnsureLoopRunning();
    }

    [RelayCommand(CanExecute = nameof(CanRemoveItem))]
    private void Remove(FileItemViewModel? item)
    {
        if (item is null || !item.CanRemove || !Files.Contains(item))
        {
            return;
        }

        // A waiting file of a running round is skipped by the runner when its turn comes; its result is never used.
        item.IsRemoved = true;
        Files.Remove(item);
        if (Files.Count == 0)
        {
            CancelRound();
            ResetPageNotes();
        }

        // The review drops the values of the file and keeps the other decisions; with nothing left to review it goes.
        if (ScannedResults.Count == 0)
        {
            DiscardReview();
        }
        else if (ActiveReview is not null)
        {
            _ = ActiveReview.RemoveFileAsync(item.Result?.Path ?? item.Path);
        }

        RefreshSummary();
    }

    private static bool CanRemoveItem(FileItemViewModel? item) => item is { CanRemove: true };

    [RelayCommand(CanExecute = nameof(CanClearList))]
    private void ClearList() => ClearListCore();

    private void ClearListCore()
    {
        foreach (FileItemViewModel file in Files)
        {
            file.IsRemoved = true;
        }

        Files.Clear();
        ResetPageNotes();
        DiscardReview();
        RefreshSummary();
    }

    // Adds a file of the "recent" list again and scans it at once, the same way as a file the user picked.
    [RelayCommand]
    private async Task ReAddRecentAsync(RecentFileViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        // The file can be gone since the list was made: then it just leaves the list.
        if (!await Task.Run(() => File.Exists(item.Path)))
        {
            RecentFiles.Remove(item);
            HasRecentFiles = RecentFiles.Count > 0;
            return;
        }

        await AddPathsAsync([item.Path]);
    }

    [RelayCommand(CanExecute = nameof(HasRecentFiles))]
    private async Task ClearRecentAsync()
    {
        try
        {
            // The settings service logs a failed save; the list then stays as it is saved.
            if (!await _settings.UpdateAsync(settings => settings.ClearRecentFiles(), _pageCancellation.Token))
            {
                return;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // A reading that is still running must not bring the old list back.
        _recentVersion++;
        RecentFiles.Clear();
        HasRecentFiles = false;
    }

    // Reads the recent files again and shows the ones that still exist (a missing file is hidden, not forgotten: a drive may be back later).
    private void StartRecentReload() => _recentLoad = ReloadRecentAsync();

    private async Task ReloadRecentAsync()
    {
        int version = ++_recentVersion;
        try
        {
            RecentFile[] entries = [.. _settings.Current.RecentFiles];

            // File.Exists can wait for a slow drive: the check stays off the UI thread.
            RecentFile[] existing = await Task.Run(() => entries.Where(entry => File.Exists(entry.Path)).ToArray(), _pageCancellation.Token);
            if (version != _recentVersion)
            {
                return;
            }

            DateTimeOffset now = _timeProvider.GetLocalNow();
            RecentFiles.Clear();
            foreach (RecentFile entry in existing)
            {
                RecentFiles.Add(new RecentFileViewModel(entry.Path, entry.CleanedAt, now, _timeProvider.LocalTimeZone, ReAddRecentCommand));
            }

            HasRecentFiles = RecentFiles.Count > 0;
        }
        catch (OperationCanceledException)
        {
            // The page was disposed.
        }
        catch (Exception exception)
        {
            LogRecentFailed(exception);
        }
    }

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    [RelayCommand]
    private void DismissReviewHint()
    {
        _reviewHintDismissed = true;
        HasReviewHint = false;
    }

    [RelayCommand]
    private void OpenRules() => _navigation.NavigateTo(NavKey.Rules);

    // The bar about the new kinds is told once: closing it, or going to see the kinds, ends it.
    [RelayCommand]
    private void OpenUpgradedRules()
    {
        _activeProfile.DismissUpgrade();
        _navigation.NavigateTo(NavKey.Rules);
    }

    [RelayCommand]
    private void DismissUpgradeNotice() => _activeProfile.DismissUpgrade();

    private void OnPendingUpgradeChanged(object? sender, EventArgs e) => ShowUpgradeNotice();

    private void ShowUpgradeNotice() =>
        UpgradeNoticeText = _activeProfile.PendingUpgrade is { } notice
            ? string.Format(CultureInfo.CurrentCulture, _upgradedFormat, notice.ProfileName, notice.AddedKinds)
            : null;

    // The "rules changed" bar: scans every file again with the profile in use, like a confirmed change of profile.
    [RelayCommand(CanExecute = nameof(IsProfileStale))]
    private async Task RescanAsync()
    {
        try
        {
            await _profileGate.WaitAsync(_pageCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            await RescanAllAsync(_activeProfile.Current);
        }
        catch (OperationCanceledException)
        {
            // The page was disposed.
        }
        catch (Exception exception)
        {
            LogProfileChangeFailed(exception);
        }
        finally
        {
            _profileGate.Release();
        }
    }

    [RelayCommand(CanExecute = nameof(CanReview))]
    private void Review()
    {
        IReadOnlyList<FileScanResult> scanned = ScannedResults;
        if (scanned.Count == 0)
        {
            return;
        }

        if (ActiveReview is null)
        {
            ReviewViewModel review = _reviewFactory.Create(_profile, scanned);
            review.BackRequested += OnReviewBackRequested;
            review.ExportRequested += OnReviewExportRequested;
            review.ProfileChanged += OnReviewProfileChanged;
            ActiveReview = review;

            // The table is built off the UI thread; the review reports its own failures in the log.
            _ = review.LoadAsync();
        }
        else
        {
            ActiveReview.UpdateScannedFiles(scanned);
        }

        IsReviewing = true;
    }

    private void OnReviewBackRequested(object? sender, EventArgs e) => IsReviewing = false;

    private void OnReviewExportRequested(object? sender, EventArgs e) => OpenExport();

    // The allowlist was saved by the review; the page keeps using the same profile without asking to scan again.
    private void OnReviewProfileChanged(object? sender, Profile profile)
    {
        _profile = profile;
        OnPropertyChanged(nameof(ScanProfile));
    }

    // The export starts from the settings in use now, so what the user changed on the settings page since the page started counts.
    private void OpenExport()
    {
        if (ActiveReview is not { } review || ActiveExport is not null)
        {
            return;
        }

        try
        {
            ExportOptions options = ExportOptions.FromSettings(_settings.Current, Environment.ProcessorCount);
            ExportRequest request = review.BuildExportRequest(options, [.. _invalidRules.Values], [.. _timedOutRuleIds]);

            // Files that are still scanning or waiting, and files that were scanned after the review was opened, are not exported.
            int excluded = Files.Count(file => file.State is FileScanState.Queued or FileScanState.Scanning) + review.PendingFileCount;
            ExportViewModel export = _exportFactory.Create(request, excluded);
            export.BackRequested += OnExportBackRequested;
            export.Finished += OnExportFinished;
            export.RestoreRequested += OnExportRestoreRequested;
            ActiveExport = export;
            IsExporting = true;
            LogExportOpened(request.Items.Count, excluded);
        }
        catch (Exception exception)
        {
            LogExportOpenFailed(exception);
        }
    }

    // Back to the review, which still holds every decision of the user.
    private void OnExportBackRequested(object? sender, EventArgs e) => DiscardExport();

    private void OnExportFinished(object? sender, EventArgs e) => _exportFinishing = FinishExportAsync();

    // The result stays as it is: the user can come back from the Restore page and still see it.
    private void OnExportRestoreRequested(object? sender, EventArgs e) => _navigation.NavigateTo(NavKey.Restore);

    // "Clean other files": the page goes back to the empty state, without asking.
    private async Task FinishExportAsync()
    {
        try
        {
            // A scan that is still running is of no use any more: the list is cleared.
            await StopLoopAsync();
            DiscardExport();
            ClearListCore();
            await _recentLoad;
        }
        catch (Exception exception)
        {
            LogExportFinishFailed(exception);
        }
    }

    private void DiscardExport()
    {
        if (ActiveExport is { } export)
        {
            export.BackRequested -= OnExportBackRequested;
            export.Finished -= OnExportFinished;
            export.RestoreRequested -= OnExportRestoreRequested;
            export.Dispose();
            ActiveExport = null;
        }

        IsExporting = false;
    }

    // The results of the review belong to one scan with one profile: when the files are scanned again it is dropped.
    private void DiscardReview()
    {
        DiscardExport();
        if (ActiveReview is { } review)
        {
            review.BackRequested -= OnReviewBackRequested;
            review.ExportRequested -= OnReviewExportRequested;
            review.ProfileChanged -= OnReviewProfileChanged;
            review.Dispose();
            ActiveReview = null;
        }

        IsReviewing = false;
    }

    private async Task InitializeCoreAsync()
    {
        CancellationToken ct = _pageCancellation.Token;

        // A file that cannot be read gives the default settings.
        await _settings.InitializeAsync(ct);

        // The service falls back to the built-in default profile when the profiles cannot be read.
        await _activeProfile.InitializeAsync(ct);

        StartRecentReload();
        Profile profile = _activeProfile.Current;
        ApplyProfile(profile);
        ShowProfileNames();
        _initialized = true;
    }

    // Replacing the list makes the drop-downs clear and restore their selection; none of that is a choice by the user.
    private void ShowProfileNames()
    {
        _suppressProfileChange = true;
        try
        {
            Profiles = _activeProfile.Names;
            SelectedProfileName = _profile.Name;
        }
        finally
        {
            _suppressProfileChange = false;
        }
    }

    private void OnActiveProfileNamesChanged(object? sender, EventArgs e)
    {
        if (_initialized)
        {
            ShowProfileNames();
        }
    }

    // Called on the UI thread when the profile in use changed anywhere in the app.
    private void OnActiveProfileChanged(object? sender, ProfileChangedEventArgs e)
    {
        // Before the page has started it takes the profile in use when it does; a change made by this page is handled by the page;
        // "always skip" in the review only grows the allowlist, which the review reports itself (OnReviewProfileChanged).
        if (!_initialized || e.Origin == ProfileChangeOrigin.Review)
        {
            return;
        }

        if (e.Reason == ProfileChangeReason.Edited)
        {
            ApplyEditedProfile(e.Profile);
        }
        else if (!_selectingProfile)
        {
            _profileChange = ChangeToSelectedAsync(e.Profile);
        }
    }

    private bool HasResults() => Files.Any(file => file.Result is not null || file.State == FileScanState.Scanning);

    // The profile in use was edited (or renamed): later rounds use it; what was scanned already stays and is marked as old.
    private void ApplyEditedProfile(Profile profile)
    {
        ApplyProfile(profile, keepWarnings: true);
        SelectWithoutChange(profile.Name);
        if (HasResults())
        {
            IsProfileStale = true;
        }
    }

    // The user chose a profile in this page's list: ask first when there are results, then make it the one in use everywhere.
    private async Task ChangeProfileAsync(string? previous, string name)
    {
        try
        {
            await _profileGate.WaitAsync(_pageCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (HasResults() && !await ConfirmRescanAsync(name))
            {
                SelectWithoutChange(previous);
                return;
            }

            // The service announces the choice to every page; this page already knows.
            ProfileOperationResult selected;
            _selectingProfile = true;
            try
            {
                selected = await _activeProfile.SelectAsync(name, _pageCancellation.Token);
            }
            finally
            {
                _selectingProfile = false;
            }

            if (!selected.IsSuccess)
            {
                LogProfileLoadFailed(selected.Error);
                SelectWithoutChange(previous);
                return;
            }

            await RescanAllAsync(_activeProfile.Current);
        }
        catch (OperationCanceledException)
        {
            SelectWithoutChange(previous);
        }
        catch (Exception exception)
        {
            LogProfileChangeFailed(exception);
            SelectWithoutChange(previous);
        }
        finally
        {
            _profileGate.Release();
        }
    }

    // Another page chose a profile. The choice is global, so it cannot be undone from here: with results the user is asked whether
    // to scan again; "no" keeps the old results, marked as old, and later files use the new profile.
    private async Task ChangeToSelectedAsync(Profile profile)
    {
        try
        {
            await _profileGate.WaitAsync(_pageCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            SelectWithoutChange(profile.Name);
            if (!HasResults())
            {
                ApplyProfile(profile);
                IsProfileStale = false;
            }
            else if (await ConfirmRescanAsync(profile.Name))
            {
                await RescanAllAsync(profile);
            }
            else
            {
                ApplyProfile(profile, keepWarnings: true);
                IsProfileStale = true;
            }
        }
        catch (OperationCanceledException)
        {
            // The page was disposed.
        }
        catch (Exception exception)
        {
            LogProfileChangeFailed(exception);
        }
        finally
        {
            _profileGate.Release();
        }
    }

    private Task<bool> ConfirmRescanAsync(string profileName) =>
        _dialogs.ConfirmAsync(
            Strings.CleanFiles_Rescan_Title_Text,
            string.Format(CultureInfo.CurrentCulture, _rescanMessageFormat, Files.Count, profileName),
            Strings.CleanFiles_Rescan_Primary_Button,
            Strings.CleanFiles_Rescan_Close_Button,
            _pageCancellation.Token);

    // Scans every file again with the profile: the running round is ended, the review of the old results is dropped.
    private async Task RescanAllAsync(Profile profile)
    {
        await StopLoopAsync();
        ApplyProfile(profile);
        DiscardReview();
        IsProfileStale = false;

        if (Files.Count > 0)
        {
            foreach (FileItemViewModel file in Files)
            {
                file.ResetToWaiting();
            }

            LogRescan(Files.Count);
            RefreshSummary();
            EnsureLoopRunning();
        }
    }
    // Puts a selection back (or sets the first one) without starting another change of profile.
    private void SelectWithoutChange(string? name)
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

    // keepWarnings: the files scanned before keep their rule warnings, so the names of the old rules stay known.
    private void ApplyProfile(Profile profile, bool keepWarnings = false)
    {
        _profile = profile;
        if (keepWarnings)
        {
            foreach (Rule rule in profile.Rules)
            {
                _ruleNames[rule.Id] = rule.Name;
            }
        }
        else
        {
            _ruleNames = profile.Rules.ToDictionary(rule => rule.Id, rule => rule.Name);
            _invalidRules.Clear();
            _timedOutRuleIds.Clear();
            RuleWarning = null;
        }

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(profile);
        ProfileLines = card.Kinds;
        CustomRuleCount = card.CustomRuleCount;
        OnPropertyChanged(nameof(ProfileName));
    }

    private void EnsureLoopRunning()
    {
        if (_loopRunning || !Files.Any(file => file.State == FileScanState.Queued && !file.IsRemoved))
        {
            return;
        }

        _stopRequested = false;
        _pause = new PauseGate();
        _loopRunning = true;
        SetPaused(false);
        _estimate.Start();
        IsScanning = true;
        RefreshSummary();
        _loopTask = RunLoopAsync();
    }

    private async Task RunLoopAsync()
    {
        try
        {
            while (!_stopRequested)
            {
                List<FileItemViewModel> round = [.. Files.Where(file => file.State == FileScanState.Queued && !file.IsRemoved)];
                if (round.Count == 0)
                {
                    break;
                }

                await RunRoundAsync(round);
            }
        }
        catch (Exception exception)
        {
            LogLoopFailed(exception);
        }
        finally
        {
            _pause.Resume();
            SetPaused(false);
            _estimate.Stop();
            _loopRunning = false;
            IsScanning = false;
            RefreshSummary();
        }
    }

    private async Task RunRoundAsync(List<FileItemViewModel> round)
    {
        List<string> paths = [.. round.Select(file => file.Path)];
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_pageCancellation.Token);
        _roundCancellation = cancellation;
        if (_stopRequested)
        {
            cancellation.Cancel();
        }

        Profile profile = _profile;
        // Read at the start of every round, so a change of the setting counts from the next round (a running round is not touched).
        var options = new BatchOptions(_settings.Current.EffectiveParallelFiles(Environment.ProcessorCount));
        PauseGate pause = _pause;
        var progress = new RoundProgress(this, round);
        LogRoundStarted(round.Count, options.MaxParallelFiles);

        try
        {
            // The runner prepares every path before its first await, so the call goes to the pool to keep the UI free.
            ScanJob job = await Task.Run(
                () => _runner.ScanAsync(paths, profile, options, progress, pause, index => round[index].IsRemoved, cancellation.Token),
                CancellationToken.None);

            // Progress reports are posted before the job returns; this fills in anything that was missed.
            for (int i = 0; i < round.Count; i++)
            {
                if (!round[i].IsRemoved && round[i].Result is null)
                {
                    round[i].Finish(job.Files[i]);
                }
            }

            CollectRuleWarnings(job);
            int scannedCount = job.Files.Count(file => file.Status == FileScanState.Scanned);
            int failedCount = job.Files.Count(file => file.Status == FileScanState.Failed);
            LogRoundFinished(scannedCount, failedCount);
        }
        catch (OperationCanceledException)
        {
            // Only the page being disposed ends a round this way; the files are marked below.
        }
        catch (Exception exception)
        {
            LogRoundFailed(exception);
        }
        finally
        {
            _roundCancellation = null;

            // Whatever the round could not finish is offered for scanning again instead of looping for ever.
            foreach (FileItemViewModel file in round.Where(file => !file.IsRemoved && file.Result is null))
            {
                file.MarkCancelled();
            }

            RemoveCommand.NotifyCanExecuteChanged();
            RefreshSummary();
        }
    }

    private async Task StopLoopAsync()
    {
        if (!_loopRunning)
        {
            return;
        }

        _stopRequested = true;
        CancelRound();
        await _loopTask;
    }

    private void CancelRound()
    {
        try
        {
            _roundCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The round ended just now.
        }
    }

    private void SetPaused(bool paused)
    {
        IsPaused = paused;
        foreach (FileItemViewModel file in Files)
        {
            file.IsPaused = paused;
        }
    }

    // Called for every progress report, on the UI thread (or on the reporting thread without a UI context).
    private void ApplyProgress(List<FileItemViewModel> round, ScanProgress progress)
    {
        if ((uint)progress.FileIndex >= (uint)round.Count)
        {
            return;
        }

        FileItemViewModel file = round[progress.FileIndex];
        if (file.IsRemoved)
        {
            return;
        }

        FileScanState before = file.State;
        file.IsPaused = IsPaused;
        file.Apply(progress);
        if (before != file.State)
        {
            RemoveCommand.NotifyCanExecuteChanged();
        }

        RefreshSummary();
    }

    private void CollectRuleWarnings(ScanJob job)
    {
        foreach (InvalidRule rule in job.InvalidRules)
        {
            _invalidRules.TryAdd(rule.RuleId, rule);
        }

        foreach (string id in job.TimedOutRuleIds)
        {
            _timedOutRuleIds.Add(id);
        }

        RuleWarning = BuildRuleWarning();
    }

    private string? BuildRuleWarning()
    {
        List<string> parts = [];
        if (_invalidRules.Count > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _invalidRulesFormat, JoinRuleNames(_invalidRules.Keys)));
        }

        if (_timedOutRuleIds.Count > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _timedOutRulesFormat, JoinRuleNames(_timedOutRuleIds)));
        }

        return parts.Count == 0 ? null : string.Join(' ', parts);
    }

    private string JoinRuleNames(IEnumerable<string> ruleIds) =>
        string.Join(
            Strings.Common_ListSeparator_Text,
            ruleIds.Select(id => _ruleNames.GetValueOrDefault(id, id)).Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCulture));

    private void ResetPageNotes()
    {
        Notice = null;
        IsProfileStale = false;
        _invalidRules.Clear();
        _timedOutRuleIds.Clear();
        RuleWarning = null;
        _reviewHintDismissed = false;
    }

    private static string? BuildNotice(CollectedInputFiles collected)
    {
        string? skipped = null;
        if (collected.UnsupportedExtensions.Count > 0)
        {
            string extensions = string.Join(
                Strings.Common_ListSeparator_Text,
                collected.UnsupportedExtensions.Select(extension => extension.Length == 0 ? Strings.CleanFiles_Notice_NoExtension_Text : extension));
            skipped = string.Format(CultureInfo.CurrentCulture, _skippedFormat, collected.UnsupportedCount, extensions);
        }

        if (collected.DuplicateCount == 0)
        {
            return skipped;
        }

        return skipped is null
            ? string.Format(CultureInfo.CurrentCulture, _duplicateOnlyFormat, collected.DuplicateCount)
            : skipped + Strings.CleanFiles_Notice_Join_Text + string.Format(CultureInfo.CurrentCulture, _duplicateJoinedFormat, collected.DuplicateCount);
    }

    private static long ReadSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The size is only shown; a file that cannot be measured now fails properly when it is scanned.
            return 0;
        }
    }

    // Recomputes everything the page shows from the files; cheap enough to run after every progress report.
    private void RefreshSummary()
    {
        int total = Files.Count;
        int done = 0;
        int scanning = 0;
        int scanned = 0;
        int cancelled = 0;
        int sheetsDone = 0;
        int sheetsTotal = 0;
        int phone = 0;
        int email = 0;
        int id = 0;
        int finance = 0;
        int other = 0;
        int custom = 0;
        int inProgressFindings = 0;
        long bytes = 0;
        List<double> inProgress = [];

        foreach (FileItemViewModel file in Files)
        {
            bytes += file.SizeBytes;
            sheetsDone += file.SheetsDone;
            sheetsTotal += file.SheetsTotal;
            switch (file.State)
            {
                case FileScanState.Scanned:
                    scanned++;
                    done++;
                    if (file.Result is { } result)
                    {
                        foreach ((FindingKind kind, int count) in result.CountsByKind)
                        {
                            switch (kind)
                            {
                                case FindingKind.Phone:
                                    phone += count;
                                    continue;
                                case FindingKind.Email:
                                    email += count;
                                    continue;
                            }

                            switch (FindingKinds.CategoryOf(kind))
                            {
                                case FindingCategory.Identity:
                                    id += count;
                                    break;
                                case FindingCategory.Finance:
                                    finance += count;
                                    break;
                                case FindingCategory.Other:
                                    other += count;
                                    break;
                                default:
                                    custom += count;
                                    break;
                            }
                        }
                    }

                    break;
                case FileScanState.Failed:
                    done++;
                    break;
                case FileScanState.Scanning:
                    scanning++;
                    inProgressFindings += file.FindingsSoFar;
                    inProgress.Add(file.SheetsTotal > 0 ? (double)file.SheetsDone / file.SheetsTotal : 0);
                    break;
                case FileScanState.Cancelled:
                    cancelled++;
                    break;
            }
        }

        bool empty = total == 0;
        bool finished = !empty && !IsScanning && done == total;
        double fraction = ScanEstimate.Fraction(done, total, inProgress);

        bool becameEmpty = empty && !IsEmpty;
        IsEmpty = empty;
        IsFinished = finished;
        CanContinueScan = !IsScanning && cancelled > 0;
        CanClearList = !IsScanning && !empty;
        BatchTitle = empty ? string.Empty : string.Format(CultureInfo.CurrentCulture, _batchTitleFormat, total, FileSizeFormatter.Format(bytes));
        BatchStatusText = BuildStatusText(empty, finished, scanning, cancelled);
        ProgressText = empty ? string.Empty : sheetsTotal > 0
            ? string.Format(CultureInfo.CurrentCulture, _progressFilesSheetsFormat, done, total, sheetsDone, sheetsTotal)
            : string.Format(CultureInfo.CurrentCulture, _progressFilesFormat, done, total);
        ProgressValue = 100 * fraction;
        RemainingText = IsScanning ? _estimate.GetRemainingText(done, fraction) : null;
        PhoneCountText = FileSizeFormatter.FormatCount(phone);
        EmailCountText = FileSizeFormatter.FormatCount(email);
        IdCountText = FileSizeFormatter.FormatCount(id);
        FinanceCountText = FileSizeFormatter.FormatCount(finance);
        OtherCountText = FileSizeFormatter.FormatCount(other);
        CustomCountText = FileSizeFormatter.FormatCount(custom);
        TotalFindingsText = FileSizeFormatter.FormatCount(phone + email + id + finance + other + custom + inProgressFindings);
        HasReviewHint = IsScanning && scanned > 0 && !_reviewHintDismissed;
        CanReview = scanned > 0;
        ActiveReview?.UpdateScannedFiles(ScannedResults);

        // The empty page shows the recent files; after a clear or a finished export they may have changed.
        if (becameEmpty)
        {
            StartRecentReload();
        }
    }

    private string BuildStatusText(bool empty, bool finished, int scanning, int cancelled)
    {
        if (empty)
        {
            return string.Empty;
        }

        if (IsScanning)
        {
            if (IsPaused)
            {
                return Strings.CleanFiles_Status_Paused_Text;
            }

            return scanning > 0
                ? string.Format(CultureInfo.CurrentCulture, _parallelFormat, scanning)
                : Strings.CleanFiles_Status_Scanning_Text;
        }

        if (finished)
        {
            return Strings.CleanFiles_Batch_Finished_Text;
        }

        return cancelled > 0 ? Strings.CleanFiles_Batch_Cancelled_Text : string.Empty;
    }

    /// <summary>Carries the progress reports of one round to the view model on the UI thread.</summary>
    private sealed class RoundProgress(CleanFilesViewModel owner, List<FileItemViewModel> round) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value)
        {
            if (owner._uiContext is { } context)
            {
                // Post keeps the order of the reports and never blocks a worker.
                context.Post(_ => owner.ApplyProgress(round, value), null);
                return;
            }

            lock (owner._progressLock)
            {
                owner.ApplyProgress(round, value);
            }
        }
    }

    // Log messages carry counts and codes only, never file content or values.
    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Count} files to the list ({Unsupported} unsupported files, {Duplicates} duplicates left out)")]
    private partial void LogFilesAdded(int count, int unsupported, int duplicates);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan round started: {Count} files, {Parallel} at a time")]
    private partial void LogRoundStarted(int count, int parallel);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan round finished: {Scanned} scanned, {Failed} failed")]
    private partial void LogRoundFinished(int scanned, int failed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan cancelled by the user")]
    private partial void LogCancelled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Profile changed: scanning {Count} files again")]
    private partial void LogRescan(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Loading the selected profile failed ({Error})")]
    private partial void LogProfileLoadFailed(ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The file picker failed")]
    private partial void LogPickerFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Changing the profile failed")]
    private partial void LogProfileChangeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Export screen opened: {Files} files, {Excluded} files left out")]
    private partial void LogExportOpened(int files, int excluded);

    [LoggerMessage(Level = LogLevel.Error, Message = "Opening the export screen failed")]
    private partial void LogExportOpenFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Clearing the page after the export failed")]
    private partial void LogExportFinishFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading or clearing the recent files failed")]
    private partial void LogRecentFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A scan round failed")]
    private partial void LogRoundFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The scan loop failed")]
    private partial void LogLoopFailed(Exception exception);

    /// <inheritdoc />
    public void Dispose()
    {
        _activeProfile.CurrentChanged -= OnActiveProfileChanged;
        _activeProfile.NamesChanged -= OnActiveProfileNamesChanged;
        _activeProfile.PendingUpgradeChanged -= OnPendingUpgradeChanged;
        _stopRequested = true;
        _pageCancellation.Cancel();
        _pause.Resume();
        ActiveExport?.Dispose();
        ActiveReview?.Dispose();
    }
}
