using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

/// <summary>Paths of the .xls fixtures made by <c>tests/TestFiles/xls/make-xls-fixtures.ps1</c> (fake data only).</summary>
internal static class XlsFixtures
{
    /// <summary>Gets the full path of a fixture copied to the test output folder.</summary>
    /// <param name="name">File name, for example <c>basic.xls</c>.</param>
    public static string Path(string name)
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "TestFiles", "xls", name);
        Assert.True(File.Exists(path), $"Fixture {name} was not copied to the output folder.");
        return path;
    }

    /// <summary>Opens a fixture for reading.</summary>
    /// <param name="name">File name, for example <c>basic.xls</c>.</param>
    public static FileStream Open(string name) => new(Path(name), FileMode.Open, FileAccess.Read, FileShare.Read);
}
