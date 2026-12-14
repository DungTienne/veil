namespace Veil.App.Services;

/// <summary>Opens files and folders with the programs of the operating system. Only paths are passed; nothing is read here.</summary>
public interface IShellService
{
    /// <summary>Opens a file with the program the system has for its type.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>True when the system accepted the request; false when the file is missing or no program could be started.</returns>
    bool OpenFile(string path);

    /// <summary>Opens the folder of a file in the file manager and selects the file.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>True when the file manager was started; false when it could not be.</returns>
    bool ShowInFolder(string path);

    /// <summary>Opens a folder in the file manager.</summary>
    /// <param name="folder">The full path of the folder.</param>
    /// <returns>True when the file manager was started; false when the folder is missing or it could not be started.</returns>
    bool OpenFolder(string folder);
}
