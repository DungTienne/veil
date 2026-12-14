using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>What an export has to do: the scan, the files with their approved findings, and the options.</summary>
/// <param name="Job">The scan the findings come from; its profile chooses the redaction method of every finding.</param>
/// <param name="Items">
/// The files to export in file order, which is also the order of the pseudonym numbering (ADR-007). Build it from
/// <see cref="ScanJob.Files"/> in their order. Files that were not scanned are reported as skipped.
/// </param>
/// <param name="Options">How the new files are named, written, cleaned and checked.</param>
/// <param name="Overrides">
/// Redaction options chosen by the user for single values in the review screen, by <see cref="ValueGroupKey"/>. Every
/// approved finding of such a value is redacted with these options instead of the ones of its rule. Null (or a value
/// that is not in the table) means the rule decides. A label that the options leave out falls back to the label of the
/// rule of the finding, then to the default label of its kind.
/// </param>
public sealed record ExportRequest(
    ScanJob Job,
    IReadOnlyList<FileExportItem> Items,
    ExportOptions Options,
    IReadOnlyDictionary<ValueGroupKey, RedactionOptions>? Overrides = null)
{
    // Overrides the synthesized printing: the job and the items hold findings and allowlist values.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Job = ").Append(Job)
            .Append(", Items = ").Append(Items.Count)
            .Append(", Options = ").Append(Options)
            .Append(", Overrides = ").Append(Overrides?.Count ?? 0);
        return true;
    }
}
