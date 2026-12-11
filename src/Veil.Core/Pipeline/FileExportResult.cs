using System.Text;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of exporting one file. It never holds a value that was found in a document, except <see cref="Verification"/> that keeps the findings that remain.</summary>
/// <param name="SourcePath">Full path of the source file.</param>
/// <param name="OutputPath">Full path of the new file; null unless <see cref="Status"/> is <see cref="FileExportStatus.Exported"/>.</param>
/// <param name="Type">The type of the source file, or null when it is not a supported type.</param>
/// <param name="Status">How the export of the file ended.</param>
/// <param name="Error">Why the file was not exported; null for an exported file.</param>
/// <param name="ReplacementsByKind">Number of replacements by kind; empty unless exported. Kinds without a replacement are absent.</param>
/// <param name="ReplacementCount">Number of replacements made; 0 unless exported.</param>
/// <param name="SkippedCount">Number of findings of the scan that the user did not approve and that were left in the file; 0 unless exported.</param>
/// <param name="Verification">The result of scanning the new file again (F20); <see cref="Verification.NotRun"/> unless exported with the check on.</param>
/// <param name="Metadata">What was removed from the new file (F10); null unless exported.</param>
/// <param name="DocxReport">What the Word handler did beyond the edits; null for other files.</param>
/// <param name="XlsxReport">What the Excel handler did beyond the edits; null for other files.</param>
/// <param name="XlsLost">What the .xlsx copy of an .xls file does not keep; null for other files.</param>
/// <param name="OutputSize">Size of the new file in bytes; null unless exported.</param>
/// <param name="Duration">How long the file took.</param>
public sealed record FileExportResult(
    string SourcePath,
    string? OutputPath,
    DocumentType? Type,
    FileExportStatus Status,
    FileErrorCode? Error,
    IReadOnlyDictionary<FindingKind, int> ReplacementsByKind,
    int ReplacementCount,
    int SkippedCount,
    Verification Verification,
    MetadataReport? Metadata,
    DocxApplyReport? DocxReport,
    XlsxApplyReport? XlsxReport,
    XlsLostContent? XlsLost,
    long? OutputSize,
    TimeSpan Duration)
{
    // Overrides the synthesized printing so that nothing but paths, codes and counts is printed. The paths are allowed in
    // logs (conventions section 4).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("SourcePath = ").Append(SourcePath)
            .Append(", OutputPath = ").Append(OutputPath)
            .Append(", Status = ").Append(Status)
            .Append(", Error = ").Append(Error)
            .Append(", ReplacementCount = ").Append(ReplacementCount)
            .Append(", SkippedCount = ").Append(SkippedCount)
            .Append(", Verification = ").Append(Verification)
            .Append(", OutputSize = ").Append(OutputSize)
            .Append(", Duration = ").Append(Duration);
        return true;
    }
}
