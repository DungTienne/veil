using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>A review view model over hand-built results, with a real profile store in a temp folder, and the helpers to drive it.</summary>
internal sealed class ReviewHarness : IDisposable
{
    private readonly bool _brokenStore;
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-review-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>Creates the review; call <see cref="LoadAsync"/> to build its table.</summary>
    /// <param name="files">The scanned files.</param>
    /// <param name="profile">The profile of the scan; defaults to <see cref="ReviewTestData.Profile"/>.</param>
    /// <param name="debounce">The delay of the search and of the preview; zero (the default) works at once.</param>
    /// <param name="time">The clock; defaults to the real one.</param>
    /// <param name="compute">The preview function; null uses the real one.</param>
    /// <param name="brokenStore">True to make saving the profile fail.</param>
    /// <param name="settings">The settings in use; null uses the defaults.</param>
    public ReviewHarness(
        IReadOnlyList<FileScanResult> files,
        Profile? profile = null,
        TimeSpan? debounce = null,
        TimeProvider? time = null,
        PreviewCompute? compute = null,
        bool brokenStore = false,
        AppSettings? settings = null)
    {
        Profile = profile ?? ReviewTestData.Profile();

        // A folder below a file cannot be created: the save then fails the way a full or locked disk does.
        string storeFolder = Path.Combine(_root, "profiles");
        if (brokenStore)
        {
            string blocker = Path.Combine(_root, "blocker");
            File.WriteAllText(blocker, "x");
            storeFolder = Path.Combine(blocker, "profiles");
        }

        _brokenStore = brokenStore;
        Store = new ProfileStore(storeFolder, "Test");
        Settings = new SettingsStore(Path.Combine(_root, "settings.json"));
        SettingsService = new SettingsService(Settings, settings, NullLogger<SettingsService>.Instance, uiContext: null);
        Service = new ActiveProfileService(Store, SettingsService, NullLogger<ActiveProfileService>.Instance, uiContext: null);
        ViewModel = new ReviewViewModel(
            Profile,
            files,
            Service,
            SettingsService,
            time ?? TimeProvider.System,
            NullLogger<ReviewViewModel>.Instance,
            debounce ?? TimeSpan.Zero,
            compute);
    }

    public Profile Profile { get; }

    public ProfileStore Store { get; }

    public SettingsStore Settings { get; }

    public SettingsService SettingsService { get; }

    public ActiveProfileService Service { get; }

    public ReviewViewModel ViewModel { get; }

    /// <summary>Creates the harness and builds the table.</summary>
    public static async Task<ReviewHarness> LoadedAsync(
        IReadOnlyList<FileScanResult> files,
        Profile? profile = null,
        TimeSpan? debounce = null,
        TimeProvider? time = null,
        PreviewCompute? compute = null,
        bool brokenStore = false,
        AppSettings? settings = null)
    {
        var harness = new ReviewHarness(files, profile, debounce, time, compute, brokenStore, settings);
        await harness.LoadAsync();
        return harness;
    }

    /// <summary>Builds the table and waits until the first preview is shown.</summary>
    public async Task LoadAsync()
    {
        // The profile of the scan is the stored profile in use (unless the store is broken), as it is in the app.
        if (!_brokenStore)
        {
            await Store.SaveAsync(Profile, previousName: null, TestContext.Current.CancellationToken);
        }

        await Service.InitializeAsync(TestContext.Current.CancellationToken);
        await ViewModel.LoadAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await IdleAsync();
    }

    /// <summary>Waits until everything the view model scheduled is done.</summary>
    public Task IdleAsync() => ViewModel.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30));

    /// <summary>Gets the row of a value by its most frequent spelling.</summary>
    public ValueGroupViewModel Row(string value) => ViewModel.AllGroups.Single(group => group.RawValue == value);

    public void Dispose()
    {
        ViewModel.Dispose();
        Service.Dispose();
        SettingsService.Dispose();
        Store.Dispose();
        Settings.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
