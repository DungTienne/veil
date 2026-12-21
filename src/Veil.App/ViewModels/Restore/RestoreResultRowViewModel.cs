using System.Globalization;
using System.Text;

using Veil.App.Resources;
using Veil.Core.Documents;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>One line of the result table: the restored file (or why there is none), with the counts of its restore.</summary>
public sealed class RestoreResultRowViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _folderFormat = CompositeFormat.Parse(Strings.Restore_File_Folder_Format);
    private static readonly CompositeFormat _failedFormat = CompositeFormat.Parse(Strings.Restore_Result_Failed_Format);

    internal RestoreResultRowViewModel(RestoreFileResult result, IReportText text)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(text);

        SourcePath = result.Path;
        OutputPath = result.OutputPath;
        string shown = result.OutputPath ?? result.Path;
        FileName = Path.GetFileName(shown);
        Kind = string.Equals(Path.GetExtension(shown), ".docx", StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;
        RestoredCount = result.ExactCount + result.AcceptedFuzzyCount;
        ReviewCount = result.AcceptedFuzzyCount + result.SkippedFuzzyCount;
        ResultKind = result.Status switch
        {
            RestoreFileStatus.Restored => RestoreResultKind.Restored,
            RestoreFileStatus.NothingToRestore => RestoreResultKind.Nothing,
            RestoreFileStatus.Cancelled => RestoreResultKind.Cancelled,
            _ => RestoreResultKind.Failed,
        };

        string folder = Path.GetDirectoryName(shown) ?? string.Empty;
        FolderText = result.OutputSize is { } size
            ? string.Format(CultureInfo.CurrentCulture, _folderFormat, folder, FileSizeFormatter.Format(size))
            : folder;
        StatusText = ResultKind switch
        {
            RestoreResultKind.Nothing => Strings.Restore_Result_Nothing_Text,
            RestoreResultKind.Cancelled => Strings.Restore_Result_Cancelled_Text,
            RestoreResultKind.Failed => string.Format(
                CultureInfo.CurrentCulture,
                _failedFormat,
                result.Error is { } error && error != FileErrorCode.Cancelled ? text.FileError(error) : Strings.Restore_Result_UnknownError_Text),
            _ => string.Empty,
        };
    }

    /// <summary>Gets the path of the file of the AI.</summary>
    public string SourcePath { get; }

    /// <summary>Gets the path of the restored file; null when none was written.</summary>
    public string? OutputPath { get; }

    /// <summary>Gets the name of the restored file (or of the file of the AI when none was written).</summary>
    public string FileName { get; }

    /// <summary>Gets the kind of document, which decides the icon.</summary>
    public FileItemKind Kind { get; }

    /// <summary>Gets a value indicating whether the file is a Word document.</summary>
    public bool IsWord => Kind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the file is an Excel workbook.</summary>
    public bool IsExcel => Kind == FileItemKind.Excel;

    /// <summary>Gets the folder and the size of the restored file.</summary>
    public string FolderText { get; }

    /// <summary>Gets how the restore of the file ended.</summary>
    public RestoreResultKind ResultKind { get; }

    /// <summary>Gets a value indicating whether the restored file was written.</summary>
    public bool IsRestored => ResultKind == RestoreResultKind.Restored;

    /// <summary>Gets a value indicating whether the row has a message instead of a restored file.</summary>
    public bool HasStatus => StatusText.Length > 0;

    /// <summary>Gets a value indicating whether the file failed (an error, not just nothing to do).</summary>
    public bool IsFailed => ResultKind == RestoreResultKind.Failed;

    /// <summary>Gets the message of a file that was not restored; empty for a restored file.</summary>
    public string StatusText { get; }

    /// <summary>Gets how many codes were replaced in the file.</summary>
    public int RestoredCount { get; }

    /// <summary>Gets how many bent codes were decided on the review (accepted or skipped).</summary>
    public int ReviewCount { get; }

    /// <summary>Gets the number of replaced codes, formatted for the table.</summary>
    public string RestoredCountText => IsRestored ? FileSizeFormatter.FormatCount(RestoredCount) : "-";

    /// <summary>Gets the number of reviewed codes, formatted for the table.</summary>
    public string ReviewCountText => IsRestored || ResultKind == RestoreResultKind.Nothing ? FileSizeFormatter.FormatCount(ReviewCount) : "-";
}
