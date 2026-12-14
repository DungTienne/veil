using Veil.Core.Metadata;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class AppSettingsTests
{
    [Fact]
    public void Default_NewUser_HasDocumentedValues()
    {
        var settings = AppSettings.Default;

        Assert.Equal(AppSettings.CurrentSchemaVersion, settings.SchemaVersion);
        Assert.Equal(ThemePreference.System, settings.Theme);
        Assert.Null(settings.MaxParallelFiles);
        Assert.Equal(OutputFolderMode.SubfolderBesideSource, settings.OutputFolder);
        Assert.Null(settings.CustomOutputFolder);
        Assert.Equal("_cleaned", settings.FileNameSuffix);
        Assert.True(settings.VerifyAfterExport);
        Assert.Equal(MetadataOptions.Default, settings.Metadata);
        Assert.False(settings.HideValuesInReview);
        Assert.Null(settings.LastProfileName);
        Assert.Empty(settings.RecentFiles);
    }

    [Fact]
    public void RecentFiles_Null_BecomesEmpty()
    {
        var settings = new AppSettings(RecentFiles: null);

        Assert.Empty(settings.RecentFiles);
        Assert.Equal(AppSettings.Default, settings);
    }

    [Fact]
    public void WithRecentFiles_NewPaths_GoToTopInGivenOrder()
    {
        var first = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var second = first.AddHours(1);

        var settings = AppSettings.Default
            .WithRecentFiles([@"C:\a.docx"], first)
            .WithRecentFiles([@"C:\b.docx", @"C:\c.docx"], second);

        Assert.Equal(
            [new RecentFile(@"C:\b.docx", second), new RecentFile(@"C:\c.docx", second), new RecentFile(@"C:\a.docx", first)],
            settings.RecentFiles);
    }

    [Fact]
    public void WithRecentFiles_ExistingPathWithOtherCase_MovesToTopWithNewTime()
    {
        var first = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var second = first.AddDays(1);
        var settings = AppSettings.Default.WithRecentFiles([@"C:\a.docx", @"C:\b.docx"], first);

        var updated = settings.WithRecentFiles([@"c:\B.DOCX"], second);

        Assert.Equal([new RecentFile(@"c:\B.DOCX", second), new RecentFile(@"C:\a.docx", first)], updated.RecentFiles);
    }

    [Fact]
    public void WithRecentFiles_SameFileNameInOtherFolder_IsKeptAsSeparateEntry()
    {
        var at = DateTimeOffset.UnixEpoch;

        var settings = AppSettings.Default.WithRecentFiles([@"C:\one\a.docx", @"C:\two\a.docx"], at);

        Assert.Equal(2, settings.RecentFiles.Count);
    }

    [Fact]
    public void WithRecentFiles_DuplicatesInInput_AreCollapsedKeepingFirst()
    {
        var at = DateTimeOffset.UnixEpoch;

        var settings = AppSettings.Default.WithRecentFiles([@"C:\a.docx", @"C:\b.docx", @"C:\A.docx"], at);

        Assert.Equal([new RecentFile(@"C:\a.docx", at), new RecentFile(@"C:\b.docx", at)], settings.RecentFiles);
    }

    [Fact]
    public void WithRecentFiles_BlankAndNullPaths_AreSkipped()
    {
        var at = DateTimeOffset.UnixEpoch;

        var settings = AppSettings.Default.WithRecentFiles([null!, "", "   ", @"C:\a.docx"], at);

        Assert.Equal([new RecentFile(@"C:\a.docx", at)], settings.RecentFiles);
    }

    [Fact]
    public void WithRecentFiles_OnlyBlankPaths_KeepsExistingEntries()
    {
        var at = DateTimeOffset.UnixEpoch;
        var settings = AppSettings.Default.WithRecentFiles([@"C:\a.docx"], at);

        var updated = settings.WithRecentFiles(["", " "], at.AddDays(1));

        Assert.Equal(settings.RecentFiles, updated.RecentFiles);
    }

    [Fact]
    public void WithRecentFiles_MoreThanTen_KeepsNewestTen()
    {
        var older = DateTimeOffset.UnixEpoch;
        var newer = older.AddDays(1);
        var settings = AppSettings.Default.WithRecentFiles(Enumerable.Range(1, 8).Select(i => $@"C:\old{i}.docx"), older);

        var updated = settings.WithRecentFiles(Enumerable.Range(1, 5).Select(i => $@"C:\new{i}.docx"), newer);

        Assert.Equal(AppSettings.MaxRecentFiles, updated.RecentFiles.Count);
        Assert.Equal(@"C:\new1.docx", updated.RecentFiles[0].Path);
        Assert.Equal(@"C:\new5.docx", updated.RecentFiles[4].Path);
        Assert.Equal(@"C:\old1.docx", updated.RecentFiles[5].Path);
        Assert.Equal(@"C:\old5.docx", updated.RecentFiles[9].Path);
    }

    [Fact]
    public void WithRecentFiles_MoreThanTenInOneCall_KeepsFirstTen()
    {
        var settings = AppSettings.Default.WithRecentFiles(Enumerable.Range(1, 15).Select(i => $@"C:\f{i}.docx"), DateTimeOffset.UnixEpoch);

        Assert.Equal(AppSettings.MaxRecentFiles, settings.RecentFiles.Count);
        Assert.Equal(@"C:\f1.docx", settings.RecentFiles[0].Path);
        Assert.Equal(@"C:\f10.docx", settings.RecentFiles[9].Path);
    }

    [Fact]
    public void WithRecentFiles_NullPaths_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => AppSettings.Default.WithRecentFiles(null!, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void WithRecentFiles_DoesNotChangeOriginalOrOtherSettings()
    {
        var original = AppSettings.Default with { Theme = ThemePreference.Dark };

        var updated = original.WithRecentFiles([@"C:\a.docx"], DateTimeOffset.UnixEpoch);

        Assert.Empty(original.RecentFiles);
        Assert.Equal(ThemePreference.Dark, updated.Theme);
    }

    [Fact]
    public void ClearRecentFiles_WithEntries_ReturnsSettingsWithoutThem()
    {
        var settings = AppSettings.Default
            .WithRecentFiles([@"C:\a.docx", @"C:\b.docx"], DateTimeOffset.UnixEpoch)
            .ClearRecentFiles();

        Assert.Empty(settings.RecentFiles);
        Assert.Equal(AppSettings.Default, settings);
    }

    [Fact]
    public void Json_RecentFiles_RoundTrips()
    {
        var at = new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.FromHours(7));
        var settings = AppSettings.Default.WithRecentFiles([@"D:\Hồ sơ\a.docx", @"D:\b.xlsx"], at);

        var bytes = ProfileJson.Serialize(settings, ProfileJson.SettingsTypeInfo);
        var status = ProfileJson.TryRead(bytes, ProfileJson.SettingsTypeInfo, AppSettings.CurrentSchemaVersion, out var loaded);

        Assert.Equal(JsonReadStatus.Ok, status);
        Assert.Equal(settings.RecentFiles, loaded!.RecentFiles);
    }

    [Theory]
    [InlineData("{\"theme\": \"Dark\"}")]
    [InlineData("{\"recentFiles\": null}")]
    [InlineData("{\"recentFiles\": []}")]
    public void Json_RecentFilesMissingNullOrEmpty_LoadsEmpty(string json)
    {
        var status = ProfileJson.TryRead(System.Text.Encoding.UTF8.GetBytes(json), ProfileJson.SettingsTypeInfo, AppSettings.CurrentSchemaVersion, out var loaded);

        Assert.Equal(JsonReadStatus.Ok, status);
        Assert.Empty(loaded!.RecentFiles);
    }

    [Fact]
    public void OutputSubfolderName_IsVeilCleaned()
    {
        Assert.Equal("Veil_cleaned", AppSettings.OutputSubfolderName);
    }

    [Theory]
    [InlineData(null, 0, 1)]
    [InlineData(null, 1, 1)]
    [InlineData(null, 2, 1)]
    [InlineData(null, 4, 3)]
    [InlineData(null, 5, 4)]
    [InlineData(null, 64, 4)]
    [InlineData(0, 8, 1)]
    [InlineData(-3, 8, 1)]
    [InlineData(3, 2, 3)]
    [InlineData(16, 2, 16)]
    [InlineData(100, 2, 16)]
    public void EffectiveParallelFiles_Configuration_ClampsToLimits(int? configured, int cpuCount, int expected)
    {
        var settings = AppSettings.Default with { MaxParallelFiles = configured };

        Assert.Equal(expected, settings.EffectiveParallelFiles(cpuCount));
    }

    [Theory]
    [InlineData("_cleaned", "_cleaned")]
    [InlineData("_sạch", "_sạch")]
    [InlineData("-v2", "-v2")]
    [InlineData("", "_cleaned")]
    [InlineData("   ", "_cleaned")]
    [InlineData(null, "_cleaned")]
    [InlineData("a/b", "_cleaned")]
    [InlineData("a\\b", "_cleaned")]
    [InlineData("a:b", "_cleaned")]
    [InlineData("what?", "_cleaned")]
    public void GetNormalizedFileNameSuffix_Suffix_FallsBackWhenUnusable(string? suffix, string expected)
    {
        var settings = AppSettings.Default with { FileNameSuffix = suffix! };

        Assert.Equal(expected, settings.GetNormalizedFileNameSuffix());
    }
}
