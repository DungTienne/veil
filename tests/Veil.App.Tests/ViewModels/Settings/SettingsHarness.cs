using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.Tests.ViewModels.Export;
using Veil.App.Tests.ViewModels.Review;
using Veil.App.ViewModels.Settings;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Settings;

/// <summary>A settings page over a real settings store in a temp folder, with fakes for the picker, the dialogs and the shell.</summary>
internal sealed class SettingsHarness : IDisposable
{
    private SettingsHarness(AppSettings? initial, bool blockedStore, int cpuCount, TimeSpan saveDelay, string? version, string? savedPassword)
    {
        Root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-settingspage-" + Guid.NewGuid().ToString("N"))).FullName;
        string settingsPath = Path.Combine(Root, "settings.json");
        if (blockedStore)
        {
            // A path below a file: nothing can be created there, so saving fails like a full or locked disk.
            string blocker = Path.Combine(Root, "blocker");
            File.WriteAllText(blocker, "x");
            settingsPath = Path.Combine(blocker, "settings.json");
        }

        Store = new SettingsStore(settingsPath);
        Service = new SettingsService(Store, initial, NullLogger<SettingsService>.Instance, uiContext: null);
        Counting = new CountingSettingsService(Service);
        Paths = new AppPaths(Root, Path.Combine(Root, "logs"));
        Keys = new RecoveryKeyStore(Root);
        Secrets.Password = savedPassword;
        ViewModel = new SettingsViewModel(
            Counting,
            Picker,
            Dialogs,
            Shell,
            Navigation,
            Paths,
            Secrets,
            Keys,
            Loader,
            Clock,
            NullLogger<SettingsViewModel>.Instance,
            cpuCount,
            saveDelay,
            version);
    }

    public string Root { get; }

    public SettingsStore Store { get; }

    public SettingsService Service { get; }

    public CountingSettingsService Counting { get; }

    public AppPaths Paths { get; }

    public FakeFilePickerService Picker { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public FakeShellService Shell { get; } = new();

    public FakeNavigationService Navigation { get; } = new();

    public FakeSecretStore Secrets { get; } = new();

    public RecoveryKeyStore Keys { get; }

    public FakeLicenseTextLoader Loader { get; } = new();

    public ManualTimeProvider Clock { get; } = new();

    public SettingsViewModel ViewModel { get; }

    /// <summary>Creates the page.</summary>
    /// <param name="initial">The settings in use; null means the defaults.</param>
    /// <param name="blockedStore">Makes every save fail.</param>
    /// <param name="cpuCount">The number of processors.</param>
    /// <param name="saveDelay">The wait before the suffix is saved.</param>
    /// <param name="version">The informational version.</param>
    /// <param name="savedPassword">The recovery password that is saved when the page opens; null means none.</param>
    public static SettingsHarness Create(AppSettings? initial = null, bool blockedStore = false, int cpuCount = 8, TimeSpan? saveDelay = null, string? version = "0.1.0+abc123", string? savedPassword = null) =>
        new(initial ?? AppSettings.Default, blockedStore, cpuCount, saveDelay ?? TimeSpan.FromMilliseconds(400), version, savedPassword);

    /// <summary>Reads what is saved on disk.</summary>
    public Task<AppSettings> LoadSavedAsync() => Store.LoadAsync(TestContext.Current.CancellationToken);

    public void Dispose()
    {
        // Disposing the page flushes a pending suffix save and cancels its wait; let that save and any other one
        // still writing the settings file finish before the folder is deleted (it fails on slower machines otherwise).
        ViewModel.Dispose();
        ViewModel.WhenIdleAsync().Wait(TimeSpan.FromSeconds(30));
        Service.Dispose();
        Store.Dispose();
        Keys.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}

/// <summary>Passes everything to a real service and counts the updates that were asked for.</summary>
internal sealed class CountingSettingsService(ISettingsService inner) : ISettingsService
{
    public int UpdateCalls { get; private set; }

    public event EventHandler<SettingsChangedEventArgs>? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }

    public AppSettings Current => inner.Current;

    public Task InitializeAsync(CancellationToken ct = default) => inner.InitializeAsync(ct);

    public Task<bool> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default)
    {
        UpdateCalls++;
        return inner.UpdateAsync(change, ct);
    }
}

/// <summary>Gives a short text per asset and records what was read; can be told to fail.</summary>
internal sealed class FakeLicenseTextLoader : ILicenseTextLoader
{
    public List<string> Requested { get; } = [];

    public HashSet<string> Failing { get; } = [];

    public string Load(string assetPath)
    {
        Requested.Add(assetPath);
        return Failing.Contains(assetPath) ? throw new FileNotFoundException(assetPath) : "Text of " + assetPath;
    }
}
