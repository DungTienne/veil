using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.Tests.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.Services;

/// <summary>A profile written by version 0.1.0 gets the new built-in kinds; the service tells once, and an import reports it in its result.</summary>
public sealed class ActiveProfileServiceUpgradeTests : IDisposable
{
    private const string DefaultName = "Mặc định";

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-upgrade-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly ProfileStore _store;
    private readonly SettingsStore _settings;
    private readonly SettingsService _settingsService;
    private readonly ActiveProfileService _service;
    private int _upgradeEvents;

    public ActiveProfileServiceUpgradeTests()
    {
        _store = new ProfileStore(Path.Combine(_root, "profiles"), DefaultName);
        _settings = new SettingsStore(Path.Combine(_root, "settings.json"));
        _settingsService = new SettingsService(_settings, initial: null, NullLogger<SettingsService>.Instance, uiContext: null);
        _service = new ActiveProfileService(_store, _settingsService, NullLogger<ActiveProfileService>.Instance, uiContext: null);
        _service.PendingUpgradeChanged += (_, _) => _upgradeEvents++;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _service.Dispose();
        _settingsService.Dispose();
        _store.Dispose();
        _settings.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task InitializeAsync_CurrentProfileFromVersion010_HasAPendingUpgradeAsync()
    {
        await _store.SaveAsync(OldProfileData.Version010(DefaultName), previousName: null, Token);

        await _service.InitializeAsync(Token);

        Assert.Equal(new ProfileUpgradeNotice(DefaultName, 12), _service.PendingUpgrade);
        Assert.Equal(1, _upgradeEvents);
        Assert.Equal(16, _service.Current.Rules.OfType<BuiltInRule>().Count());
    }

    [Fact]
    public async Task InitializeAsync_UpToDateProfile_HasNoPendingUpgradeAsync()
    {
        await _service.InitializeAsync(Token);

        Assert.Null(_service.PendingUpgrade);
        Assert.Equal(0, _upgradeEvents);
    }

    [Fact]
    public async Task DismissUpgrade_ClearsTheNoticeAndRaisesTheEventAsync()
    {
        await _store.SaveAsync(OldProfileData.Version010(DefaultName), previousName: null, Token);
        await _service.InitializeAsync(Token);

        _service.DismissUpgrade();
        _service.DismissUpgrade();

        Assert.Null(_service.PendingUpgrade);
        Assert.Equal(2, _upgradeEvents);
    }

    [Fact]
    public async Task SelectAsync_ProfileFromVersion010_HasAPendingUpgradeOnlyTheFirstTimeAsync()
    {
        await _service.InitializeAsync(Token);
        await _store.SaveAsync(OldProfileData.Version010("Cũ"), previousName: null, Token);

        await _service.SelectAsync("Cũ", Token);
        Assert.Equal(new ProfileUpgradeNotice("Cũ", 12), _service.PendingUpgrade);

        _service.DismissUpgrade();
        await _service.SelectAsync(DefaultName, Token);
        await _service.SelectAsync("Cũ", Token);

        // The first load wrote the profile back, so there is nothing to add the second time.
        Assert.Null(_service.PendingUpgrade);
    }

    [Fact]
    public async Task ImportAsync_FileFromVersion010_ReportsTheAddedKindsInTheResultAndLeavesNoPendingNoticeAsync()
    {
        await _service.InitializeAsync(Token);
        await _store.SaveAsync(OldProfileData.Version010("Cũ"), previousName: null, Token);
        string file = Path.Combine(_root, "cu.json");
        Assert.True((await _store.ExportAsync("Cũ", file, Token)).IsSuccess);

        ProfileOperationResult result = await _service.ImportAsync(file, Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(12, result.AddedBuiltInKinds);
        Assert.Null(_service.PendingUpgrade);
        Assert.Equal(16, _service.Current.Rules.OfType<BuiltInRule>().Count());
    }

    [Fact]
    public async Task ImportAsync_UpToDateFile_ReportsNothingAddedAsync()
    {
        await _service.InitializeAsync(Token);
        string file = Path.Combine(_root, "moi.json");
        Assert.True((await _service.ExportAsync(file, Token)).IsSuccess);

        ProfileOperationResult result = await _service.ImportAsync(file, Token);

        Assert.Equal(0, result.AddedBuiltInKinds);
    }
}
