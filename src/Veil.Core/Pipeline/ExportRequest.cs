using System.Text;

namespace Veil.Core.Pipeline;

/// <summary>What an export has to do: the scan, the files with their approved findings, and the options.</summary>
/// <param name="Job">The scan the findings come from; its profile chooses the redaction method of every finding.</param>
/// <param name="Items">
/// The files to export in file order, which is also the order of the pseudonym numbering (ADR-007). Build it from
/// <see cref="ScanJob.Files"/> in their order. Files that were not scanned are reported as skipped.
/// </param>
/// <param name="Options">How the new files are named, written, cleaned and checked.</param>
public sealed record ExportRequest(ScanJob Job, IReadOnlyList<FileExportItem> Items, ExportOptions Options)
{
    // Overrides the synthesized printing: the job and the items hold findings and allowlist values.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Job = ").Append(Job)
            .Append(", Items = ").Append(Items.Count)
            .Append(", Options = ").Append(Options);
        return true;
    }
}
