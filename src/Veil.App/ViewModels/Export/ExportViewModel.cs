using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Export;

/// <summary>Writes the new files of a request; the real one is <see cref="ApplyService.ExportAsync"/>, tests pass a script.</summary>
/// <param name="request">The request with the options as they are when the export starts.</param>
/// <param name="progress">Receives the steps of the files.</param>
/// <param name="ct">Cancels the export.</param>
/// <returns>The result of the export.</returns>
internal delegate Task<ExportResult> ExportRunner(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct);

/// <summary>
/// The export screen (F06, F10, F20): the user chooses where the new files go, what hidden information is removed and
/// whether the new files are checked; the export writes the files with a progress per file and can be cancelled; the result
/// shows what the check of every new file found, offers the report and opens the new files. Every option is saved as the
/// default for the next time as soon as it is changed. Neither file content nor any value is logged; the log has counts and
/// codes only. The values of the check that were not replaced are shown only in the list of the overlay.
/// </summary>
/// <remarks>
/// <para>
/// The screen moves forward only: <see cref="ExportStage.Options"/>, then <see cref="ExportStage.Running"/>, then
/// <see cref="ExportStage.Done"/>. Back to the review is possible in the first step only (<see cref="BackRequested"/>); the
/// last step ends with <see cref="Finished"/>, which clears the page.
/// </para>
/// <para>
/// Threading: the view model belongs to the UI thread. The reports of the export come from worker threads and are posted to the
/// <see cref="SynchronizationContext"/> that was current when the view model was created. Without a context (unit tests) they
/// are applied at once, one at a time.
/// </para>
/// </remarks>
public sealed partial class ExportViewModel : ViewModelBase, IDisposable
{
    private const int MaxRemainingShown = 1000;
    private static readonly TimeSpan _defaultSaveDelay = TimeSpan.FromMilliseconds(400);

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _filesTitleFormat = CompositeFormat.Parse(Strings.Export_Files_Title_Format);
    private static readonly CompositeFormat _startFormat = CompositeFormat.Parse(Strings.Export_Start_Button_Format);
    private static readonly CompositeFormat _excludedFormat = CompositeFormat.Parse(Strings.Export_Excluded_Notice_Format);
    private static readonly CompositeFormat _progressFormat = CompositeFormat.Parse(Strings.Export_Progress_Files_Format);
    private static readonly CompositeFormat _exampleFormat = CompositeFormat.Parse(Strings.Export_Example_Format);

    private readonly ExportRequest _request;
    private readonly ExportRunner _runner;
    private readonly ISettingsService _settingsService;
    private readonly IFilePickerService _filePicker;
    private readonly IShellService _shell;
    private readonly ReportWriter _reportWriter;
    private readonly ISecretStore _secrets;
    private readonly RecoveryKeyStore _keyStore;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IReportText _reportText;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExportViewModel> _logger;
    private readonly SynchronizationContext? _uiContext;
    private readonly TimeSpan _saveDelay;
    private readonly int _parallelFiles;
    private readonly Dictionary<string, string> _customRuleNames;

    // Ends everything when the screen is disposed. Not disposed itself: a late Cancel() must not throw.
    private readonly CancellationTokenSource _lifetime = new();

    // Without a UI context, progress reports of different worker threads are applied one at a time.
    private readonly Lock _progressLock = new();

    private bool _initializing = true;
    private bool _suppressFolderChange;
    private string? _customFolder;
    private Task _folderChange = Task.CompletedTask;
    private Task _latestPrediction = Task.CompletedTask;
    private int _predictionVersion;
    private Task _saves = Task.CompletedTask;
    private Task _suffixSave = Task.CompletedTask;
    private CancellationTokenSource? _suffixSaveCancellation;
    private string? _pendingSuffix;
    private CancellationTokenSource? _runCancellation;
    private Task _runTask = Task.CompletedTask;

