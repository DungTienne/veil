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

    private const string ReportExtension = "xlsx";
    private const string ReportPattern = "*.xlsx";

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
    public Task<string?> PickFolderAsync(CancellationToken ct = default) => PickFolderAsync(Strings.FilePicker_Folder_Title, ct);

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync(string title, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ct.ThrowIfCancellationRequested();
        if (GetStorageProvider() is not { CanPickFolder: true } storage)
        {
            return null;
        }

        var options = new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        };

        IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(options);
        return ToLocalPaths(folders) is [var path] ? path : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickSaveFileAsync(string suggestedName, string? initialFolder, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedName);
        ct.ThrowIfCancellationRequested();
        if (GetStorageProvider() is not { CanSave: true } storage)
        {
            return null;
        }

        var options = new FilePickerSaveOptions
        {
            Title = Strings.FilePicker_Report_Title,
            SuggestedFileName = suggestedName,
            DefaultExtension = ReportExtension,
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(Strings.FilePicker_Report_Filter_Name) { Patterns = [ReportPattern] }],
        };

        if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder))
        {
            using IStorageFolder? start = await storage.TryGetFolderFromPathAsync(initialFolder);
            options.SuggestedStartLocation = start;
        }

        using IStorageFile? file = await storage.SaveFilePickerAsync(options);
        if (file?.TryGetLocalPath() is not { Length: > 0 } path)
        {
            return null;
        }

        // The system adds the default extension when the user typed none; this keeps the promise for pickers that do not.
        return Path.HasExtension(path) ? path : path + "." + ReportExtension;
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
