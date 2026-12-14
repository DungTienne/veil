using System.Collections.ObjectModel;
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

namespace Veil.App.ViewModels.Review;

/// <summary>
/// The review screen (F05, F07): the values found in the scanned files, grouped by value, with filters, the decision of the
/// user for every value (replace, leave, replace some places, always leave), the result of the replacement as a preview,
/// and the request that the export (#17) takes. Neither file content nor any value is logged; the log has counts only.
/// </summary>
/// <remarks>
/// <para>
/// Threading: the view model belongs to the UI thread. The grouping, the filters of a large table and the preview run on a
/// worker thread or are cheap loops; their results are applied on the UI thread, where <c>await</c> comes back to the
/// synchronization context. Without a context (unit tests) the continuations run on the pool, one step at a time.
/// </para>
/// <para>
/// While <see cref="IsLoading"/> is true the table is being built again (files were added or removed): decisions made in that
/// time would be lost, so the view should keep the table disabled.
/// </para>
/// </remarks>
public sealed partial class ReviewViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan _defaultDebounce = TimeSpan.FromMilliseconds(300);

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _subtitleFormat = CompositeFormat.Parse(Strings.Review_Subtitle_Format);
    private static readonly CompositeFormat _bulkCountFormat = CompositeFormat.Parse(Strings.Review_Bulk_Count_Format);
    private static readonly CompositeFormat _pendingFormat = CompositeFormat.Parse(Strings.Review_Pending_Notice_Format);
    private static readonly CompositeFormat _allowedLineFormat = CompositeFormat.Parse(Strings.Review_Allowed_Line_Format);
    private static readonly CompositeFormat _noticeAllowlistedFormat = CompositeFormat.Parse(Strings.Review_Notice_Allowlisted_Format);

    private readonly IActiveProfileService _activeProfile;
    private readonly ISettingsService _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReviewViewModel> _logger;
    private readonly TimeSpan _debounce;
    private readonly PreviewCompute _computePreview;
    private readonly IReadOnlyList<FileScanResult> _initialResults;

    // Ends everything when the review is disposed. Not disposed itself: a late Cancel() must not throw.
    private readonly CancellationTokenSource _lifetime = new();

    // Building the table again, and saving the allowlist, are one at a time.
    private readonly SemaphoreSlim _rebuildGate = new(1, 1);
    private readonly SemaphoreSlim _allowlistGate = new(1, 1);

    // The values that were put on the allowlist in this review; a table built again marks them again.
    private readonly HashSet<ValueGroupKey> _allowlistedKeys = [];

    private Profile _profile;
    private ReviewSession _session = ReviewSession.Build([]);
    private ValueGroupViewModel[] _allGroups = [];
    private ReviewFileItemViewModel _allFilesItem = new();
    private HashSet<string> _reviewedPaths = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<FileScanResult> _pendingFiles = [];
    private Task? _loadTask;

    /// <summary>Initializes the review with the default delay of 0.3 s; call <see cref="LoadAsync"/> to build it.</summary>
    /// <param name="profile">The profile the files were scanned with.</param>
    /// <param name="results">The files that were scanned completely, in list order.</param>
    /// <param name="activeProfile">Saves the profile when values are added to the allowlist.</param>
    /// <param name="settings">Tells whether values start hidden, and when that setting changes while the review is open.</param>
    /// <param name="timeProvider">The clock of the delays of the search and of the preview.</param>
    /// <param name="logger">Receives counts only, never values.</param>
    public ReviewViewModel(
        Profile profile,
        IReadOnlyList<FileScanResult> results,
        IActiveProfileService activeProfile,
        ISettingsService settings,
        TimeProvider timeProvider,
        ILogger<ReviewViewModel> logger)
        : this(profile, results, activeProfile, settings, timeProvider, logger, _defaultDebounce, computePreview: null)
    {
    }

    /// <summary>Initializes the review with explicit delay and preview function (tests pass their own).</summary>
    /// <param name="profile">The profile the files were scanned with.</param>
    /// <param name="results">The files that were scanned completely, in list order.</param>
    /// <param name="activeProfile">Saves the profile when values are added to the allowlist.</param>
    /// <param name="settings">Tells whether values start hidden, and when that setting changes while the review is open.</param>
    /// <param name="timeProvider">The clock of the delays of the search and of the preview.</param>
    /// <param name="logger">Receives counts only, never values.</param>
    /// <param name="debounce">How long a search or a decision must stay unchanged before the table or the preview is updated; zero updates at once.</param>
    /// <param name="computePreview">Computes the preview; null uses <see cref="ReviewPreview"/>.</param>
    internal ReviewViewModel(
        Profile profile,
        IReadOnlyList<FileScanResult> results,
        IActiveProfileService activeProfile,
        ISettingsService settings,
        TimeProvider timeProvider,
        ILogger<ReviewViewModel> logger,
        TimeSpan debounce,
        PreviewCompute? computePreview)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(activeProfile);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _profile = profile;
        _initialResults = [.. results.Where(IsScanned)];
        _activeProfile = activeProfile;
        _settings = settings;
        _timeProvider = timeProvider;
        _logger = logger;
        _debounce = debounce;
        _computePreview = computePreview ?? ((scanProfile, items, overrides) => ReviewPreview.Compute(scanProfile, items, overrides));

        // The filters are set up one after the other; the table is built when the review is loaded.
        _suspendFiltering++;
        Files = [_allFilesItem];
        SelectedFile = _allFilesItem;
        ConfidenceChoices =
        [
            new ConfidenceChoice(ReviewConfidenceFilter.Any, Strings.Review_Confidence_Any_Text),
            new ConfidenceChoice(ReviewConfidenceFilter.High, Strings.Review_Confidence_High_Text),
            new ConfidenceChoice(ReviewConfidenceFilter.Medium, Strings.Review_Confidence_Medium_Text),
        ];
        SelectedConfidence = ConfidenceChoices[0];
        _suspendFiltering--;
        SelectedGroups.CollectionChanged += (_, _) => OnSelectedGroupsChanged();
        IsLoading = true;

        // The setting is the default when the review opens; the eye button changes it for this review only and never saves it.
        AreValuesHidden = settings.Current.HideValuesInReview;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>Occurs when the user leaves the review (the decisions are kept in this object).</summary>
    public event EventHandler? BackRequested;

    /// <summary>Occurs when the user continues to the export; the page takes <see cref="BuildExportRequest"/> and shows the export.</summary>
    public event EventHandler? ExportRequested;

    /// <summary>Occurs after the allowlist of the profile was changed and saved (by "always skip" or by undoing it), with the new profile.</summary>
    public event EventHandler<Profile>? ProfileChanged;

    /// <summary>Gets the name of the profile of the scan.</summary>
    public string ProfileName => _profile.Name;

    /// <summary>Gets the profile of the scan, with the allowlist as it is now.</summary>
    internal Profile Profile => _profile;

    /// <summary>Gets a value indicating whether the table is being built (the first time, or again after files were added or removed).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>Gets a value indicating whether the scanned files have no finding at all.</summary>
    [ObservableProperty]
    public partial bool HasGroups { get; private set; }

    /// <summary>Gets the line under the title: <c>5 file · 10.596 phát hiện, gom thành 3.142 giá trị khác nhau</c>.</summary>
    [ObservableProperty]
    public partial string SubtitleText { get; private set; } = string.Empty;

    /// <summary>Gets the entries of the file list: "all files" first, then one per file in export order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ReviewFileItemViewModel> Files { get; private set; }

    /// <summary>Gets the file the table is narrowed to; "all files" shows every value. The decisions apply to every file either way.</summary>
    [ObservableProperty]
    public partial ReviewFileItemViewModel SelectedFile { get; set; }

    /// <summary>Gets the summary tiles above the table.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ReviewTileViewModel> Tiles { get; private set; } = [];

    /// <summary>Gets the tile that filters the table.</summary>
    [ObservableProperty]
    public partial ReviewTileKind ActiveTileKind { get; private set; } = ReviewTileKind.All;

    /// <summary>Gets the choices of the confidence filter.</summary>
    public IReadOnlyList<ConfidenceChoice> ConfidenceChoices { get; }

    /// <summary>Gets or sets the confidence the table is narrowed to.</summary>
    [ObservableProperty]
    public partial ConfidenceChoice SelectedConfidence { get; set; }

    /// <summary>Gets the sheets of the selected workbook, "every sheet" first; empty unless one workbook is selected.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SheetChoice> SheetChoices { get; private set; } = [];

    /// <summary>Gets or sets the sheet the table is narrowed to.</summary>
    [ObservableProperty]
    public partial SheetChoice? SelectedSheetChoice { get; set; }

    /// <summary>Gets a value indicating whether the sheet filter is shown (one workbook with sheets is selected).</summary>
    [ObservableProperty]
    public partial bool HasSheetFilter { get; private set; }

    /// <summary>Gets or sets the search text; the table follows 0.3 s after the last change.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Gets the rows of the table: the values that pass every filter, most frequent first. The list is replaced, never edited.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ValueGroupViewModel> FilteredGroups { get; private set; } = [];

    /// <summary>Gets <see cref="FilteredGroups"/>'s count with the thousands separator.</summary>
    [ObservableProperty]
    public partial string FilteredCountText { get; private set; } = "0";

    /// <summary>Gets the value shown in the detail pane (the row the user clicked).</summary>
    [ObservableProperty]
    public partial ValueGroupViewModel? SelectedGroup { get; set; }

    /// <summary>Gets the rows selected for the bulk bar (Ctrl or Shift click).</summary>
    public ObservableCollection<ValueGroupViewModel> SelectedGroups { get; } = [];

    /// <summary>Gets a value indicating whether at least one row is selected, so the bulk commands work.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BulkProcessCommand), nameof(BulkSkipCommand), nameof(BulkAlwaysSkipCommand))]
    public partial bool HasSelectedGroups { get; private set; }

    /// <summary>Gets a value indicating whether several rows are selected, which is when the bulk bar is shown.</summary>
    [ObservableProperty]
    public partial bool HasBulkSelection { get; private set; }

    /// <summary>Gets <c>3 giá trị đang chọn</c>.</summary>
    [ObservableProperty]
    public partial string BulkCountText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the values and their context are hidden behind bullets.</summary>
    [ObservableProperty]
    public partial bool AreValuesHidden { get; private set; }

    /// <summary>Gets a value indicating whether the export can start: the review holds at least one file.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    [NotifyPropertyChangedFor(nameof(ContinueToolTip))]
    public partial bool IsExportAvailable { get; private set; }

    /// <summary>Gets the tooltip of the "continue" button: empty while it can be used, the reason when there is no file.</summary>
    public string ContinueToolTip => IsExportAvailable ? string.Empty : Strings.Review_Continue_Unavailable_Tooltip;

    /// <summary>Gets the text of the notice bar (allowlist added, or an error); null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice), nameof(IsErrorNotice), nameof(IsAllowlistNotice))]
    public partial string? NoticeText { get; private set; }

    /// <summary>Gets what kind of message the notice bar shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice), nameof(IsErrorNotice), nameof(IsAllowlistNotice))]
    public partial ReviewNoticeKind NoticeKind { get; private set; }

    /// <summary>Gets a value indicating whether the notice bar is shown.</summary>
    public bool HasNotice => NoticeKind != ReviewNoticeKind.None && NoticeText is not null;

    /// <summary>Gets a value indicating whether the notice is an error.</summary>
    public bool IsErrorNotice => NoticeKind == ReviewNoticeKind.Error;

    /// <summary>Gets a value indicating whether the notice says values were added to the allowlist (it offers to undo this).</summary>
    public bool IsAllowlistNotice => NoticeKind == ReviewNoticeKind.AllowlistAdded;

    /// <summary>Gets the number of files that were scanned after the review was opened and are not in it yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingFiles), nameof(PendingFilesText))]
    [NotifyCanExecuteChangedFor(nameof(AddPendingFilesCommand))]
    public partial int PendingFileCount { get; private set; }

    /// <summary>Gets a value indicating whether finished files wait to be added.</summary>
    public bool HasPendingFiles => PendingFileCount > 0;

    /// <summary>Gets <c>Có thêm 2 file đã quét xong</c>.</summary>
    public string PendingFilesText => string.Format(CultureInfo.CurrentCulture, _pendingFormat, PendingFileCount);

    /// <summary>Gets the number of values that will be replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProcessCountText))]
    public partial int ProcessCount { get; private set; }

    /// <summary>Gets the number of values that stay as they are (left, or on the allowlist).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SkipCountText))]
    public partial int SkipCount { get; private set; }

    /// <summary>Gets the number of values of medium confidence that will be replaced, which the user may want to look at again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MediumCountText))]
    public partial int MediumCount { get; private set; }

    /// <summary>Gets <see cref="ProcessCount"/> with the thousands separator.</summary>
    public string ProcessCountText => FileSizeFormatter.FormatCount(ProcessCount);

    /// <summary>Gets <see cref="SkipCount"/> with the thousands separator.</summary>
    public string SkipCountText => FileSizeFormatter.FormatCount(SkipCount);

    /// <summary>Gets <see cref="MediumCount"/> with the thousands separator.</summary>
    public string MediumCountText => FileSizeFormatter.FormatCount(MediumCount);

    /// <summary>Gets the line about findings that were on the allowlist before the scan; null when there are none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAllowedLine))]
    public partial string? AllowedLineText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="AllowedLineText"/> has text.</summary>
    public bool HasAllowedLine => AllowedLineText is not null;

    /// <summary>Gets the state of the checkbox of the table header: checked when every row of the table is replaced, null when some are.</summary>
    [ObservableProperty]
    public partial bool? AllFilteredChecked { get; private set; } = false;

    /// <summary>Gets the choices of the "how to handle this value" list.</summary>
    public IReadOnlyList<OverrideChoice> OverrideChoices { get; } = OverrideChoice.All;

    /// <summary>Gets the files of the review in export order.</summary>
    internal IReadOnlyList<FileScanResult> ReviewedFiles => _session.Files;

    /// <summary>Gets every value of the review, the most frequent first.</summary>
    internal IReadOnlyList<ValueGroupViewModel> AllGroups => _allGroups;

    /// <summary>
    /// Builds the table from the files given to the constructor. Safe to call more than once: later calls return the same task.
    /// Failures are logged and leave the table empty.
    /// </summary>
    /// <returns>A task that completes when the table is shown.</returns>
    public Task LoadAsync() => _loadTask ??= RebuildAsync(_initialResults);

    /// <summary>Gets a task that completes when everything scheduled (the table, the search, the preview) is done.</summary>
    internal Task WhenIdleAsync() => Task.WhenAll(_loadTask ?? Task.CompletedTask, _latestSearch, _latestPreview, _latestRebuild);

    /// <inheritdoc />
    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _lifetime.Cancel();
        _searchCancellation?.Cancel();
        _previewCancellation?.Cancel();
    }

    /// <summary>
    /// Takes note of the files that finished scanning. The files that are not in the review yet are offered by
    /// <see cref="PendingFileCount"/> and added by <see cref="AddPendingFilesCommand"/>.
    /// </summary>
    /// <param name="scanned">Every file of the page that was scanned completely, in list order.</param>
    public void UpdateScannedFiles(IReadOnlyList<FileScanResult> scanned)
    {
        ArgumentNullException.ThrowIfNull(scanned);

        List<FileScanResult> pending = [.. scanned.Where(file => IsScanned(file) && !_reviewedPaths.Contains(file.Path))];
        _pendingFiles = pending;
        PendingFileCount = pending.Count;
    }

    /// <summary>
    /// Adds files to the review. The table is built again; every decision about the values that were there is kept, and a value
    /// that is also in the new files gets the places of the new files with the same decision.
    /// </summary>
    /// <param name="results">The files that were scanned completely; files that are in the review already are ignored.</param>
    /// <returns>A task that completes when the table is built again.</returns>
    public Task AddFilesAsync(IReadOnlyList<FileScanResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        // The first load decides which files were there at the start; adding files before it would be lost.
        Task start = LoadAsync();
        return start.IsCompleted ? AddAfterLoadAsync(results) : AddWhenLoadedAsync(start, results);
    }

    /// <summary>Takes a file out of the review: its places disappear, a value without a place disappears, every other decision stays.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>A task that completes when the table is built again.</returns>
    public Task RemoveFileAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        Task start = LoadAsync();
        return start.IsCompleted ? RemoveAfterLoadAsync(path) : RemoveWhenLoadedAsync(start, path);
    }

    [RelayCommand(CanExecute = nameof(HasPendingFiles))]
    private Task AddPendingFilesAsync() => AddFilesAsync(_pendingFiles);

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    // Not while the table is built again: a decision made then could be lost and the request would be incomplete.
    [RelayCommand(CanExecute = nameof(CanContinue))]
    private void Continue() => ExportRequested?.Invoke(this, EventArgs.Empty);

    private bool CanContinue() => IsExportAvailable && !IsLoading;

    [RelayCommand]
    private void ToggleHideValues()
    {
        SetValuesHidden(!AreValuesHidden);
    }

    private void SetValuesHidden(bool hidden)
    {
        AreValuesHidden = hidden;
        foreach (ValueGroupViewModel group in _allGroups)
        {
            group.SetHidden(hidden);
        }
    }

    // Changing the setting while the review is open counts at once; any other change leaves the eye button as the user set it.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Old.HideValuesInReview != e.New.HideValuesInReview)
        {
            SetValuesHidden(e.New.HideValuesInReview);
        }
    }

    private static bool IsScanned(FileScanResult file) => file.Status == FileScanState.Scanned;

    private async Task AddWhenLoadedAsync(Task start, IReadOnlyList<FileScanResult> results)
    {
        await start;
        await AddAfterLoadAsync(results);
    }

    private Task AddAfterLoadAsync(IReadOnlyList<FileScanResult> results)
    {
        List<FileScanResult> added = [.. results.Where(file => IsScanned(file) && !_reviewedPaths.Contains(file.Path))];
        if (added.Count == 0)
        {
            return Task.CompletedTask;
        }

        // Several files can be added at once; the same path twice in one call counts once.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        added = [.. added.Where(file => seen.Add(file.Path))];
        _latestRebuild = RebuildAsync([.. _session.Files, .. added]);
        return _latestRebuild;
    }

    private async Task RemoveWhenLoadedAsync(Task start, string path)
    {
        await start;
        await RemoveAfterLoadAsync(path);
    }

    private Task RemoveAfterLoadAsync(string path)
    {
        if (!_reviewedPaths.Contains(path))
        {
            return Task.CompletedTask;
        }

        _latestRebuild = RebuildAsync([.. _session.Files.Where(file => !string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase))]);
        return _latestRebuild;
    }

    // Groups the files off the UI thread, then swaps the table in. Everything the user decided is taken along.
    private async Task RebuildAsync(IReadOnlyList<FileScanResult> files)
    {
        try
        {
            await _rebuildGate.WaitAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            IsLoading = true;
            CancellationToken ct = _lifetime.Token;
            Dictionary<ValueGroupKey, GroupDecision> decisions = SnapshotDecisions();
            HashSet<ValueGroupKey> allowlisted = [.. _allowlistedKeys];
            Profile profile = _profile;
            bool hidden = AreValuesHidden;
            Action<ValueGroupViewModel> changed = OnGroupChanged;
            string? previousFile = SelectedFile.IsAll ? null : SelectedFile.Path;
            string? previousSheet = SelectedSheetChoice?.Name;

            BuiltReview built = await Task.Run(() => Build(profile, files, decisions, allowlisted, hidden, changed, ct), ct);
            ct.ThrowIfCancellationRequested();
            Apply(built, previousFile, previousSheet);
            LogLoaded(files.Count, built.Session.FindingCount, built.Groups.Length);
        }
        catch (OperationCanceledException)
        {
            // The review was disposed.
        }
        catch (Exception exception)
        {
            LogLoadFailed(exception);
        }
        finally
        {
            IsLoading = false;
            _rebuildGate.Release();
        }
    }

    private Dictionary<ValueGroupKey, GroupDecision> SnapshotDecisions()
    {
        var decisions = new Dictionary<ValueGroupKey, GroupDecision>();
        foreach (ValueGroupViewModel group in _allGroups)
        {
            if (group.SnapshotDecision() is { } decision)
            {
                decisions[group.Key] = decision;
            }
        }

        return decisions;
    }

    // Runs on a worker thread: no member of this view model that the UI changes is touched.
    private static BuiltReview Build(
        Profile profile,
        IReadOnlyList<FileScanResult> files,
        Dictionary<ValueGroupKey, GroupDecision> decisions,
        HashSet<ValueGroupKey> allowlisted,
        bool hidden,
        Action<ValueGroupViewModel> changed,
        CancellationToken cancellationToken)
    {
        ReviewSession session = ReviewSession.Build(files, cancellationToken);
        string[] fileNames = [.. files.Select(file => Path.GetFileName(file.Path))];

        var ruleNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var ruleMethods = new Dictionary<string, RedactionMethod>(StringComparer.Ordinal);
        foreach (Rule rule in profile.Rules)
        {
            ruleNames.TryAdd(rule.Id, rule is BuiltInRule builtIn ? KindText(builtIn.Kind) : rule.Name);
            ruleMethods.TryAdd(rule.Id, rule.Redaction.Method);
        }

        // One chip per kind and rule, shared by all rows of it.
        var chips = new Dictionary<(FindingKind Kind, string? RuleId), KindChip>();
        var groups = new ValueGroupViewModel[session.Groups.Count];
        for (int i = 0; i < groups.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValueGroup data = session.Groups[i];
            string ruleName = data.RuleId is not null && ruleNames.TryGetValue(data.RuleId, out string? name) ? name : KindText(data.Kind);
            if (!chips.TryGetValue((data.Kind, data.RuleId), out KindChip? chip))
            {
                chip = new KindChip(data.Kind, ruleName);
                chips[(data.Kind, data.RuleId)] = chip;
            }

            RedactionMethod? method = data.RuleId is not null && ruleMethods.TryGetValue(data.RuleId, out RedactionMethod found) ? found : null;
            var group = new ValueGroupViewModel(data, chip, ruleName, method, fileNames, hidden);
            if (decisions.TryGetValue(data.Key, out GroupDecision? decision))
            {
                group.Restore(decision);
            }

            if (allowlisted.Contains(data.Key))
            {
                group.SetAllowlisted(true);
            }

            group.Changed = changed;
            groups[i] = group;
        }

        return new BuiltReview(session, groups);
    }

    // The name of a kind as the chip and the reasons show it: "SĐT", "Email", "CCCD", "CMND", or the generic custom name.
    private static string KindText(FindingKind kind)
    {
        string name = ProfileSummaryFormatter.KindName(kind);
        return name.Length == 0 ? name : string.Concat(char.ToUpper(name[0], CultureInfo.CurrentCulture).ToString(), name.AsSpan(1));
    }

    private void Apply(BuiltReview built, string? previousFile, string? previousSheet)
    {
        _session = built.Session;
        _allGroups = built.Groups;
        _reviewedPaths = new HashSet<string>(_session.Files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);

        _allFilesItem = new ReviewFileItemViewModel();
        var items = new List<ReviewFileItemViewModel>(_session.Files.Count + 1) { _allFilesItem };
        for (int i = 0; i < _session.Files.Count; i++)
        {
            items.Add(new ReviewFileItemViewModel(i, _session.Files[i]));
        }

        _suspendFiltering++;
        try
        {
            Files = items;
            SelectedFile = previousFile is null
                ? _allFilesItem
                : items.FirstOrDefault(item => !item.IsAll && string.Equals(item.Path, previousFile, StringComparison.OrdinalIgnoreCase)) ?? _allFilesItem;
            if (previousSheet is not null && SheetChoices.FirstOrDefault(choice => choice.Name == previousSheet) is { } sheet)
            {
                SelectedSheetChoice = sheet;
            }

            SelectedGroups.Clear();
            SelectedGroup = null;
            Tiles = BuildTiles();
        }
        finally
        {
            _suspendFiltering--;
        }

        HasGroups = _allGroups.Length > 0;
        IsExportAvailable = _session.Files.Count > 0;
        SubtitleText = string.Format(
            CultureInfo.CurrentCulture,
            _subtitleFormat,
            _session.Files.Count,
            FileSizeFormatter.FormatCount(_session.FindingCount),
            FileSizeFormatter.FormatCount(_allGroups.Length));
        int allowed = _session.Files.Sum(file => file.AllowedCount);
        AllowedLineText = allowed > 0 ? string.Format(CultureInfo.CurrentCulture, _allowedLineFormat, FileSizeFormatter.FormatCount(allowed)) : null;

        ApplyFilters();
        RefreshStats();
        UpdateScannedFiles([.. _pendingFiles.Where(file => !_reviewedPaths.Contains(file.Path))]);
        SchedulePreview(immediate: true);
    }

    private sealed record BuiltReview(ReviewSession Session, ValueGroupViewModel[] Groups);

    // Log messages carry counts only, never file content or values.
    [LoggerMessage(Level = LogLevel.Information, Message = "Review built: {Files} files, {Findings} findings, {Groups} values")]
    private partial void LogLoaded(int files, int findings, int groups);

    [LoggerMessage(Level = LogLevel.Error, Message = "Building the review failed")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Always skip: {Values} values added to the allowlist, {Groups} values marked")]
    private partial void LogAllowlistSaved(int values, int groups);

    [LoggerMessage(Level = LogLevel.Information, Message = "Always skip undone: {Values} values removed from the allowlist")]
    private partial void LogAllowlistUndone(int values);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the allowlist failed ({Error})")]
    private partial void LogAllowlistSaveFailed(ProfileErrorCode? error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the allowlist failed")]
    private partial void LogAllowlistSaveCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Computing the preview failed")]
    private partial void LogPreviewFailed(Exception exception);
}

