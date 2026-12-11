using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>One file of an export: its scan result and the findings the user approved for it.</summary>
/// <param name="File">The scan result of the file.</param>
/// <param name="Approved">
/// The findings to replace, taken from <see cref="FileScanResult.Findings"/>. A finding is matched by its location, start
/// and length, so a copy of a finding counts as the same one; the order of this list does not matter. Every other finding
/// of the file is "skipped" (left in the file on purpose).
/// </param>
public sealed record FileExportItem(FileScanResult File, IReadOnlyList<Finding> Approved)
{
    // Overrides the synthesized printing so that no finding value leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("File = ").Append(File)
            .Append(", Approved = ").Append(Approved.Count);
        return true;
    }
}
