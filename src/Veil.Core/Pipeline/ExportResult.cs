using System.Text;
using Veil.Core.Model;
using Veil.Core.Restoration;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of exporting a batch.</summary>
/// <param name="Files">One result per item of the request, in the order of the items.</param>
/// <param name="DistinctValuesByKind">
/// How many different values were replaced, by kind, over the files that were exported. Values count as the same when they
/// have the same normalized form (<c>0912 345 678</c> and <c>+84912345678</c> are one value). Kinds without a replacement are absent.
/// </param>
/// <param name="TotalReplacements">Number of replacements made in all exported files.</param>
/// <param name="Duration">How long the whole export took.</param>
/// <param name="RecoveryKey">
/// With <see cref="ExportOptions.EnableRecovery"/>: the table of the pseudonyms that were written into the exported files, to be
/// saved with a password by the caller. Null when recovery was not asked for, or when no exported file got a pseudonym.
/// </param>
public sealed record ExportResult(
    IReadOnlyList<FileExportResult> Files,
    IReadOnlyDictionary<FindingKind, int> DistinctValuesByKind,
    int TotalReplacements,
    TimeSpan Duration,
    RecoveryKey? RecoveryKey = null)
{
    // Overrides the synthesized printing: it would print the type name of the collections, which tells nothing.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Files = ").Append(Files.Count)
            .Append(", TotalReplacements = ").Append(TotalReplacements)
            .Append(", Duration = ").Append(Duration);
        return true;
    }
}