    /// <summary>Initializes the screen with an explicit runner, delay and UI context (the factory and the tests use this).</summary>
    /// <param name="request">The request of the review; its options are replaced by the ones chosen here when the export starts.</param>
    /// <param name="excludedFileCount">The number of files of the page that are not in the request (still scanning or not added to the review).</param>
    /// <param name="runner">Writes the files.</param>
    /// <param name="settingsService">Gives the options the screen starts with (the settings in use now), and saves every option as soon as it changes, and the recent files.</param>
    /// <param name="filePicker">Lets the user pick a folder and the place of the report.</param>
    /// <param name="shell">Opens the new files and their folders.</param>
    /// <param name="reportWriter">Writes the report.</param>
    /// <param name="reportText">Gives the texts of the report and of the error codes.</param>
    /// <param name="secrets">Keeps the password of the recovery keys on this machine.</param>
    /// <param name="keyStore">Saves the recovery key of an export that allows restore.</param>
    /// <param name="dialogs">Shows the dialog that sets the recovery password.</param>
    /// <param name="clipboard">Copies the instruction for the AI.</param>
    /// <param name="timeProvider">The clock of the delay of saving, of the time of the report and of the recent files.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    /// <param name="saveDelay">How long the file name suffix must stay unchanged before it is saved; zero saves at once.</param>
    /// <param name="uiContext">Where reports of the export are posted; null applies them on the reporting thread.</param>
    internal ExportViewModel(
        ExportRequest request,
        int excludedFileCount,
        ExportRunner runner,
        ISettingsService settingsService,
        IFilePickerService filePicker,
        IShellService shell,
        ReportWriter reportWriter,
        IReportText reportText,
        ISecretStore secrets,
        RecoveryKeyStore keyStore,
        IDialogService dialogs,
        IClipboardService clipboard,
        TimeProvider timeProvider,
        ILogger<ExportViewModel> logger,
        TimeSpan saveDelay,
        SynchronizationContext? uiContext)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(reportWriter);
        ArgumentNullException.ThrowIfNull(reportText);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _request = request;
        _runner = runner;
        _settingsService = settingsService;
        AppSettings settings = settingsService.Current;
        _filePicker = filePicker;
        _shell = shell;
        _reportWriter = reportWriter;
        _reportText = reportText;
        _secrets = secrets;
        _keyStore = keyStore;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _timeProvider = timeProvider;
        _logger = logger;
        _saveDelay = saveDelay;
        _uiContext = uiContext;
        _parallelFiles = settings.EffectiveParallelFiles(Environment.ProcessorCount);
        _customRuleNames = request.Job.Profile.Rules
            .Where(rule => rule is not BuiltInRule)
            .GroupBy(rule => rule.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.Ordinal);

        Rows = [.. request.Items.Select((item, index) => new ExportFileRowViewModel(index, item, reportText))];
        ExcludedFileCount = Math.Max(0, excludedFileCount);
        AreRemainingValuesHidden = settings.HideValuesInReview;

        _customFolder = settings.CustomOutputFolder;
        SelectedFolderChoice = OutputFolderChoice.For(settings.OutputFolder);
        FileNameSuffix = settings.FileNameSuffix;
        MetadataEnabled = settings.Metadata.Enabled;
        RemoveAuthors = settings.Metadata.Authors;
        RemoveCompanyManager = settings.Metadata.CompanyManager;
        RemoveComments = settings.Metadata.Comments;
        RemoveCustomProperties = settings.Metadata.CustomProperties;
        UnhideSheets = settings.Metadata.UnhideSheets;
        VerifyAfterExport = settings.VerifyAfterExport;
        RecoveryEnabled = settings.ExportRecoveryEnabled;
        IsRecoveryPasswordSaved = secrets.HasPassword;
        _initializing = false;
        secrets.Changed += OnSecretsChanged;

