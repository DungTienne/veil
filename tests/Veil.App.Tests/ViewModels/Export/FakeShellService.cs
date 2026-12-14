using Veil.App.Services;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>Hand-written shell fake: records what was opened and answers with a preset value.</summary>
internal sealed class FakeShellService : IShellService
{
    /// <summary>Gets or sets what every call returns.</summary>
    public bool Succeeds { get; set; } = true;

    /// <summary>Gets the files that were opened.</summary>
    public List<string> OpenedFiles { get; } = [];

    /// <summary>Gets the files that were shown in their folder.</summary>
    public List<string> ShownFiles { get; } = [];

    /// <summary>Gets the folders that were opened.</summary>
    public List<string> OpenedFolders { get; } = [];

    /// <inheritdoc />
    public bool OpenFile(string path)
    {
        OpenedFiles.Add(path);
        return Succeeds;
    }

    /// <inheritdoc />
    public bool ShowInFolder(string path)
    {
        ShownFiles.Add(path);
        return Succeeds;
    }

    /// <inheritdoc />
    public bool OpenFolder(string folder)
    {
        OpenedFolders.Add(folder);
        return Succeeds;
    }
}
