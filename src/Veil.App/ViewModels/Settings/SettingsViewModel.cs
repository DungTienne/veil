using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels.Dialogs;
using Veil.App.ViewModels.Export;
using Veil.Core.Profiles;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Settings;

/// <summary>
/// The settings page: color theme, how many files are processed at once, where and how the new files are named, the safety
/// options, and the "about" block. Every change is saved at once through <see cref="ISettingsService"/> (the file name suffix
/// when the user stops typing), so the other screens always agree; when a save fails the control goes back to the value that is
/// really saved and the page shows a message. The page also follows changes made elsewhere (the export screen, the restore of
/// the defaults). Neither paths nor setting values are logged.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase, IDisposable
{
    /// <summary>The fewest files that can be processed at once.</summary>
    public const int MinParallelFiles = 1;

    /// <summary>The most files that can be processed at once.</summary>
    public const int MaxParallelFiles = 16;

    private static readonly TimeSpan _defaultSaveDelay = TimeSpan.FromMilliseconds(400);

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _parallelCaptionFormat = CompositeFormat.Parse(Strings.Settings_Parallel_Caption_Format);
    private static readonly CompositeFormat _parallelAutoCaptionFormat = CompositeFormat.Parse(Strings.Settings_Parallel_CaptionAuto_Format);
    private static readonly CompositeFormat _subfolderCaptionFormat = CompositeFormat.Parse(Strings.Settings_Folder_CaptionSubfolder_Format);
    private static readonly CompositeFormat _versionFormat = CompositeFormat.Parse(Strings.Settings_About_Version_Format);

    private readonly ISettingsService _settings;
    private readonly IFilePickerService _filePicker;
    private readonly IDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly INavigationService _navigation;
    private readonly AppPaths _paths;
    private readonly ISecretStore _secrets;
    private readonly RecoveryKeyStore _keyStore;
    private readonly ILicenseTextLoader _licenseLoader;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly int _cpuCount;
    private readonly TimeSpan _saveDelay;

    // Ends the folder picker wait when the page is disposed. Not disposed itself: a late Cancel() must not throw.
    private readonly CancellationTokenSource _lifetime = new();

    // True while the page puts values of the settings into the controls; those changes are not the user's and are never saved.
    private bool _refreshing;
    private bool _suppressFolderChange;

    private Task _saves = Task.CompletedTask;
    private Task _folderChange = Task.CompletedTask;
    private Task _suffixSave = Task.CompletedTask;
    private CancellationTokenSource? _suffixSaveCancellation;
    private string? _pendingSuffix;

    // Saves that were asked for and are not done. While there are any, the page keeps what the user sees; it shows the saved
    // values again when the last one is done.
    private int _inFlight;
    private bool _batchFailed;

    /// <summary>Initializes the page with the settings in use.</summary>
    /// <param name="settings">The settings of the whole app; the page reads and changes them only through it.</param>
    /// <param name="filePicker">Lets the user pick the custom output folder.</param>
    /// <param name="dialogs">Shows the question of the restore and the license dialog.</param>
    /// <param name="shell">Opens the log folder.</param>
    /// <param name="navigation">Opens the Restore page.</param>
    /// <param name="paths">Gives the log folder.</param>
    /// <param name="secrets">Keeps the password of the recovery keys; the page can make it forget the password.</param>
    /// <param name="keyStore">Gives the folder of the recovery keys.</param>
    /// <param name="licenseLoader">Reads the license texts of the license dialog.</param>
    /// <param name="timeProvider">The clock of the pause before the file name suffix is saved.</param>
    /// <param name="logger">Receives operation names and error codes only.</param>
    public SettingsViewModel(
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        IShellService shell,
        INavigationService navigation,
        AppPaths paths,
        ISecretStore secrets,
        RecoveryKeyStore keyStore,
        ILicenseTextLoader licenseLoader,
        TimeProvider timeProvider,
        ILogger<SettingsViewModel> logger)
        : this(settings, filePicker, dialogs, shell, navigation, paths, secrets, keyStore, licenseLoader, timeProvider, logger, Environment.ProcessorCount, _defaultSaveDelay, ReadInformationalVersion())
    {
    }

    /// <summary>Initializes the page with explicit values for what the tests control.</summary>
    /// <param name="settings">The settings of the whole app.</param>
    /// <param name="filePicker">Lets the user pick the custom output folder.</param>
    /// <param name="dialogs">Shows the question of the restore and the license dialog.</param>
    /// <param name="shell">Opens the log folder.</param>
    /// <param name="navigation">Opens the Restore page.</param>
    /// <param name="paths">Gives the log folder.</param>
    /// <param name="secrets">Keeps the password of the recovery keys; the page can make it forget the password.</param>
    /// <param name="keyStore">Gives the folder of the recovery keys.</param>
    /// <param name="licenseLoader">Reads the license texts of the license dialog.</param>
    /// <param name="timeProvider">The clock of the pause before the file name suffix is saved.</param>
    /// <param name="logger">Receives operation names and error codes only.</param>
    /// <param name="cpuCount">The number of logical processors of the machine.</param>
    /// <param name="saveDelay">How long the file name suffix must stay unchanged before it is saved; zero saves at once.</param>
    /// <param name="informationalVersion">The version text of the build (it may end with <c>+hash</c>).</param>
    internal SettingsViewModel(
        ISettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        IShellService shell,
        INavigationService navigation,
        AppPaths paths,
        ISecretStore secrets,
        RecoveryKeyStore keyStore,
        ILicenseTextLoader licenseLoader,
        TimeProvider timeProvider,
        ILogger<SettingsViewModel> logger,
        int cpuCount,
        TimeSpan saveDelay,
        string? informationalVersion)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(licenseLoader);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _settings = settings;
        _filePicker = filePicker;
        _dialogs = dialogs;
        _shell = shell;
        _navigation = navigation;
        _paths = paths;
        _secrets = secrets;
        _keyStore = keyStore;
        _licenseLoader = licenseLoader;
        _timeProvider = timeProvider;
        _logger = logger;
        _cpuCount = Math.Max(1, cpuCount);
        _saveDelay = saveDelay;

        CpuCount = _cpuCount;
        VersionText = string.Format(CultureInfo.CurrentCulture, _versionFormat, CleanVersion(informationalVersion));

        // The first values: not a change by the user.
        _refreshing = true;
        SelectedTheme = ThemeChoice.All[0];
        SelectedFolderChoice = OutputFolderChoice.All[0];
        FileNameSuffix = AppSettings.DefaultFileNameSuffix;
        _refreshing = false;
        Refresh(settings.Current, force: true);

        // The page lives as long as the app (the shell caches it), but the subscription is removed on Dispose all the same.
        settings.Changed += OnSettingsChanged;
        HasSavedRecoveryPassword = secrets.HasPassword;
        secrets.Changed += OnSecretsChanged;
    }

    /// <summary>Gets the entries of the color theme drop-down.</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from the view, which needs an instance property.")]
    public IReadOnlyList<ThemeChoice> ThemeChoices => ThemeChoice.All;

    /// <summary>Gets or sets the theme; choosing another one saves it and the app shows it at once.</summary>
    [ObservableProperty]
    public partial ThemeChoice SelectedTheme { get; set; }

    /// <summary>Gets the number of logical processors of the machine.</summary>
    public int CpuCount { get; }

    /// <summary>Gets the number the stepper shows: the fixed value, or in automatic mode the number the app chooses.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseParallelCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseParallelCommand))]
    [NotifyPropertyChangedFor(nameof(ParallelCaptionText))]
    public partial int ParallelFiles { get; private set; }

    /// <summary>Gets a value indicating whether the number of files is chosen by the app (not fixed by the user).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseAutoParallelCommand))]
    [NotifyPropertyChangedFor(nameof(ParallelCaptionText))]
    [NotifyPropertyChangedFor(nameof(IsParallelFixed))]
    public partial bool IsParallelAuto { get; private set; }

    /// <summary>Gets a value indicating whether the user fixed the number (the link "use automatic" is shown).</summary>
    public bool IsParallelFixed => !IsParallelAuto;

    /// <summary>Gets the text under the title of the stepper; in automatic mode it also tells the number the app chose.</summary>
    public string ParallelCaptionText => IsParallelAuto
        ? string.Format(CultureInfo.CurrentCulture, _parallelAutoCaptionFormat, CpuCount, ParallelFiles)
        : string.Format(CultureInfo.CurrentCulture, _parallelCaptionFormat, CpuCount);

    /// <summary>Gets the entries of the output folder drop-down.</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from the view, which needs an instance property.")]
    public IReadOnlyList<OutputFolderChoice> FolderChoices => OutputFolderChoice.All;

    /// <summary>Gets or sets the mode of the output folder; "another folder" first asks for the folder and goes back when the user cancels.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomFolder))]
    [NotifyPropertyChangedFor(nameof(FolderCaptionText))]
    public partial OutputFolderChoice SelectedFolderChoice { get; set; }

    /// <summary>Gets the custom output folder, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FolderCaptionText))]
    public partial string? CustomOutputFolder { get; private set; }

    /// <summary>Gets a value indicating whether the output folder is the one the user picked (its path and the change button are shown).</summary>
    public bool IsCustomFolder => SelectedFolderChoice.IsCustom;

    /// <summary>Gets the text under the title of the folder row: what the chosen mode means, or the custom path.</summary>
    public string FolderCaptionText => SelectedFolderChoice.Mode switch
    {
        OutputFolderMode.SubfolderBesideSource => string.Format(CultureInfo.CurrentCulture, _subfolderCaptionFormat, AppSettings.OutputSubfolderName),
        OutputFolderMode.BesideSource => Strings.Settings_Folder_CaptionBeside_Text,
        _ => string.IsNullOrWhiteSpace(CustomOutputFolder) ? Strings.Settings_Folder_CaptionNone_Text : CustomOutputFolder,
    };

    /// <summary>Gets or sets the text of the file name suffix. A usable text is saved after the user stops typing; an unusable one shows <see cref="SuffixError"/> and is not saved.</summary>
    [ObservableProperty]
    public partial string FileNameSuffix { get; set; }

    /// <summary>Gets why the suffix cannot be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuffixError))]
    public partial string? SuffixError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="SuffixError"/> has text.</summary>
    public bool HasSuffixError => SuffixError is not null;

    /// <summary>Gets the example before the suffix: "bao_cao.xlsx → bao_cao".</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from the view, which needs an instance property.")]
    public string ExampleBeforeText => Strings.Settings_Suffix_ExampleBefore_Text;

    /// <summary>Gets the suffix of the example (the suffix that is really used, so the default one while the text is unusable).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExampleText))]
    public partial string ExampleSuffixText { get; private set; } = AppSettings.DefaultFileNameSuffix;

    /// <summary>Gets the example after the suffix: the file extension.</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from the view, which needs an instance property.")]
    public string ExampleAfterText => Strings.Settings_Suffix_ExampleAfter_Text;

    /// <summary>Gets the whole example as one text ("bao_cao.xlsx → bao_cao_cleaned.xlsx").</summary>
    public string ExampleText => ExampleBeforeText + ExampleSuffixText + ExampleAfterText;

    /// <summary>Gets or sets whether a new file is scanned again after the export.</summary>
    [ObservableProperty]
    public partial bool VerifyAfterExport { get; set; }

    /// <summary>Gets or sets whether the hidden information of a file is removed by default (the main switch of the export screen; its items are chosen there).</summary>
    [ObservableProperty]
    public partial bool RemoveMetadataByDefault { get; set; }

    /// <summary>Gets or sets whether the values are hidden when the review opens.</summary>
    [ObservableProperty]
    public partial bool HideValuesInReview { get; set; }

    /// <summary>Gets a value indicating whether a password for the recovery keys is saved on this machine (the forget button is on).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ForgetRecoveryPasswordCommand))]
    [NotifyPropertyChangedFor(nameof(RecoveryPasswordCaptionText))]
    public partial bool HasSavedRecoveryPassword { get; private set; }

    /// <summary>Gets the text under the title of the saved password row; it tells what happens when the password is forgotten, or that none is saved.</summary>
    public string RecoveryPasswordCaptionText => HasSavedRecoveryPassword
        ? Strings.Settings_RecoveryPassword_Caption_Text
        : Strings.Settings_RecoveryPassword_CaptionNone_Text;

    /// <summary>Gets the line of the about block: "Phiên bản 0.1.0 · Windows x64".</summary>
    public string VersionText { get; }

    /// <summary>Gets the message of the notice bar (a setting could not be saved, the log folder could not be opened), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="ErrorText"/> has text.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>Stops listening to the settings and saves a suffix that waits for the end of the typing.</summary>
    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _secrets.Changed -= OnSecretsChanged;
        FlushSuffixSave();
        _lifetime.Cancel();
    }

    /// <summary>Gets a task that completes when everything that was scheduled (a folder picker, the suffix wait, the saves) is done.</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] snapshot = [_folderChange, _suffixSave, _saves];
            await Task.WhenAll(snapshot);
            if (ReferenceEquals(snapshot[0], _folderChange) && ReferenceEquals(snapshot[1], _suffixSave) && ReferenceEquals(snapshot[2], _saves))
            {
                return;
            }
        }
    }

    /// <summary>Removes the version suffix of a build (<c>+hash</c>) from a version text.</summary>
    /// <param name="informationalVersion">The informational version, or null.</param>
    /// <returns>The version without the suffix; <c>0.0.0</c> when there is none.</returns>
    internal static string CleanVersion(string? informationalVersion)
    {
        string version = informationalVersion?.Trim() ?? string.Empty;
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            version = version[..plus];
        }

        return version.Length == 0 ? "0.0.0" : version;
    }

    private static string? ReadInformationalVersion() =>
        typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    partial void OnSelectedThemeChanged(ThemeChoice value)
    {
        if (!_refreshing)
        {
            ThemePreference theme = value.Value;
            EnqueueSave(settings => settings with { Theme = theme });
        }
    }

    partial void OnSelectedFolderChoiceChanged(OutputFolderChoice oldValue, OutputFolderChoice newValue)
    {
        if (_refreshing || _suppressFolderChange)
        {
            return;
        }

        if (newValue.IsCustom)
        {
            _folderChange = ChooseCustomFolderAsync(oldValue);
            return;
        }

        OutputFolderMode mode = newValue.Mode;
        EnqueueSave(settings => settings with { OutputFolder = mode });
    }

    partial void OnFileNameSuffixChanged(string value)
    {
        if (_refreshing)
        {
            return;
        }

        string? error = ValidateSuffix(value);
        SuffixError = error;
        RefreshExample();
        if (error is not null)
        {
            // Not saved: what was saved before stays, and a text that waits for its save is dropped.
            _suffixSaveCancellation?.Cancel();
            _pendingSuffix = null;
            return;
        }

        ScheduleSuffixSave();
    }

    partial void OnVerifyAfterExportChanged(bool value)
    {
        if (!_refreshing)
        {
            EnqueueSave(settings => settings with { VerifyAfterExport = value });
        }
    }

    partial void OnRemoveMetadataByDefaultChanged(bool value)
    {
        if (!_refreshing)
        {
            // Only the main switch; the items stay as they are (they are chosen on the export screen).
            EnqueueSave(settings => settings with { Metadata = settings.Metadata with { Enabled = value } });
        }
    }

    partial void OnHideValuesInReviewChanged(bool value)
    {
        if (!_refreshing)
        {
            EnqueueSave(settings => settings with { HideValuesInReview = value });
        }
    }

    [RelayCommand(CanExecute = nameof(CanIncreaseParallel))]
    private void IncreaseParallel() => FixParallel(ParallelFiles + 1);

    private bool CanIncreaseParallel() => ParallelFiles < MaxParallelFiles;

    [RelayCommand(CanExecute = nameof(CanDecreaseParallel))]
    private void DecreaseParallel() => FixParallel(ParallelFiles - 1);

    private bool CanDecreaseParallel() => ParallelFiles > MinParallelFiles;

    [RelayCommand(CanExecute = nameof(IsParallelFixed))]
    private void UseAutoParallel()
    {
        IsParallelAuto = true;
        ParallelFiles = AppSettings.Default.EffectiveParallelFiles(_cpuCount);
        EnqueueSave(settings => settings with { MaxParallelFiles = null });
    }

    // From the automatic mode the stepper starts at the number that was shown, so + and - move that number by one.
    private void FixParallel(int value)
    {
        int fixedValue = Math.Clamp(value, MinParallelFiles, MaxParallelFiles);
        IsParallelAuto = false;
        ParallelFiles = fixedValue;
        EnqueueSave(settings => settings with { MaxParallelFiles = fixedValue });
    }

    // The "change" button next to the path of the custom folder; the drop-down uses the same picker.
    [RelayCommand]
    private Task ChangeCustomFolderAsync()
    {
        _folderChange = ChooseCustomFolderAsync(SelectedFolderChoice);
        return _folderChange;
    }

    // Asks first. The recovery keys are not touched; only the password that Veil remembers goes.
    [RelayCommand(CanExecute = nameof(HasSavedRecoveryPassword))]
    private async Task ForgetRecoveryPasswordAsync()
    {
        bool confirmed = await _dialogs.ConfirmAsync(
            Strings.Settings_RecoveryPassword_Forget_Title,
            Strings.Settings_RecoveryPassword_Forget_Message_Text,
            Strings.Settings_RecoveryPassword_Forget_Primary_Button,
            Strings.Settings_RecoveryPassword_Forget_Cancel_Button);
        if (!confirmed)
        {
            return;
        }

        bool forgotten;
        try
        {
            forgotten = await _secrets.ForgetAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // The page was disposed.
            return;
        }

        HasSavedRecoveryPassword = _secrets.HasPassword;
        ErrorText = forgotten ? null : Strings.Settings_RecoveryPassword_Error_Forget_Text;
    }

    [RelayCommand]
    private void OpenRecoveryKeyFolder()
    {
        try
        {
            // The folder does not exist before the first key is saved.
            Directory.CreateDirectory(_keyStore.Folder);
            if (!_shell.OpenFolder(_keyStore.Folder))
            {
                ErrorText = Strings.Settings_Error_OpenKeyFolder_Text;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            LogOpenKeyFolderFailed(exception);
            ErrorText = Strings.Settings_Error_OpenKeyFolder_Text;
        }
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        try
        {
            // The folder does not exist before the first log line is written.
            Directory.CreateDirectory(_paths.LogFolder);
            if (!_shell.OpenFolder(_paths.LogFolder))
            {
                ErrorText = Strings.Settings_Error_OpenLogFolder_Text;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            LogOpenLogFolderFailed(exception);
            ErrorText = Strings.Settings_Error_OpenLogFolder_Text;
        }
    }

    [RelayCommand]
    private async Task ShowLicensesAsync() => await _dialogs.ShowAsync(new LicensesDialogViewModel(_licenseLoader));

    [RelayCommand]
    private async Task RestoreDefaultsAsync()
    {
        bool confirmed = await _dialogs.ConfirmAsync(
            Strings.Settings_Restore_Title,
            Strings.Settings_Restore_Message_Text,
            Strings.Settings_Restore_Primary_Button,
            Strings.Settings_Restore_Cancel_Button);
        if (!confirmed)
        {
            return;
        }

        // A suffix that the user is still typing is part of what is restored.
        _suffixSaveCancellation?.Cancel();
        _pendingSuffix = null;
        SuffixError = null;

        // The profile in use and the recent files are not settings of this page; the rules are not touched either.
        await EnqueueSave(settings => AppSettings.Default with { LastProfileName = settings.LastProfileName, RecentFiles = settings.RecentFiles });
    }

    // The caption of the recovery keys says they are deleted on the Restore page: the link goes there.
    [RelayCommand]
    private void OpenRestore() => _navigation.NavigateTo(NavKey.Restore);

    [RelayCommand]
    private void DismissError() => ErrorText = null;

    private async Task ChooseCustomFolderAsync(OutputFolderChoice previous)
    {
        string? folder = null;
        try
        {
            folder = await _filePicker.PickFolderAsync(Strings.FilePicker_OutputFolder_Title, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // The page was disposed while the picker was open.
        }
        catch (Exception exception)
        {
            LogPickerFailed(exception);
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            // Cancelling keeps what the user had; nothing is saved.
            SelectWithoutChange(previous);
            return;
        }

        CustomOutputFolder = folder;
        SelectWithoutChange(OutputFolderChoice.For(OutputFolderMode.Custom));
        await EnqueueSave(settings => settings with { OutputFolder = OutputFolderMode.Custom, CustomOutputFolder = folder });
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

    // Called when the password of the recovery keys was set, changed or forgotten (the export screen does that too).
    private void OnSecretsChanged(object? sender, EventArgs e) => HasSavedRecoveryPassword = _secrets.HasPassword;

    // Called on the UI thread when the settings changed anywhere in the app (also by this page).
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        // The page's own saves are on their way; it shows the saved values when the last one is done.
        if (_inFlight == 0)
        {
            Refresh(e.New, force: false);
        }
    }

    // Shows the settings in the controls without saving anything. A suffix the user is typing (waiting for its save, or unusable) stays.
    private void Refresh(AppSettings settings, bool force)
    {
        _refreshing = true;
        try
        {
            SelectedTheme = ThemeChoice.For(settings.Theme);
            IsParallelAuto = settings.MaxParallelFiles is null;
            ParallelFiles = settings.EffectiveParallelFiles(_cpuCount);
            CustomOutputFolder = settings.CustomOutputFolder;
            SelectedFolderChoice = OutputFolderChoice.For(settings.OutputFolder);
            VerifyAfterExport = settings.VerifyAfterExport;
            RemoveMetadataByDefault = settings.Metadata.Enabled;
            HideValuesInReview = settings.HideValuesInReview;

            if (force || (_pendingSuffix is null && SuffixError is null))
            {
                FileNameSuffix = settings.FileNameSuffix;
                SuffixError = null;
                RefreshExample();
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    // The suffix as it is used for names: blank or unusable text means the default one (as everywhere else).
    private void RefreshExample() =>
        ExampleSuffixText = (AppSettings.Default with { FileNameSuffix = FileNameSuffix ?? string.Empty }).GetNormalizedFileNameSuffix();

    private static string? ValidateSuffix(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Strings.Settings_Suffix_Error_Empty_Text;
        }

        return text.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? Strings.Settings_Suffix_Error_InvalidChars_Text : null;
    }

    // The suffix is saved when the user stops typing; the other options are saved at once.
    private void ScheduleSuffixSave()
    {
        _suffixSaveCancellation?.Cancel();
        _pendingSuffix = FileNameSuffix;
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

    // Saves take turns in the order they were asked for. A failed save puts the saved values back and shows a message.
    private Task<bool> EnqueueSave(Func<AppSettings, AppSettings> update)
    {
        _inFlight++;
        Task<bool> save = SaveAfterAsync(_saves, update);
        _saves = save;
        return save;
    }

    private async Task<bool> SaveAfterAsync(Task previous, Func<AppSettings, AppSettings> update)
    {
        await previous;
        bool saved;
        try
        {
            // Not cancelled by the page: an option changed just before leaving is still saved. The service logs a failed save.
            saved = await _settings.UpdateAsync(update, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSaveCrashed(exception);
            saved = false;
        }

        _inFlight--;
        if (saved)
        {
            if (!_batchFailed)
            {
                ErrorText = null;
            }
        }
        else
        {
            _batchFailed = true;
            ErrorText = Strings.Settings_Error_SaveFailed_Text;
        }

        if (_inFlight == 0)
        {
            _batchFailed = false;
            Refresh(_settings.Current, force: false);
        }

        return saved;
    }

    // Log messages carry operation names only, never paths or values.
    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder picker failed")]
    private partial void LogPickerFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving a setting crashed")]
    private partial void LogSaveCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening the folder of the recovery keys failed")]
    private partial void LogOpenKeyFolderFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening the log folder failed")]
    private partial void LogOpenLogFolderFailed(Exception exception);
}
