using System.Text;

namespace Veil.Core.Model;

/// <summary>
/// The report of one batch: what was found, replaced and removed, per file and per place. No field holds a value that was
/// found in a document or a replacement, so the report can be saved and shared. Paths, sheet names, rule ids, counts and
/// codes are allowed (the same as in the log).
/// </summary>
/// <param name="CreatedAt">When the report was made.</param>
/// <param name="ProfileName">Name of the profile the files were scanned with.</param>
/// <param name="Duration">How long the scan and the export took together.</param>
/// <param name="FileCount">Number of files of the batch.</param>
/// <param name="ExportedCount">Number of files that were exported.</param>
/// <param name="FailedCount">Number of files that were not exported for an error, including files whose scan failed.</param>
/// <param name="CancelledCount">Number of files that were not exported because the export was cancelled.</param>
/// <param name="CountsByKind">Number of replacements in the exported files, by kind; kinds without a replacement are absent.</param>
/// <param name="DistinctValuesByKind">Number of different values replaced, by kind; kinds without a replacement are absent.</param>
/// <param name="TotalDistinctValues">Number of different values replaced, over all kinds.</param>
/// <param name="TotalReplacements">Number of replacements in the exported files.</param>
/// <param name="MetadataRemovedTotal">Number of hidden items removed from the exported files (author, comments, dates and the like).</param>
/// <param name="Files">One entry per file of the batch, in the order of the batch.</param>
/// <param name="Warnings">Warnings about the whole job: invalid rules and rules that ran out of time.</param>
/// <param name="Locations">One entry per replacement of an exported file, in the order of the files and then of the scan.</param>
public sealed record JobReport(
    DateTimeOffset CreatedAt,
    string ProfileName,
    TimeSpan Duration,
    int FileCount,
    int ExportedCount,
    int FailedCount,
    int CancelledCount,
    IReadOnlyDictionary<FindingKind, int> CountsByKind,
    IReadOnlyDictionary<FindingKind, int> DistinctValuesByKind,
    int TotalDistinctValues,
    int TotalReplacements,
    int MetadataRemovedTotal,
    IReadOnlyList<FileReport> Files,
    IReadOnlyList<ReportWarning> Warnings,
    IReadOnlyList<ReportLocation> Locations)
{
    // Overrides the synthesized printing: the lists would print as type names, and the locations number in the thousands.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("CreatedAt = ").Append(CreatedAt)
            .Append(", ProfileName = ").Append(ProfileName)
            .Append(", Duration = ").Append(Duration)
            .Append(", FileCount = ").Append(FileCount)
            .Append(", ExportedCount = ").Append(ExportedCount)
            .Append(", FailedCount = ").Append(FailedCount)
            .Append(", CancelledCount = ").Append(CancelledCount)
            .Append(", TotalDistinctValues = ").Append(TotalDistinctValues)
            .Append(", TotalReplacements = ").Append(TotalReplacements)
            .Append(", MetadataRemovedTotal = ").Append(MetadataRemovedTotal)
            .Append(", Warnings = ").Append(Warnings.Count)
            .Append(", Locations = ").Append(Locations.Count);
        return true;
    }
}
