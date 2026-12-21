using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.Tests.ViewModels.Review;
using Veil.App.ViewModels.Export;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>
/// An export screen over a review of hand-built files, with a real settings store in a temp folder, fakes for the picker and the
/// shell, and a runner that the test scripts.
/// </summary>
internal sealed class ExportHarness : IDisposable
{
    private readonly ReviewHarness _review;

    private ExportHarness(
        ReviewHarness review,
        ExportRequest request,
        AppSettings settings,
        int excluded,
        ExportRunner? runner,
        TimeProvider? clock,
        TimeSpan saveDelay,
        string? savedPassword)
    {
        _review = review;
        Root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-export-" + Guid.NewGuid().ToString("N"))).FullName;
        Settings = new SettingsStore(Path.Combine(Root, "settings.json"));
        SettingsService = new SettingsService(Settings, settings, NullLogger<SettingsService>.Instance, uiContext: null);
        Request = request;
        Secrets.Password = savedPassword;
        Keys = new RecoveryKeyStore(Root);
        Clock = clock ?? new FixedClock(new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero));
        ViewModel = new ExportViewModel(
            request,
            excluded,
            runner ?? ExportTestData.Succeed,
            SettingsService,
            Picker,
            Shell,
            new ReportWriter(),
            new ReportText(),
            Secrets,
            Keys,
            Dialogs,
            Clipboard,
            Clock,
            NullLogger<ExportViewModel>.Instance,
            saveDelay,
            uiContext: null);
    }

    public string Root { get; }

    public SettingsStore Settings { get; }

    public SettingsService SettingsService { get; }

    public FakeFilePickerService Picker { get; } = new();

    public FakeShellService Shell { get; } = new();

    public FakeSecretStore Secrets { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public FakeClipboardService Clipboard { get; } = new();

    /// <summary>The store the screen saves recovery keys in; real, in the temp folder of the harness (keys go to its <c>keys</c> subfolder).</summary>
    public RecoveryKeyStore Keys { get; }

    public TimeProvider Clock { get; }

    public ExportRequest Request { get; }

    public ExportViewModel ViewModel { get; }

    /// <summary>Creates the harness over the review of files and waits until the names of the new files are worked out.</summary>
    /// <param name="files">The scanned files; defaults to the sample files of the review tests.</param>
    /// <param name="settings">The settings the screen starts with.</param>
    /// <param name="excluded">The number of files left out.</param>
    /// <param name="runner">The export; defaults to one that writes every file.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="saveDelay">How long the suffix waits before it is saved.</param>
    /// <param name="invalidRules">The rules of the scan that were skipped.</param>
    /// <param name="profile">The profile of the scan; defaults to the one of the review tests.</param>
    /// <param name="savedPassword">The recovery password that is saved when the screen opens; null means none.</param>
    public static async Task<ExportHarness> CreateAsync(
        IReadOnlyList<FileScanResult>? files = null,
        AppSettings? settings = null,
        int excluded = 0,
        ExportRunner? runner = null,
        TimeProvider? clock = null,
        TimeSpan? saveDelay = null,
        IReadOnlyList<Veil.Core.Detection.InvalidRule>? invalidRules = null,
        Profile? profile = null,
        string? savedPassword = null)
    {
        AppSettings start = settings ?? AppSettings.Default;
        ReviewHarness review = await ReviewHarness.LoadedAsync(files ?? ReviewTestData.SampleFiles(), profile);
        ExportRequest request = review.ViewModel.BuildExportRequest(ExportOptions.FromSettings(start, 1), invalidRules ?? [], []);
        var harness = new ExportHarness(review, request, start, excluded, runner, clock, saveDelay ?? TimeSpan.Zero, savedPassword);
        await harness.ViewModel.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return harness;
    }

    /// <summary>Waits until the names and the saves are done.</summary>
    public Task IdleAsync() => ViewModel.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    /// <summary>Starts the export and waits until the result is shown.</summary>
    public async Task RunAsync()
    {
        await ViewModel.StartCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await ViewModel.WhenFinishedAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    /// <summary>Reads what was saved.</summary>
    public async Task<AppSettings> LoadSettingsAsync()
    {
        await IdleAsync();
        return await Settings.LoadAsync(TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        // A test may end while a save it started is still writing the settings file; deleting the folder then fails
        // on slower machines. Disposing the screen flushes a pending suffix save and cancels its wait, so wait after it.
        ViewModel.Dispose();
        WaitForSaves();
        SettingsService.Dispose();
        Settings.Dispose();
        Keys.Dispose();
        _review.Dispose();
        Directory.Delete(Root, recursive: true);
    }

    private void WaitForSaves() => ViewModel.WhenIdleAsync().Wait(TimeSpan.FromSeconds(30));
}
