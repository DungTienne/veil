using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Veil.App.Resources;

namespace Veil.App.Services;

/// <summary>Shows the pickers of the main window's <see cref="TopLevel"/> storage provider.</summary>
public sealed class FilePickerService : IFilePickerService
{
    // The same extensions the document handlers read; plain text is not offered.
    private static readonly string[] _supportedPatterns = ["*.docx", "*.xlsx", "*.xls"];

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickFilesAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (GetStorageProvider() is not { CanOpen: true } storage)
        {
            return [];
        }

        var options = new FilePickerOpenOptions
        {
            Title = Strings.FilePicker_Files_Title,
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(Strings.FilePicker_Filter_Name) { Patterns = _supportedPatterns }],
        };

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options);
        return ToLocalPaths(files);
    }

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (GetStorageProvider() is not { CanPickFolder: true } storage)
        {
            return null;
        }

        var options = new FolderPickerOpenOptions
        {
            Title = Strings.FilePicker_Folder_Title,
            AllowMultiple = false,
        };

        IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(options);
        return ToLocalPaths(folders) is [var path] ? path : null;
    }

    // Items without a local path (for example a cloud placeholder) cannot be read by Core, so they are dropped.
    private static string[] ToLocalPaths(IReadOnlyList<IStorageItem> items)
    {
        var paths = new List<string>(items.Count);
        foreach (IStorageItem item in items)
        {
            if (item.TryGetLocalPath() is { Length: > 0 } path)
            {
                paths.Add(path);
            }

            item.Dispose();
        }

        return [.. paths];
    }

    // Resolved on every call: the window exists only after the application lifetime has started.
    private static IStorageProvider? GetStorageProvider() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
            ? TopLevel.GetTopLevel(window)?.StorageProvider
            : null;
}
