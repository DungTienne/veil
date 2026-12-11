using System.Text;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Pipeline;

namespace Veil.Core.Model;

/// <summary>One file of the batch report. It never holds a value that was found in a document.</summary>
/// <param name="SourcePath">Full path of the source file.</param>
/// <param name="OutputPath">Full path of the new file; null unless the file was exported.</param>
/// <param name="Type">The type of the source file, or null when it is not a supported type.</param>
/// <param name="ConvertedFromXls">True when the source is an .xls file and the new file is an .xlsx copy of it.</param>
/// <param name="Status">How the export of the file ended.</param>
/// <param name="Error">Why the file was not exported; null for an exported file.</param>
/// <param name="ReplacementsByKind">Number of replacements by kind; kinds without a replacement are absent.</param>
/// <param name="ReplacementCount">Number of replacements made.</param>
/// <param name="SkippedCount">Number of findings the user did not approve, left in the file as they were.</param>
/// <param name="AllowedCount">Number of findings left alone because they are on the allowlist.</param>
/// <param name="VerificationStatus">The result of scanning the new file again.</param>
/// <param name="RemainingCount">How many sensitive values the check still found in the new file.</param>
/// <param name="SkippedFound">How many values the user chose to keep were found in the new file by the check (not a warning).</param>
/// <param name="Metadata">What was removed from the new file; null unless exported.</param>
/// <param name="OutputSize">Size of the new file in bytes; null unless exported.</param>
/// <param name="Warnings">Things the user should know about this file.</param>
public sealed record FileReport(
    string SourcePath,
    string? OutputPath,
    DocumentType? Type,
    bool ConvertedFromXls,
    FileExportStatus Status,
    FileErrorCode? Error,
    IReadOnlyDictionary<FindingKind, int> ReplacementsByKind,
    int ReplacementCount,
    int SkippedCount,
    int AllowedCount,
    VerificationStatus VerificationStatus,
    int RemainingCount,
    int SkippedFound,
    MetadataReport? Metadata,
    long? OutputSize,
    IReadOnlyList<ReportWarning> Warnings)
{
    // Overrides the synthesized printing: it would print the type name of the collections, which tells nothing.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("SourcePath = ").Append(SourcePath)
            .Append(", OutputPath = ").Append(OutputPath)
            .Append(", Status = ").Append(Status)
            .Append(", Error = ").Append(Error)
            .Append(", ReplacementCount = ").Append(ReplacementCount)
            .Append(", SkippedCount = ").Append(SkippedCount)
            .Append(", VerificationStatus = ").Append(VerificationStatus)
            .Append(", RemainingCount = ").Append(RemainingCount)
            .Append(", Warnings = ").Append(Warnings.Count);
        return true;
    }
}
