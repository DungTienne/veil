using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of exporting a batch.</summary>
/// <param name="Files">One result per item of the request, in the order of the items.</param>
/// <param name="DistinctValuesByKind">
/// How many different values were replaced, by kind, over the files that were exported. Values count as the same when they
/// have the same normalized form (<c>0912 345 678</c> and <c>+84912345678</c> are one value). Kinds without a replacement are absent.
/// </param>
/// <param name="TotalReplacements">Number of replacements made in all exported files.</param>
/// <param name="Duration">How long the whole export took.</param>
public sealed record ExportResult(
    IReadOnlyList<FileExportResult> Files,
    IReadOnlyDictionary<FindingKind, int> DistinctValuesByKind,
    int TotalReplacements,
    TimeSpan Duration)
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
