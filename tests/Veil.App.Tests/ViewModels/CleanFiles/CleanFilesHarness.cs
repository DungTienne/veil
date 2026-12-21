using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.Export;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Export;
using Veil.App.ViewModels.Review;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>
/// Everything a clean files test needs: temp folders, the real runner with a scripted Word handler and the real
/// workbook handler, real stores in a temp folder, and fakes for the pickers, the dialogs and the clock.
/// </summary>
internal sealed class CleanFilesHarness : IDisposable
{
    private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(30);

    private readonly CleanFilesViewModel _viewModel;

    public CleanFilesHarness()
    {
        Root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-clean-" + Guid.NewGuid().ToString("N"))).FullName;
        FilesFolder = Directory.CreateDirectory(Path.Combine(Root, "files")).FullName;
        string data = Directory.CreateDirectory(Path.Combine(Root, "data")).FullName;
        Profiles = new ProfileStore(Path.Combine(data, "profiles"), Strings.Profile_Default_Name);
        Settings = new SettingsStore(Path.Combine(data, "settings.json"));
        Runner = new BatchRunner([Handler, new XlsxHandler()]);
        SettingsService = new SettingsService(Settings, initial: null, NullLogger<SettingsService>.Instance, uiContext: null);
        ActiveProfile = new ActiveProfileService(Profiles, SettingsService, NullLogger<ActiveProfileService>.Instance, uiContext: null);
        ReviewFactory = new ReviewViewModelFactory(ActiveProfile, SettingsService, Clock);
        RecoveryKeys = new RecoveryKeyStore(data);
        Apply = new ApplyService([Handler, new XlsxHandler()], new MetadataCleaner());
        ExportFactory = new ExportViewModelFactory(Apply, SettingsService, Picker, Shell, new ReportWriter(), new ReportText(), new FakeSecretStore(), RecoveryKeys, Dialogs, new FakeClipboardService(), Clock);

        // A null UI context applies progress at once on the reporting thread, which keeps the tests deterministic.
        _viewModel = new CleanFilesViewModel(
            Runner,
            ActiveProfile,
            SettingsService,
            Picker,
            Dialogs,
            Navigation,
            ReviewFactory,
            ExportFactory,
            Clock,
            NullLogger<CleanFilesViewModel>.Instance,
            uiContext: null);
    }

    public string Root { get; }

    public string FilesFolder { get; }

    public ScriptedDocxHandler Handler { get; } = new();

    public FakeFilePickerService Picker { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public RecoveryKeyStore RecoveryKeys { get; }

    public FakeNavigationService Navigation { get; } = new();

    public FakeTimeProvider Clock { get; } = new();

    public ProfileStore Profiles { get; }

    public SettingsStore Settings { get; }

    public SettingsService SettingsService { get; }

    public ActiveProfileService ActiveProfile { get; }

    public BatchRunner Runner { get; }

    public ReviewViewModelFactory ReviewFactory { get; }

    public ApplyService Apply { get; }

    public ExportViewModelFactory ExportFactory { get; }

    public FakeShellService Shell { get; } = new();

    public CleanFilesViewModel ViewModel => _viewModel;

    /// <summary>Saves the settings (one file scanned at a time by default, so files run in the order they were added) and initializes the page.</summary>
    /// <param name="parallelFiles">How many files are scanned at once.</param>
    /// <param name="lastProfileName">The profile that was used last, or null.</param>
    public async Task StartAsync(int parallelFiles = 1, string? lastProfileName = null)
    {
        await Settings.SaveAsync(AppSettings.Default with { MaxParallelFiles = parallelFiles, LastProfileName = lastProfileName });
        await SettingsService.InitializeAsync();
        await _viewModel.InitializeAsync();
    }

    /// <summary>Changes the settings the way the settings page does.</summary>
    /// <param name="change">Returns the new settings.</param>
    public async Task UpdateSettingsAsync(Func<AppSettings, AppSettings> change) =>
        Assert.True(await SettingsService.UpdateAsync(change, TestContext.Current.CancellationToken));

    /// <summary>Saves a profile next to the default one (the default is only created when the profiles folder is empty).</summary>
    /// <param name="profile">The profile.</param>
    public async Task SaveProfileAsync(Profile profile)
    {
        await Profiles.EnsureDefaultAsync(TestContext.Current.CancellationToken);
        await Profiles.SaveAsync(profile, previousName: null, TestContext.Current.CancellationToken);
    }

    /// <summary>Creates a file of the given size (the content is never read: the scripted handler stands in) and returns its path.</summary>
    /// <param name="name">The file name; may include a subfolder.</param>
    /// <param name="size">The size in bytes.</param>
    public string CreateFile(string name, int size = 2048)
    {
        string path = Path.Combine(FilesFolder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    /// <summary>Creates the files that do not exist yet and adds them to the page; does not wait for the scan.</summary>
    /// <param name="names">The file names.</param>
    public async Task AddAsync(params string[] names)
    {
        string[] paths = [.. names.Select(name => File.Exists(Path.Combine(FilesFolder, name)) ? Path.Combine(FilesFolder, name) : CreateFile(name))];
        await _viewModel.AddPathsAsync(paths);
    }

    /// <summary>Adds the files and waits until the scan has finished.</summary>
    /// <param name="names">The file names.</param>
    public async Task AddAndScanAsync(params string[] names)
    {
        await AddAsync(names);
        await WaitForScanAsync();
    }

    /// <summary>Waits until the scan loop is idle. A fail-safe timeout turns a hang into a failure.</summary>
    public Task WaitForScanAsync() => _viewModel.WhenScanFinishedAsync().WaitAsync(_failSafe);

    /// <summary>Waits for a signal, with the fail-safe timeout.</summary>
    /// <param name="task">The signal.</param>
    public static Task WaitAsync(Task task) => task.WaitAsync(_failSafe);

    /// <summary>Gets the file of the list with this name.</summary>
    /// <param name="name">The file name.</param>
    public FileItemViewModel Item(string name) => _viewModel.Files.Single(file => file.FileName == name);

    public void Dispose()
    {
        _viewModel.Dispose();
        ActiveProfile.Dispose();
        SettingsService.Dispose();
        RecoveryKeys.Dispose();
        Profiles.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}
