using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-settings-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        foreach (IDisposable disposable in _disposables)
        {
            disposable.Dispose();
        }

        Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string SettingsPath => Path.Combine(_root, "settings.json");

    private (SettingsService Service, SettingsStore Store) Create(string? path = null, AppSettings? initial = null, SynchronizationContext? uiContext = null)
    {
        var store = new SettingsStore(path ?? SettingsPath);
        var service = new SettingsService(store, initial, NullLogger<SettingsService>.Instance, uiContext);
        _disposables.Add(service);
        _disposables.Add(store);
        return (service, store);
    }

    // A path below a file: nothing can be created there, so saving fails like a full or locked disk.
    private string BlockedPath()
    {
        string blocker = Path.Combine(_root, "blocker-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        return Path.Combine(blocker, "settings.json");
    }

    [Fact]
    public void Current_BeforeInitialize_IsTheDefaults()
    {
        (SettingsService service, _) = Create();

        Assert.Equal(AppSettings.Default, service.Current);
    }

    [Fact]
    public void Current_Seeded_IsTheSeed()
    {
        AppSettings seed = AppSettings.Default with { Theme = ThemePreference.Dark };

        (SettingsService service, _) = Create(initial: seed);

        Assert.Equal(ThemePreference.Dark, service.Current.Theme);
    }

    [Fact]
    public async Task Initialize_Seeded_DoesNotReadTheFileAsync()
    {
        (SettingsService service, SettingsStore store) = Create(initial: AppSettings.Default with { Theme = ThemePreference.Dark });
        await store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Light }, Token);

        await service.InitializeAsync(Token);

        Assert.Equal(ThemePreference.Dark, service.Current.Theme);
    }

    [Fact]
    public async Task Initialize_ReadsTheFileAsync()
    {
        (SettingsService service, SettingsStore store) = Create();
        await store.SaveAsync(AppSettings.Default with { FileNameSuffix = "_moi", MaxParallelFiles = 3 }, Token);

        await service.InitializeAsync(Token);
        await service.InitializeAsync(Token);

        Assert.Equal("_moi", service.Current.FileNameSuffix);
        Assert.Equal(3, service.Current.MaxParallelFiles);
    }

    [Fact]
    public async Task Initialize_MissingFile_GivesTheDefaultsAsync()
    {
        (SettingsService service, _) = Create();

        await service.InitializeAsync(Token);

        Assert.Equal(AppSettings.Default, service.Current);
    }

    [Fact]
    public async Task Update_Succeeds_SavesAndChangesCurrentAsync()
    {
        (SettingsService service, SettingsStore store) = Create();

        bool saved = await service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, Token);

        Assert.True(saved);
        Assert.Equal(ThemePreference.Dark, service.Current.Theme);
        Assert.Equal(ThemePreference.Dark, (await store.LoadAsync(Token)).Theme);
    }

    [Fact]
    public async Task Update_WaitsForTheFirstReadingAsync()
    {
        (SettingsService service, SettingsStore store) = Create();
        await store.SaveAsync(AppSettings.Default with { LastProfileName = "Mẫu" }, Token);

        await service.UpdateAsync(settings => settings with { Theme = ThemePreference.Light }, Token);

        AppSettings saved = await store.LoadAsync(Token);
        Assert.Equal("Mẫu", saved.LastProfileName);
        Assert.Equal(ThemePreference.Light, saved.Theme);
    }

    [Fact]
    public async Task Update_SaveFails_ReturnsFalseKeepsTheOldSettingsAndRaisesNothingAsync()
    {
        (SettingsService service, _) = Create(BlockedPath());
        var raised = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => raised.Add(e);

        bool saved = await service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, Token);

        Assert.False(saved);
        Assert.Equal(AppSettings.Default, service.Current);
        Assert.Empty(raised);
    }

    [Fact]
    public async Task Update_AfterAFailedSave_WorksOnTheOldSettingsAsync()
    {
        string path = BlockedPath();
        (SettingsService service, _) = Create(path);
        await service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, Token);

        // The disk is fine again.
        File.Delete(Path.GetDirectoryName(path)!);
        bool saved = await service.UpdateAsync(settings => settings with { FileNameSuffix = "_x" }, Token);

        Assert.True(saved);
        Assert.Equal(ThemePreference.System, service.Current.Theme);
        Assert.Equal("_x", service.Current.FileNameSuffix);
    }

    [Fact]
    public async Task Update_Succeeds_RaisesChangedWithOldAndNewAsync()
    {
        (SettingsService service, _) = Create();
        var raised = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => raised.Add(e);

        await service.UpdateAsync(settings => settings with { HideValuesInReview = true }, Token);

        SettingsChangedEventArgs args = Assert.Single(raised);
        Assert.False(args.Old.HideValuesInReview);
        Assert.True(args.New.HideValuesInReview);
        Assert.Same(service.Current, args.New);
    }

    [Fact]
    public async Task Update_NothingChanges_DoesNotSaveOrRaiseAsync()
    {
        (SettingsService service, _) = Create();
        var raised = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => raised.Add(e);

        bool saved = await service.UpdateAsync(settings => settings, Token);

        Assert.True(saved);
        Assert.Empty(raised);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public async Task Update_ConcurrentUpdates_TakeTurnsAndKeepEveryChangeAsync()
    {
        (SettingsService service, SettingsStore store) = Create();

        await Task.WhenAll(
            service.UpdateAsync(settings => settings with { FileNameSuffix = "_a" }, Token),
            service.UpdateAsync(settings => settings with { VerifyAfterExport = false }, Token),
            service.UpdateAsync(settings => settings with { HideValuesInReview = true }, Token));

        AppSettings saved = await store.LoadAsync(Token);
        Assert.Equal("_a", saved.FileNameSuffix);
        Assert.False(saved.VerifyAfterExport);
        Assert.True(saved.HideValuesInReview);
        Assert.Equal(saved with { RecentFiles = [] }, service.Current with { RecentFiles = [] });
    }

    [Fact]
    public async Task Update_Cancelled_ChangesNothingAsync()
    {
        (SettingsService service, _) = Create();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, cancellation.Token));

        Assert.Equal(ThemePreference.System, service.Current.Theme);
    }

    [Fact]
    public async Task Update_NullChange_ThrowsAsync()
    {
        (SettingsService service, _) = Create();

        await Assert.ThrowsAsync<ArgumentNullException>(() => service.UpdateAsync(null!, Token));
    }

    [Fact]
    public async Task Changed_RaisedOffTheUiThread_IsPostedToTheUiContextAsync()
    {
        var uiContext = new QueueContext();
        (SettingsService service, _) = Create(uiContext: uiContext);
        var raised = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => raised.Add(e);

        await Task.Run(() => service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, Token), Token);

        // The state is already changed; only the announcement waits for the UI thread.
        Assert.Equal(ThemePreference.Dark, service.Current.Theme);
        Assert.Empty(raised);
        uiContext.RunAll();
        Assert.Equal(ThemePreference.Dark, Assert.Single(raised).New.Theme);
    }

    [Fact]
    public void Constructor_NullStore_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new SettingsService(null!));

    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queue)
            {
                _queue.Enqueue((d, state));
            }
        }

        public void RunAll()
        {
            while (true)
            {
                (SendOrPostCallback Callback, object? State) item;
                lock (_queue)
                {
                    if (!_queue.TryDequeue(out item))
                    {
                        return;
                    }
                }

                item.Callback(item.State);
            }
        }
    }
}
