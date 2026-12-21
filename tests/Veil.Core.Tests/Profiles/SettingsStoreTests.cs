using Microsoft.Extensions.Logging;
using Veil.Core.Metadata;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class SettingsStoreTests : ProfileFolderTestBase
{
    private readonly CapturingLogger<SettingsStore> _logger = new();

    private string SettingsPath => Path.Combine(Root, "Veil", "settings.json");

    private SettingsStore CreateStore() => new(SettingsPath, _logger);

    [Fact]
    public void Constructor_BlankPath_Throws()
    {
        Assert.Throws<ArgumentException>(() => new SettingsStore(" "));
        Assert.Throws<ArgumentNullException>(() => new SettingsStore(null!));
    }

    [Fact]
    public async Task SaveAsync_NullSettings_ThrowsAsync()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => CreateStore().SaveAsync(null!, Token));
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ReturnsDefaultAsync()
    {
        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(AppSettings.Default, settings);
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsEverySettingAsync()
    {
        var store = CreateStore();
        var saved = new AppSettings
        {
            Theme = ThemePreference.Dark,
            MaxParallelFiles = 6,
            OutputFolder = OutputFolderMode.Custom,
            CustomOutputFolder = @"D:\Kết quả",
            FileNameSuffix = "_sạch",
            VerifyAfterExport = false,
            Metadata = new MetadataOptions(Enabled: true, Authors: false, CompanyManager: true, Comments: false, CustomProperties: true, UnhideSheets: true),
            HideValuesInReview = true,
            LastProfileName = "Mặc định",
        };

        await store.SaveAsync(saved, Token);
        var loaded = await store.LoadAsync(Token);

        Assert.Equal(saved, loaded);
    }

    [Fact]
    public async Task SaveAsync_Settings_WritesReadableCamelCaseJsonWithStringEnumsAsync()
    {
        await CreateStore().SaveAsync(AppSettings.Default with { Theme = ThemePreference.Light, LastProfileName = "Mặc định SĐT" }, Token);

        var text = await File.ReadAllTextAsync(SettingsPath, Token);

        Assert.Contains("\"theme\": \"Light\"", text, StringComparison.Ordinal);
        Assert.Contains("\"outputFolder\": \"SubfolderBesideSource\"", text, StringComparison.Ordinal);
        Assert.Contains("Mặc định SĐT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_FolderMissing_CreatesFolderAndLeavesNoTemporaryFileAsync()
    {
        await CreateStore().SaveAsync(AppSettings.Default, Token);
        await CreateStore().SaveAsync(AppSettings.Default with { Theme = ThemePreference.Dark }, Token);

        Assert.Equal(["settings.json"], FileNames(Path.GetDirectoryName(SettingsPath)!));
    }

    [Fact]
    public async Task SaveAsync_TargetCannotBeReplaced_ThrowsAndRemovesTemporaryFileAsync()
    {
        // A folder where the file should go makes the final move fail after the temporary file was written.
        Directory.CreateDirectory(SettingsPath);

        await Assert.ThrowsAnyAsync<Exception>(() => CreateStore().SaveAsync(AppSettings.Default, Token));

        Assert.Empty(FileNames(Path.GetDirectoryName(SettingsPath)!));
    }

    [Fact]
    public async Task SaveAsync_CancelledBeforeWrite_LeavesOldFileAndNoTemporaryFileAsync()
    {
        var store = CreateStore();
        await store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Dark }, Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Light }, cancelled.Token));

        Assert.Equal(["settings.json"], FileNames(Path.GetDirectoryName(SettingsPath)!));
        Assert.Equal(ThemePreference.Dark, (await store.LoadAsync(Token)).Theme);
    }

    [Fact]
    public async Task SaveAsync_RecentFiles_RoundTripsAsync()
    {
        var store = CreateStore();
        var at = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);

        await store.SaveAsync(AppSettings.Default.WithRecentFiles([@"D:\a.docx", @"D:\b.xlsx"], at), Token);
        var loaded = await store.LoadAsync(Token);

        Assert.Equal([new RecentFile(@"D:\a.docx", at), new RecentFile(@"D:\b.xlsx", at)], loaded.RecentFiles);
    }

    [Fact]
    public async Task SaveAsync_ExportRecoveryEnabled_RoundTripsAsync()
    {
        var store = CreateStore();

        await store.SaveAsync(AppSettings.Default with { ExportRecoveryEnabled = true }, Token);
        var loaded = await store.LoadAsync(Token);

        Assert.True(loaded.ExportRecoveryEnabled);
    }

    [Fact]
    public async Task LoadAsync_FileWithoutTheRecoverySwitch_HasItOffAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"schemaVersion\": 1, \"verifyAfterExport\": false}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.False(settings.ExportRecoveryEnabled);
        Assert.False(settings.VerifyAfterExport);
    }

    [Fact]
    public async Task LoadAsync_FileWithoutThePasteRestoreSwitch_HasItOnAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"schemaVersion\": 1, \"verifyAfterExport\": false}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.True(settings.PasteRestoreEnabled);
        Assert.True(AppSettings.Default.PasteRestoreEnabled);
    }

    [Fact]
    public async Task SaveAsync_PasteRestoreEnabledOff_RoundTripsAsync()
    {
        var store = CreateStore();

        await store.SaveAsync(AppSettings.Default with { PasteRestoreEnabled = false }, Token);
        var loaded = await store.LoadAsync(Token);

        Assert.False(loaded.PasteRestoreEnabled);
    }

    [Fact]
    public async Task LoadAsync_FileWithoutRecentFiles_HasEmptyRecentFilesAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"schemaVersion\": 1, \"theme\": \"Dark\"}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Empty(settings.RecentFiles);
        Assert.Equal(AppSettings.Default with { Theme = ThemePreference.Dark }, settings);
    }

    [Fact]
    public async Task UpdateAsync_NullUpdate_ThrowsAsync()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => CreateStore().UpdateAsync(null!, Token));
    }

    [Fact]
    public async Task UpdateAsync_UpdateReturnsNull_ThrowsAndKeepsFileAsync()
    {
        var store = CreateStore();
        await store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Dark }, Token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(_ => null!, Token));

        Assert.Equal(ThemePreference.Dark, (await store.LoadAsync(Token)).Theme);
    }

    [Fact]
    public async Task UpdateAsync_MissingFile_AppliesToDefaultAndPersistsAsync()
    {
        var store = CreateStore();

        var saved = await store.UpdateAsync(current => current with { Theme = ThemePreference.Light }, Token);

        Assert.Equal(AppSettings.Default with { Theme = ThemePreference.Light }, saved);
        Assert.Equal(saved, await store.LoadAsync(Token));
    }

    [Fact]
    public async Task UpdateAsync_ExistingFile_KeepsOtherSettingsAndReturnsSavedAsync()
    {
        var store = CreateStore();
        var at = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);
        await store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Dark, FileNameSuffix = "_sạch" }, Token);

        var saved = await store.UpdateAsync(current => current.WithRecentFiles([@"D:\a.docx"], at), Token);

        var loaded = await store.LoadAsync(Token);
        Assert.Equal(ThemePreference.Dark, loaded.Theme);
        Assert.Equal("_sạch", loaded.FileNameSuffix);
        Assert.Equal([new RecentFile(@"D:\a.docx", at)], loaded.RecentFiles);
        Assert.Equal(saved.RecentFiles, loaded.RecentFiles);
    }

    [Fact]
    public async Task UpdateAsync_ConcurrentCalls_LoseNoUpdateAsync()
    {
        var store = CreateStore();
        var at = DateTimeOffset.UnixEpoch;
        const int Count = AppSettings.MaxRecentFiles;

        await Task.WhenAll(Enumerable.Range(0, Count).Select(i =>
            Task.Run(() => store.UpdateAsync(current => current.WithRecentFiles([$@"D:\file{i}.docx"], at), Token), Token)));

        var loaded = await store.LoadAsync(Token);
        Assert.Equal(Count, loaded.RecentFiles.Count);
        Assert.Equal(
            Enumerable.Range(0, Count).Select(i => $@"D:\file{i}.docx").Order(StringComparer.Ordinal),
            loaded.RecentFiles.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.Equal(["settings.json"], FileNames(Path.GetDirectoryName(SettingsPath)!));
    }

    [Fact]
    public async Task SaveAsyncAndUpdateAsync_Concurrent_DoNotInterleaveAsync()
    {
        var store = CreateStore();
        var saves = Enumerable.Range(0, 10).Select(i => Task.Run(() => store.SaveAsync(AppSettings.Default with { FileNameSuffix = $"_s{i}" }, Token), Token));
        var updates = Enumerable.Range(0, 10).Select(i => Task.Run(() => store.UpdateAsync(current => current with { LastProfileName = $"p{i}" }, Token), Token));

        await Task.WhenAll(saves.Concat(updates));

        var loaded = await store.LoadAsync(Token);
        Assert.StartsWith("_s", loaded.FileNameSuffix, StringComparison.Ordinal);
        Assert.Equal(["settings.json"], FileNames(Path.GetDirectoryName(SettingsPath)!));
    }

    [Fact]
    public async Task UpdateAsync_Cancelled_LeavesOldFileAsync()
    {
        var store = CreateStore();
        await store.SaveAsync(AppSettings.Default with { Theme = ThemePreference.Dark }, Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.UpdateAsync(current => current with { Theme = ThemePreference.Light }, cancelled.Token));

        Assert.Equal(ThemePreference.Dark, (await store.LoadAsync(Token)).Theme);
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"schemaVersion\": \"one\"}")]
    [InlineData("{\"theme\": \"Purple\"}")]
    public async Task LoadAsync_CorruptFile_ReturnsDefaultAndLogsWarningAsync(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, content, Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(AppSettings.Default, settings);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("settings.json", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_NewerSchemaVersion_ReturnsDefaultAndLogsWarningWithoutContentAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"schemaVersion\": 99, \"lastProfileName\": \"TOPSECRET\", \"futureThing\": [1]}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(AppSettings.Default, settings);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain("TOPSECRET", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_MissingProperties_UsesDefaultsForThemAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"theme\": \"Dark\"}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(AppSettings.Default with { Theme = ThemePreference.Dark }, settings);
    }

    [Fact]
    public async Task LoadAsync_ExplicitNullMetadata_UsesDefaultMetadataAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{\"metadata\": null}", Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(MetadataOptions.Default, settings.Metadata);
    }

    [Fact]
    public async Task LoadAsync_FileWithByteOrderMark_IsReadAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllBytesAsync(SettingsPath, [0xEF, 0xBB, 0xBF, .. "{\"theme\": \"Light\"}"u8], Token);

        var settings = await CreateStore().LoadAsync(Token);

        Assert.Equal(ThemePreference.Light, settings.Theme);
    }

    [Fact]
    public async Task LoadAsync_WithoutLogger_StillReturnsDefaultForCorruptFileAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "garbage", Token);

        var settings = await new SettingsStore(SettingsPath).LoadAsync(Token);

        Assert.Equal(AppSettings.Default, settings);
    }
}
