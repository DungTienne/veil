using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Services;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// The restore page (F16, F19; plan 24, ADR-019): puts the original values back into the files or the text an AI returned, using a
/// recovery key made when the files were exported. The page has a panel of keys (open, import, export, delete), two modes (files
/// and pasted text), and for files four steps: choose the files and the key, read the files, review the codes the AI bent, and the
/// result. The files of the AI are never changed; the restored copies are written next to them as <c>_restored</c> files.
/// </summary>
/// <remarks>
/// <para>
/// The page holds original values in memory while a key is open (the keys, the proposed replacements, the restored text). They are
/// shown on the screen only; nothing here logs a value, a file name of a key, a password or the text. The log has counts and codes.
/// </para>
/// <para>
/// Threading: the view model belongs to the UI thread. Progress reports come from worker threads and are posted to the
/// <see cref="SynchronizationContext"/> that was current when the view model was created (the UI thread in the app). Without a
/// context (unit tests) they are applied at once, one at a time, so tests need no sleeps.
/// </para>
/// </remarks>
public sealed partial class RestoreViewModel : ViewModelBase, IFuzzyReviewHost, IDisposable
{
    private readonly RestoreService _restore;
    private readonly RecoveryKeyStore _keyStore;
    private readonly ISecretStore _secrets;
    private readonly ISettingsService _settings;
    private readonly IFilePickerService _filePicker;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IShellService _shell;
    private readonly INavigationService _navigation;
    private readonly IReportText _reportText;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RestoreViewModel> _logger;
    private readonly SynchronizationContext? _uiContext;

    // Ends everything when the page is disposed. Not disposed itself: a late Cancel() must not throw.
    private readonly CancellationTokenSource _lifetime = new();

    // Without a UI context, progress reports of different worker threads are applied one at a time.
    private readonly Lock _progressLock = new();

    private Task? _initialization;
    private bool _shownBefore;

