using System.Text;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of scanning one file of a batch.</summary>
/// <param name="Path">
/// Full path of the file as it was given (made absolute when possible). Always set, also when no
/// <see cref="Source"/> could be made for it.
/// </param>
/// <param name="Source">
/// The source to hand to the handlers, or null when the file type is not supported (such a file is
/// <see cref="FileScanState.Failed"/> with <see cref="FileErrorCode.UnsupportedFormat"/>).
/// </param>
/// <param name="Stamp">Write time and size read just before scanning, or null when the file was never reached or does not exist.</param>
/// <param name="Status">Final state: <see cref="FileScanState.Scanned"/>, <see cref="FileScanState.Failed"/> or <see cref="FileScanState.Cancelled"/>.</param>
/// <param name="Error">Why the file failed or was cancelled; null for a scanned file.</param>
/// <param name="Findings">
/// Findings to redact, in a fixed order: sheet index, then the order the handler produced the segments in, then
/// <see cref="Finding.Start"/>. The same file and profile always give the same list. Empty unless scanned.
/// </param>
/// <param name="AllowedCount">How many findings were left alone because they are on the allowlist.</param>
/// <param name="Sheets">
/// Sheet names of a workbook in sheet order; empty for other files. For an .xls file only the sheets that have text are
/// listed (the file is read as a converted copy that has no separate sheet list).
/// </param>
/// <param name="SheetsWithoutHeader">
/// Sheets that have cell text but no column header could be found for any of it. Only filled when the profile has an
/// enabled column or row condition rule (those rules need a header); empty otherwise.
/// </param>
/// <param name="XlsLost">For an .xls file: what the .xlsx copy will lose. Null for other files, or when the file failed.</param>
/// <param name="CountsByKind">Number of <see cref="Findings"/> by kind; kinds without a finding are absent.</param>
/// <param name="Duration">How long the file took.</param>
public sealed record FileScanResult(
    string Path,
    DocumentSource? Source,
    FileStamp? Stamp,
    FileScanState Status,
    FileErrorCode? Error,
    IReadOnlyList<Finding> Findings,
    int AllowedCount,
    IReadOnlyList<string> Sheets,
    IReadOnlyList<string> SheetsWithoutHeader,
    XlsLostContent? XlsLost,
    IReadOnlyDictionary<FindingKind, int> CountsByKind,
    TimeSpan Duration)
{
    // Overrides the synthesized printing so that no finding value or text leaks through logs or debugger output.
    // The path and the sheet names are allowed in logs (conventions section 4), so the path is printed.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Path = ").Append(Path)
            .Append(", Status = ").Append(Status)
            .Append(", Error = ").Append(Error)
            .Append(", Findings = ").Append(Findings.Count)
            .Append(", AllowedCount = ").Append(AllowedCount)
            .Append(", Sheets = ").Append(Sheets.Count)
            .Append(", SheetsWithoutHeader = ").Append(SheetsWithoutHeader.Count)
            .Append(", Duration = ").Append(Duration);
        return true;
    }
}
