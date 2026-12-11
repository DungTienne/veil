using Xunit;

namespace Veil.Core.Tests.Profiles;

/// <summary>Gives each test its own temporary folder and removes it afterwards.</summary>
public abstract class ProfileFolderTestBase : IDisposable
{
    protected ProfileFolderTestBase()
    {
        Root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-profiles-" + Guid.NewGuid().ToString("N"))).FullName;
    }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected string Root { get; }

    public void Dispose()
    {
        Directory.Delete(Root, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Lists the names of the files in a folder (no folders), sorted.</summary>
    protected static string[] FileNames(string folder) =>
        Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder).Select(path => Path.GetFileName(path)!).Order(StringComparer.OrdinalIgnoreCase)]
            : [];
}
