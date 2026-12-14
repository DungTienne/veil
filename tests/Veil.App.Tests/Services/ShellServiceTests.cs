using Veil.App.Services;
using Xunit;

namespace Veil.App.Tests.Services;

/// <summary>Only the cases that must not start a program: the shell is not started by tests.</summary>
public sealed class ShellServiceTests
{
    private static string MissingPath(string name) => Path.Combine(Path.GetTempPath(), "veil-shell-" + Guid.NewGuid().ToString("N"), name);

    [Fact]
    public void OpenFile_MissingFile_ReturnsFalse() =>
        Assert.False(new ShellService().OpenFile(MissingPath("a.xlsx")));

    [Fact]
    public void OpenFolder_MissingFolder_ReturnsFalse() =>
        Assert.False(new ShellService().OpenFolder(MissingPath("folder")));

    [Fact]
    public void ShowInFolder_MissingFileInAMissingFolder_ReturnsFalse() =>
        Assert.False(new ShellService().ShowInFolder(MissingPath("a.xlsx")));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Methods_BlankPath_Throw(string path)
    {
        var shell = new ShellService();

        Assert.Throws<ArgumentException>(() => shell.OpenFile(path));
        Assert.Throws<ArgumentException>(() => shell.ShowInFolder(path));
        Assert.Throws<ArgumentException>(() => shell.OpenFolder(path));
    }
}
