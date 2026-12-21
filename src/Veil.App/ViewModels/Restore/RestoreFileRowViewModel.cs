using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>One file the AI returned, in the list of the restore page: what was found in it and how well the chosen key fits it.</summary>
public sealed partial class RestoreFileRowViewModel : ObservableObject
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _folderFormat = CompositeFormat.Parse(Strings.Restore_File_Folder_Format);
    private static readonly CompositeFormat _matchFormat = CompositeFormat.Parse(Strings.Restore_File_Match_Format);

    internal RestoreFileRowViewModel(string path, long size)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        Path = path;
        FileName = System.IO.Path.GetFileName(path);
        Kind = string.Equals(System.IO.Path.GetExtension(path), ".docx", StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;
        FolderText = string.Format(
            CultureInfo.CurrentCulture,
            _folderFormat,
            System.IO.Path.GetDirectoryName(path) ?? string.Empty,
            FileSizeFormatter.Format(size));
    }

    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; }

    /// <summary>Gets the name of the file with its extension.</summary>
    public string FileName { get; }

    /// <summary>Gets the kind of document, which decides the icon.</summary>
    public FileItemKind Kind { get; }

    /// <summary>Gets a value indicating whether the file is a Word document.</summary>
    public bool IsWord => Kind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the file is an Excel workbook.</summary>
    public bool IsExcel => Kind == FileItemKind.Excel;

    /// <summary>Gets the line under the name: the folder and the size.</summary>
    public string FolderText { get; }

    /// <summary>Gets how far the search for codes in the file is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady), nameof(IsFailed), nameof(IsBusy), nameof(ShowsMatchOk), nameof(ShowsMatchNone), nameof(ShowsKeyMissing))]
    public partial RestoreFileState State { get; private set; } = RestoreFileState.Waiting;

    /// <summary>Gets how many different codes were found in the file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CodesFoundText))]
    public partial int CodesFound { get; private set; }

    /// <summary>Gets how many of the codes of the file the chosen key holds; null while no key is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchText), nameof(ShowsMatchOk), nameof(ShowsMatchNone), nameof(ShowsKeyMissing))]
    public partial int? MatchedCount { get; private set; }

    /// <summary>Gets why the file cannot be read; empty otherwise.</summary>
    [ObservableProperty]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the file was read.</summary>
    public bool IsReady => State == RestoreFileState.Ready;

    /// <summary>Gets a value indicating whether the file could not be read.</summary>
    public bool IsFailed => State == RestoreFileState.Failed;

    /// <summary>Gets a value indicating whether the file waits to be read or is being read.</summary>
    public bool IsBusy => State is RestoreFileState.Waiting or RestoreFileState.Reading;

    /// <summary>Gets the number of codes found, formatted for the table.</summary>
    public string CodesFoundText => IsReady ? FileSizeFormatter.FormatCount(CodesFound) : "-";

    /// <summary>Gets <c>Khớp 2.874 mã</c>.</summary>
    public string MatchText => string.Format(CultureInfo.CurrentCulture, _matchFormat, FileSizeFormatter.FormatCount(MatchedCount ?? 0));

    /// <summary>Gets a value indicating whether the chosen key holds at least one code of the file.</summary>
    public bool ShowsMatchOk => IsReady && MatchedCount is > 0;

    /// <summary>Gets a value indicating whether the chosen key holds none of the codes of the file.</summary>
    public bool ShowsMatchNone => IsReady && MatchedCount == 0;

    /// <summary>Gets a value indicating whether the file was read but no key is open to compare with.</summary>
    public bool ShowsKeyMissing => IsReady && MatchedCount is null;

    /// <summary>Gets the codes of the file as the inventory found them.</summary>
    internal FileCodeInventory? Inventory { get; private set; }

    internal void SetReading() => State = RestoreFileState.Reading;

    internal void SetWaiting()
    {
        Inventory = null;
        State = RestoreFileState.Waiting;
    }

    internal void SetInventory(FileCodeInventory inventory, string? errorText)
    {
        ArgumentNullException.ThrowIfNull(inventory);

        Inventory = inventory;
        if (inventory.Error is not null)
        {
            ErrorText = errorText ?? string.Empty;
            CodesFound = 0;
            State = RestoreFileState.Failed;
            return;
        }

        ErrorText = string.Empty;
        CodesFound = inventory.Codes.Count;
        State = RestoreFileState.Ready;
    }

    internal void SetMatchedCount(int? matched) => MatchedCount = matched;
}