    /// <summary>Initializes the page; call <see cref="InitializeAsync"/> when the page is shown.</summary>
    /// <param name="restore">Finds the codes in the files and writes the restored copies.</param>
    /// <param name="keyStore">Lists, opens, imports, exports and deletes the recovery keys.</param>
    /// <param name="secrets">Keeps the password of the keys on this machine.</param>
    /// <param name="settings">Gives the number of parallel files and whether values are hidden.</param>
    /// <param name="filePicker">Lets the user pick the files and the key files.</param>
    /// <param name="dialogs">Asks the user to confirm the deletion of a key.</param>
    /// <param name="clipboard">Reads the pasted text and copies the restored text.</param>
    /// <param name="shell">Opens the restored files and their folders.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="reportText">Gives the message of a file error.</param>
    /// <param name="timeProvider">The clock and the time zone of the titles of the keys.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    public RestoreViewModel(
        RestoreService restore,
        RecoveryKeyStore keyStore,
        ISecretStore secrets,
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        IClipboardService clipboard,
        IShellService shell,
        INavigationService navigation,
        IReportText reportText,
        TimeProvider timeProvider,
        ILogger<RestoreViewModel> logger)
        : this(restore, keyStore, secrets, settings, filePicker, dialogs, clipboard, shell, navigation, reportText, timeProvider, logger, SynchronizationContext.Current)
    {
    }

    /// <summary>Initializes the page with an explicit UI context (tests pass null to apply progress at once).</summary>
    /// <param name="restore">Finds the codes in the files and writes the restored copies.</param>
    /// <param name="keyStore">Lists, opens, imports, exports and deletes the recovery keys.</param>
    /// <param name="secrets">Keeps the password of the keys on this machine.</param>
    /// <param name="settings">Gives the number of parallel files and whether values are hidden.</param>
    /// <param name="filePicker">Lets the user pick the files and the key files.</param>
    /// <param name="dialogs">Asks the user to confirm the deletion of a key.</param>
    /// <param name="clipboard">Reads the pasted text and copies the restored text.</param>
    /// <param name="shell">Opens the restored files and their folders.</param>
    /// <param name="navigation">Opens other pages.</param>
    /// <param name="reportText">Gives the message of a file error.</param>
    /// <param name="timeProvider">The clock and the time zone of the titles of the keys.</param>
    /// <param name="logger">Receives counts and codes only.</param>
    /// <param name="uiContext">Where progress reports are posted; null applies them on the reporting thread.</param>
    internal RestoreViewModel(
        RestoreService restore,
        RecoveryKeyStore keyStore,
        ISecretStore secrets,
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        IClipboardService clipboard,
        IShellService shell,
        INavigationService navigation,
        IReportText reportText,
        TimeProvider timeProvider,
        ILogger<RestoreViewModel> logger,
        SynchronizationContext? uiContext)
    {
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(reportText);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _restore = restore;
        _keyStore = keyStore;
        _secrets = secrets;
        _settings = settings;
        _filePicker = filePicker;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _shell = shell;
        _navigation = navigation;
        _reportText = reportText;
        _timeProvider = timeProvider;
        _logger = logger;
        _uiContext = uiContext;

        HasSavedPassword = secrets.HasPassword;
        secrets.Changed += OnSecretsChanged;
        Files.CollectionChanged += (_, _) => RaiseLayoutChanged();
        Keys.CollectionChanged += (_, _) => RaiseLayoutChanged();
    }

    /// <summary>Gets what the page restores: files or a pasted text.</summary>
    [ObservableProperty]
    public partial RestoreMode Mode { get; private set; }

    /// <summary>Gets the step the file restore is in.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(SwitchToFilesCommand), nameof(SwitchToTextCommand), nameof(SelectKeyCommand), nameof(ImportKeyCommand), nameof(DeleteKeyCommand))]
    public partial RestoreStage Stage { get; private set; }

    /// <summary>Gets or sets a value indicating whether restored values are hidden behind bullets (the eye of the review).</summary>
    [ObservableProperty]
    public partial bool HideValues { get; set; }

    /// <summary>Gets the message of the last action (an error or a note) for the main column; null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Notice"/> is an error.</summary>
    [ObservableProperty]
    public partial bool IsNoticeError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Notice"/> has text.</summary>
    public bool HasNotice => Notice is not null;

    /// <summary>Gets the recovery keys, newest first.</summary>
    public ObservableCollection<RestoreKeyViewModel> Keys { get; } = [];

    /// <summary>Gets the files of the AI that are listed for the restore.</summary>
    public ObservableCollection<RestoreFileRowViewModel> Files { get; } = [];

    /// <summary>Gets a value indicating whether the page is empty of keys (no key was ever saved or imported): the page explains how to make one.</summary>
    public bool ShowEmptyState => KeysLoaded && Keys.Count == 0;

    /// <summary>Gets a value indicating whether the keys panel and the working area are shown.</summary>
    public bool ShowMain => !ShowEmptyState;

    /// <summary>Gets a value indicating whether the files mode is on.</summary>
    public bool IsFilesMode => Mode == RestoreMode.Files;

    /// <summary>Gets a value indicating whether the text mode is on.</summary>
    public bool IsTextMode => Mode == RestoreMode.Text;

    /// <summary>Gets a value indicating whether the mode tabs are shown (they hide once the restore is under way).</summary>
    public bool ShowModeBar => Stage == RestoreStage.Input;

    /// <summary>Gets a value indicating whether the drop zone is shown (files mode, no file listed).</summary>
    public bool ShowDropZone => IsFilesMode && Stage == RestoreStage.Input && Files.Count == 0;

    /// <summary>Gets a value indicating whether the list of files is shown.</summary>
    public bool ShowFileList => IsFilesMode && Stage == RestoreStage.Input && Files.Count > 0;

    /// <summary>Gets a value indicating whether the text restore is shown.</summary>
    public bool ShowText => IsTextMode && Stage == RestoreStage.Input;

    /// <summary>Gets a value indicating whether a read or a write is under way (progress and the cancel button are shown).</summary>
    public bool ShowProgress => Stage is RestoreStage.Analyzing or RestoreStage.Restoring;

    /// <summary>Gets a value indicating whether the review of the bent codes is shown.</summary>
    public bool ShowReview => Stage == RestoreStage.Review;

    /// <summary>Gets a value indicating whether the result is shown.</summary>
    public bool ShowDone => Stage == RestoreStage.Done;

    /// <summary>Gets a value indicating whether the keys panel can change the key (not while files are read or written).</summary>
    public bool CanChangeKey => Stage == RestoreStage.Input;

    /// <inheritdoc />
    public void Dispose()
    {
        _secrets.Changed -= OnSecretsChanged;
        _lifetime.Cancel();
        _runCancellation?.Cancel();
        _analysis = null;
    }

    /// <summary>Loads the keys and opens them with the saved password. Safe to call again: only the first call works.</summary>
    /// <returns>A task that completes when the keys are listed and opened.</returns>
    public Task InitializeAsync() => _initialization ??= InitializeCoreAsync();

    /// <summary>
    /// Called every time the page is shown. The first call starts the page (see <see cref="InitializeAsync"/>); later calls read the list
    /// of keys again, so a key saved by an export (or by another window of the app) shows up. Nothing is reloaded while a restore is under way.
    /// </summary>
    /// <returns>A task that completes when the keys are listed and opened.</returns>
    public async Task OnShownAsync()
    {
        await InitializeAsync();
        if (!_shownBefore)
        {
            _shownBefore = true;
            return;
        }

        if (Stage == RestoreStage.Input)
        {
            await LoadKeysAsync();
        }
    }

    private async Task InitializeCoreAsync()
    {
        await _settings.InitializeAsync(_lifetime.Token);
        HideValues = _settings.Current.HideValuesInReview;
        await LoadKeysAsync();
    }

    partial void OnHideValuesChanged(bool value)
    {
        foreach (RestoreFuzzyItemViewModel item in FuzzyItems)
        {
            item.SetHidden(value);
        }

        foreach (RestoreFuzzyItemViewModel item in TextItems)
        {
            item.SetHidden(value);
        }

        RebuildTextPieces();
        OnPropertyChanged(nameof(HideValuesText));
    }

    partial void OnModeChanged(RestoreMode value) => RaiseLayoutChanged();

    partial void OnStageChanged(RestoreStage value) => RaiseLayoutChanged();

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    [RelayCommand(CanExecute = nameof(CanChangeMode))]
    private void SwitchToFiles() => Mode = RestoreMode.Files;

    [RelayCommand(CanExecute = nameof(CanChangeMode))]
    private void SwitchToText()
    {
        Mode = RestoreMode.Text;
        RebuildTextRestorer();
    }

    private bool CanChangeMode() => Stage == RestoreStage.Input;

    [RelayCommand]
    private void GoToCleanFiles() => _navigation.NavigateTo(NavKey.CleanFiles);

    [RelayCommand]
    private void OpenSettings() => _navigation.NavigateTo(NavKey.Settings);

    private void SetNotice(string text, bool isError)
    {
        Notice = text;
        IsNoticeError = isError;
    }

    // The layout flags depend on the mode, the stage and the two lists; one place raises them all.
    private void RaiseLayoutChanged()
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowMain));
        OnPropertyChanged(nameof(IsFilesMode));
        OnPropertyChanged(nameof(IsTextMode));
        OnPropertyChanged(nameof(ShowModeBar));
        OnPropertyChanged(nameof(ShowDropZone));
        OnPropertyChanged(nameof(ShowFileList));
        OnPropertyChanged(nameof(ShowText));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(ShowReview));
        OnPropertyChanged(nameof(ShowDone));
        OnPropertyChanged(nameof(CanChangeKey));
        OnPropertyChanged(nameof(HasKeys));
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(KeyCountText));
        OnPropertyChanged(nameof(FilesTitleText));
        RestoreCommand.NotifyCanExecuteChanged();
    }

    // Progress reports come from worker threads; they are applied on the UI context, in order.
    private sealed class UiProgress<T>(RestoreViewModel owner, Action<T> apply) : IProgress<T>
    {
        public void Report(T value)
        {
            if (owner._uiContext is { } context)
            {
                context.Post(_ => apply(value), null);
                return;
            }

            lock (owner._progressLock)
            {
                apply(value);
            }
        }
    }

    private BatchOptions CreateBatchOptions() => new(_settings.Current.EffectiveParallelFiles(Environment.ProcessorCount));
}