        BuildSummary();
        RefreshExample();
        RefreshPredictions();
    }

    /// <summary>Occurs when the user goes back to the review (only before the export starts).</summary>
    public event EventHandler? BackRequested;

    /// <summary>Occurs when the user is done with the result and wants to clean other files; the page clears its list.</summary>
    public event EventHandler? Finished;

    /// <summary>Occurs when the user asks to open the Restore page from the result (the card of the saved key); the export stays as it is.</summary>
    public event EventHandler? RestoreRequested;

    /// <summary>Gets the step the screen is in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOptions), nameof(IsRunning), nameof(IsDone), nameof(PageTitle))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(StartCommand), nameof(CancelCommand), nameof(SaveReportCommand), nameof(FinishCommand), nameof(PickCustomFolderCommand), nameof(SetRecoveryPasswordCommand))]
    public partial ExportStage Stage { get; private set; }

    /// <summary>Gets a value indicating whether the user is choosing the options.</summary>
    public bool IsOptions => Stage == ExportStage.Options;

    /// <summary>Gets a value indicating whether the files are being written.</summary>
    public bool IsRunning => Stage == ExportStage.Running;

    /// <summary>Gets a value indicating whether the export has ended and the results are shown.</summary>
    public bool IsDone => Stage == ExportStage.Done;

    /// <summary>Gets the title of the page: "Xuất file đã làm sạch", "Đang xuất file" or "Đã xuất xong".</summary>
    public string PageTitle => Stage switch
    {
        ExportStage.Running => Strings.Export_Title_Running_Text,
        ExportStage.Done => Strings.Export_Title_Done_Text,
        _ => Strings.Export_Title_Options_Text,
    };

    /// <summary>Gets the line under the title.</summary>
    public string PageSubtitle { get; } = Strings.Export_Subtitle_Text;

    /// <summary>Gets the request of the review that the export is made from (the options in it are the ones of the start).</summary>
    internal ExportRequest Request => _request;

    /// <summary>Gets the files of the export, in export order.</summary>
    public IReadOnlyList<ExportFileRowViewModel> Rows { get; }

    /// <summary>Gets the title above the table: <c>5 file sẽ được xuất</c>.</summary>
    public string FilesTitleText => string.Format(CultureInfo.CurrentCulture, _filesTitleFormat, Rows.Count);

    /// <summary>Gets the text of the start button: <c>Xuất 5 file</c>.</summary>
    public string StartText => string.Format(CultureInfo.CurrentCulture, _startFormat, Rows.Count);

    /// <summary>Gets the number of files of the page that are not exported because they are still scanning or are not in the review.</summary>
    public int ExcludedFileCount { get; }

    /// <summary>Gets a value indicating whether some files are left out.</summary>
    public bool HasExcludedFiles => ExcludedFileCount > 0;

    /// <summary>Gets the notice about the files that are left out: <c>3 file chưa được xuất vì còn đang quét hoặc chưa thêm vào màn Duyệt.</c></summary>
    public string ExcludedNoticeText => string.Format(CultureInfo.CurrentCulture, _excludedFormat, ExcludedFileCount);

    /// <summary>Gets the entries of the "save to" drop-down.</summary>
    public IReadOnlyList<OutputFolderChoice> OutputFolderChoices { get; } = OutputFolderChoice.All;

    /// <summary>
    /// Gets or sets the chosen "save to" entry. Choosing "another folder" opens the folder picker; when the user cancels the
    /// choice goes back to what it was.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomFolder))]
    public partial OutputFolderChoice SelectedFolderChoice { get; set; }

    /// <summary>Gets a value indicating whether the new files go to a folder the user picked (then "change folder" is offered).</summary>
    public bool IsCustomFolder => SelectedFolderChoice.IsCustom;

    /// <summary>Gets the caption under "save to": the folder when all new files go to one folder, otherwise where each goes.</summary>
    [ObservableProperty]
    public partial string OutputFolderCaption { get; private set; } = string.Empty;

    /// <summary>Gets or sets the text added to the name of the original file; blank or unusable text means the default one when the files are written.</summary>
    [ObservableProperty]
    public partial string FileNameSuffix { get; set; }

    /// <summary>Gets the start of the example: <c>Ví dụ: DS_KhachHang</c>.</summary>
    [ObservableProperty]
    public partial string ExampleBeforeText { get; private set; } = string.Empty;

    /// <summary>Gets the suffix of the example (highlighted): the text that is used for the name, the default one when the box is blank.</summary>
    [ObservableProperty]
    public partial string ExampleSuffixText { get; private set; } = string.Empty;

    /// <summary>Gets the end of the example: <c>.xlsx</c>.</summary>
    [ObservableProperty]
    public partial string ExampleAfterText { get; private set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether hidden information is removed (the master switch).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCommentNote), nameof(AlwaysRemovedNoteText))]
    public partial bool MetadataEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether the author and the last editor are removed.</summary>
    [ObservableProperty]
    public partial bool RemoveAuthors { get; set; }

    /// <summary>Gets or sets a value indicating whether the company and the manager are removed.</summary>
    [ObservableProperty]
    public partial bool RemoveCompanyManager { get; set; }

    /// <summary>Gets or sets a value indicating whether comments and cell notes are removed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCommentNote))]
    public partial bool RemoveComments { get; set; }

    /// <summary>Gets or sets a value indicating whether custom properties and document variables are removed.</summary>
    [ObservableProperty]
    public partial bool RemoveCustomProperties { get; set; }

    /// <summary>Gets or sets a value indicating whether hidden sheets, rows and columns are shown (nothing is removed).</summary>
    [ObservableProperty]
    public partial bool UnhideSheets { get; set; }

    /// <summary>Gets a value indicating whether the five checkboxes can be used (the master switch is on).</summary>
    public bool AreMetadataItemsEnabled => MetadataEnabled;

    /// <summary>Gets a value indicating whether the note "comments will be removed" is shown.</summary>
    public bool ShowCommentNote => MetadataEnabled && RemoveComments;

    /// <summary>Gets the note under the comment checkbox.</summary>
    public string CommentNoteText { get; } = Strings.Export_Metadata_CommentNote_Text;

    /// <summary>Gets the note of what is removed whatever the user chooses (less when the master switch is off).</summary>
    public string AlwaysRemovedNoteText => MetadataEnabled ? Strings.Export_Metadata_AlwaysOn_Text : Strings.Export_Metadata_AlwaysOff_Text;

    /// <summary>Gets or sets a value indicating whether every new file is scanned again to check that nothing is left.</summary>
    [ObservableProperty]
    public partial bool VerifyAfterExport { get; set; }

    /// <summary>Gets the kinds of the summary beside the options (only kinds with something to replace).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ExportKindSummary> SummaryLines { get; private set; } = [];

    /// <summary>Gets a value indicating whether the summary has lines.</summary>
    public bool HasSummaryLines => SummaryLines.Count > 0;

    /// <summary>Gets the number of different values that will be replaced, with the thousands separator.</summary>
    [ObservableProperty]
    public partial string TotalValueCountText { get; private set; } = "0";

    /// <summary>Gets the number of places that will be replaced, with the thousands separator.</summary>
    [ObservableProperty]
    public partial string TotalOccurrenceCountText { get; private set; } = "0";

    /// <summary>Gets the message when the export could not start; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has text.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Gets a task that completes when everything scheduled (the names of the new files, the saves of the options) is done.</summary>
    internal Task WhenIdleAsync() => Task.WhenAll(_folderChange, _latestPrediction, _suffixSave, _saves);

    /// <summary>Gets a task that completes when the export has ended (and its result is shown).</summary>
    internal Task WhenFinishedAsync() => Task.WhenAll(_runTask, _saves);

    /// <inheritdoc />
    public void Dispose()
    {
        _secrets.Changed -= OnSecretsChanged;
        FlushSuffixSave();
        _lifetime.Cancel();
        CancelRun();
    }

    partial void OnSelectedFolderChoiceChanged(OutputFolderChoice oldValue, OutputFolderChoice newValue)
    {
        if (_initializing || _suppressFolderChange)
        {
            return;
        }

        if (newValue.IsCustom)
        {
            _folderChange = ChooseCustomFolderAsync(oldValue);
            return;
        }

        EnqueueSave(settings => settings with { OutputFolder = newValue.Mode });
        RefreshPredictions();
    }

    partial void OnFileNameSuffixChanged(string value)
    {
        if (_initializing)
        {
            return;
        }

        RefreshExample();
        RefreshPredictions();
        ScheduleSuffixSave();
    }

    partial void OnMetadataEnabledChanged(bool value) => OnMetadataChanged(nameof(AreMetadataItemsEnabled));

    partial void OnRemoveAuthorsChanged(bool value) => OnMetadataChanged();

    partial void OnRemoveCompanyManagerChanged(bool value) => OnMetadataChanged();

    partial void OnRemoveCommentsChanged(bool value) => OnMetadataChanged();

    partial void OnRemoveCustomPropertiesChanged(bool value) => OnMetadataChanged();

    partial void OnUnhideSheetsChanged(bool value) => OnMetadataChanged();

    partial void OnVerifyAfterExportChanged(bool value)
    {
        if (!_initializing)
        {
            EnqueueSave(settings => settings with { VerifyAfterExport = value });
        }
    }

    [RelayCommand(CanExecute = nameof(IsOptions))]
    private void Back()
    {
        FlushSuffixSave();
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    // The "change folder" button next to the path of the custom folder; the drop-down uses the same picker.
    [RelayCommand(CanExecute = nameof(IsOptions))]
    private Task PickCustomFolderAsync()
    {
        _folderChange = ChooseCustomFolderAsync(SelectedFolderChoice);
        return _folderChange;
    }

    private async Task ChooseCustomFolderAsync(OutputFolderChoice previous)
    {
        string? folder = null;
        try
        {
            folder = await _filePicker.PickFolderAsync(Strings.FilePicker_OutputFolder_Title, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // The screen was disposed while the picker was open.
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            // Cancelling keeps what the user had.
            SelectWithoutChange(previous);
            return;
        }

        _customFolder = folder;
        SelectWithoutChange(OutputFolderChoice.For(OutputFolderMode.Custom));
        EnqueueSave(settings => settings with { OutputFolder = OutputFolderMode.Custom, CustomOutputFolder = folder });
        RefreshPredictions();
    }

    // Puts a choice back (or sets it) without asking for a folder or saving.
    private void SelectWithoutChange(OutputFolderChoice choice)
    {
        _suppressFolderChange = true;
        try
        {
            SelectedFolderChoice = choice;
        }
        finally
        {
            _suppressFolderChange = false;
        }
    }

    private void OnMetadataChanged(string? alsoChanged = null)
    {
        if (alsoChanged is not null)
        {
            OnPropertyChanged(alsoChanged);
        }

        if (_initializing)
        {
            return;
        }

        MetadataOptions metadata = CurrentMetadata;
        EnqueueSave(settings => settings with { Metadata = metadata });
    }

    private MetadataOptions CurrentMetadata => new(MetadataEnabled, RemoveAuthors, RemoveCompanyManager, RemoveComments, RemoveCustomProperties, UnhideSheets);

    // The suffix as it is used for names: blank or unusable text means the default one (as everywhere else).
    private string EffectiveSuffix => (AppSettings.Default with { FileNameSuffix = FileNameSuffix ?? string.Empty }).GetNormalizedFileNameSuffix();

    private ExportOptions BuildOptions() =>
        new(SelectedFolderChoice.Mode, _customFolder, EffectiveSuffix, CurrentMetadata, VerifyAfterExport, _parallelFiles) { EnableRecovery = RecoveryEnabled };

    private void RefreshExample()
    {
        ExportFileRowViewModel? first = Rows.Count > 0 ? Rows[0] : null;
        string name = first is null ? string.Empty : Path.GetFileNameWithoutExtension(first.SourceFileName);
        string extension = first is null ? string.Empty : first.IsXls ? ".xlsx" : Path.GetExtension(first.SourceFileName);
        ExampleBeforeText = string.Format(CultureInfo.CurrentCulture, _exampleFormat, name);
        ExampleSuffixText = EffectiveSuffix;
        ExampleAfterText = extension;
    }

    // Works out the names of the new files again, off the UI thread (it looks at the disk), and drops stale results.
    private void RefreshPredictions()
    {
        if (!IsOptions)
        {
            return;
        }

        int version = ++_predictionVersion;
        OutputFolderMode mode = SelectedFolderChoice.Mode;
        string? customFolder = _customFolder;
        string suffix = EffectiveSuffix;
        string[] sources = [.. Rows.Select(row => row.SourcePath)];
        _latestPrediction = PredictAsync(version, mode, customFolder, suffix, sources);
    }

    private async Task PredictAsync(int version, OutputFolderMode mode, string? customFolder, string suffix, string[] sources)
    {
        try
        {
            (string? Path, FileErrorCode? Error)[] predicted = await Task.Run(() => Predict(mode, customFolder, suffix, sources), _lifetime.Token);
            if (version != _predictionVersion || !IsOptions)
            {
                return;
            }

            for (int i = 0; i < predicted.Length; i++)
            {
                Rows[i].SetPrediction(predicted[i].Path, predicted[i].Error);
            }

            OutputFolderCaption = BuildFolderCaption(mode, predicted);
        }
        catch (OperationCanceledException)
        {
            // The screen was disposed.
        }
        catch (Exception exception)
        {
            LogPredictionFailed(exception);
        }
    }

    // A fresh resolver reserves names only in itself, so nothing is held back for the real export.
    private static (string? Path, FileErrorCode? Error)[] Predict(OutputFolderMode mode, string? customFolder, string suffix, string[] sources)
    {
        var resolver = new OutputPathResolver(mode, customFolder, suffix);
        var predicted = new (string? Path, FileErrorCode? Error)[sources.Length];
        for (int i = 0; i < sources.Length; i++)
        {
            predicted[i] = resolver.TryReserve(sources[i], out string? outputPath, out FileErrorCode? error) ? (outputPath, null) : (null, error);
        }

        return predicted;
    }

    private static string BuildFolderCaption(OutputFolderMode mode, (string? Path, FileErrorCode? Error)[] predicted)
    {
        string[] folders =
        [
            .. predicted
                .Select(item => item.Path is null ? null : Path.GetDirectoryName(item.Path))
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        if (folders.Length == 1)
        {
            return folders[0];
        }

        return mode == OutputFolderMode.SubfolderBesideSource ? Strings.Export_Folder_SubfolderEach_Text : Strings.Export_Folder_BesideEach_Text;
    }

    // Counts what the summary beside the options shows, from the findings that will be replaced.
    private void BuildSummary()
    {
        var valuesByKind = new Dictionary<FindingKind, HashSet<ValueGroupKey>>();
        var occurrencesByKind = new Dictionary<FindingKind, int>();
        var allValues = new HashSet<ValueGroupKey>();
        int occurrences = 0;
        foreach (FileExportItem item in _request.Items)
        {
            foreach (Finding finding in item.Approved)
            {
                // Kinds of one category are one line (identity documents, finance, other), as everywhere else.
                FindingKind kind = KindChip.BucketOf(finding.Kind);
                ValueGroupKey key = ValueGroupKey.For(finding);
                if (!valuesByKind.TryGetValue(kind, out HashSet<ValueGroupKey>? values))
                {
                    values = [];
                    valuesByKind[kind] = values;
                }

                values.Add(key);
                allValues.Add(key);
                occurrencesByKind[kind] = occurrencesByKind.GetValueOrDefault(kind) + 1;
                occurrences++;
            }
        }

        FindingKind[] order =
        [
            FindingKind.Phone,
            FindingKind.Email,
            KindChip.RepresentativeOf(FindingCategory.Identity),
            KindChip.RepresentativeOf(FindingCategory.Finance),
            KindChip.RepresentativeOf(FindingCategory.Other),
            FindingKind.Custom,
        ];
        SummaryLines =
        [
            .. order
                .Where(valuesByKind.ContainsKey)
                .Select(kind => new ExportKindSummary(KindChip.ForBucket(kind, SummaryKindName(kind)), valuesByKind[kind].Count, occurrencesByKind[kind])),
        ];
        TotalValueCountText = FileSizeFormatter.FormatCount(allValues.Count);
        TotalOccurrenceCountText = FileSizeFormatter.FormatCount(occurrences);
        OnPropertyChanged(nameof(HasSummaryLines));
    }

    private static string SummaryKindName(FindingKind bucket) => bucket switch
    {
        FindingKind.Phone or FindingKind.Email or FindingKind.Custom => Capitalize(ProfileSummaryFormatter.KindName(bucket)),
        _ => ProfileSummaryFormatter.CategoryName(FindingKinds.CategoryOf(bucket)),
    };

    private string RemainingKindName(Finding finding)
    {
        if (finding.Kind == FindingKind.Custom && finding.RuleId is { } ruleId && _customRuleNames.TryGetValue(ruleId, out string? name))
        {
            return name;
        }

        return Capitalize(ProfileSummaryFormatter.KindName(finding.Kind));
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : string.Concat(char.ToUpper(text[0], CultureInfo.CurrentCulture).ToString(), text.AsSpan(1));

    // The suffix is saved when the user stops typing; the other options are saved at once.
    private void ScheduleSuffixSave()
    {
        _suffixSaveCancellation?.Cancel();
        _pendingSuffix = FileNameSuffix ?? string.Empty;
        if (_saveDelay <= TimeSpan.Zero)
        {
            FlushSuffixSave();
            return;
        }

        var cancellation = new CancellationTokenSource();
        _suffixSaveCancellation = cancellation;
        _suffixSave = SaveSuffixAfterDelayAsync(cancellation.Token);
    }

    private async Task SaveSuffixAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_saveDelay, _timeProvider, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Typed again: the newer text starts its own wait.
            return;
        }

        FlushSuffixSave();
    }

    // Saves the suffix that waits for the end of the typing, now.
    private void FlushSuffixSave()
    {
        if (_pendingSuffix is not { } suffix)
        {
            return;
        }

        _pendingSuffix = null;
        _suffixSaveCancellation?.Cancel();
        EnqueueSave(settings => settings with { FileNameSuffix = suffix });
    }

    // Saves take turns in the order they were asked for; a failed save is logged and never stops the screen.
    private void EnqueueSave(Func<AppSettings, AppSettings> update)
    {
        Task previous = _saves;
        _saves = SaveAfterAsync(previous, update);
    }

    private async Task SaveAfterAsync(Task previous, Func<AppSettings, AppSettings> update)
    {
        await previous;
        try
        {
            // Not cancelled by the screen: an option changed just before leaving is still saved. The service logs a failed save.
            await _settingsService.UpdateAsync(update, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSettingsSaveFailed(exception);
        }
    }

    // Log messages carry counts and codes only, never file content or values.
    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder picker failed")]
    private partial void LogPickerFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Working out the names of the new files failed")]
    private partial void LogPredictionFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the export options failed")]
    private partial void LogSettingsSaveFailed(Exception exception);
}
