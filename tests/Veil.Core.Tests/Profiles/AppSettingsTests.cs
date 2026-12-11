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
