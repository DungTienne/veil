using Veil.App.Services;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class AppPathsTests
{
    private static readonly string _appData = Path.Combine(Path.GetTempPath(), "roaming");
    private static readonly string _localAppData = Path.Combine(Path.GetTempPath(), "local");

    private static AppPaths Resolve(string? variable) =>
        AppPaths.Resolve(name => name == AppPaths.DataFolderVariable ? variable : null, _appData, _localAppData);

    [Fact]
    public void Resolve_VariableMissing_UsesTheUsualFolders()
    {
        AppPaths paths = Resolve(null);

        Assert.Equal(Path.Combine(_appData, "Veil"), paths.DataFolder);
        Assert.Equal(Path.Combine(_localAppData, "Veil", "logs"), paths.LogFolder);
        Assert.False(paths.IsOverridden);
        Assert.False(paths.IsOverrideIgnored);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_VariableBlank_UsesTheUsualFoldersWithoutComplaint(string value)
    {
        AppPaths paths = Resolve(value);

        Assert.Equal(Path.Combine(_appData, "Veil"), paths.DataFolder);
        Assert.False(paths.IsOverridden);
        Assert.False(paths.IsOverrideIgnored);
    }

    [Fact]
    public void Resolve_AbsolutePath_PutsDataThereAndLogsBelowIt()
    {
        string folder = Path.Combine(Path.GetTempPath(), "veil-data");

        AppPaths paths = Resolve(folder);

        Assert.Equal(folder, paths.DataFolder);
        Assert.Equal(Path.Combine(folder, "logs"), paths.LogFolder);
        Assert.True(paths.IsOverridden);
        Assert.False(paths.IsOverrideIgnored);
    }

    [Fact]
    public void Resolve_AbsolutePathWithSpacesAround_IsTrimmedAndNormalized()
    {
        string folder = Path.Combine(Path.GetTempPath(), "veil-data");

        AppPaths paths = Resolve("  " + Path.Combine(folder, "sub", "..") + "  ");

        Assert.Equal(folder, paths.DataFolder);
    }

    [Theory]
    [InlineData("data")]
    [InlineData(@"..\data")]
    [InlineData("./data")]
    public void Resolve_RelativePath_IsIgnoredAndUsesTheUsualFolders(string value)
    {
        AppPaths paths = Resolve(value);

        Assert.Equal(Path.Combine(_appData, "Veil"), paths.DataFolder);
        Assert.Equal(Path.Combine(_localAppData, "Veil", "logs"), paths.LogFolder);
        Assert.False(paths.IsOverridden);
        Assert.True(paths.IsOverrideIgnored);
    }

    [Fact]
    public void Resolve_NullReader_Throws() =>
        Assert.Throws<ArgumentNullException>(() => AppPaths.Resolve(null!, _appData, _localAppData));
}
