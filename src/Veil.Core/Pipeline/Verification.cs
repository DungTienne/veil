using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>What scanning an exported file again (F20) found.</summary>
/// <param name="Status">Whether the file is clean.</param>
/// <param name="Remaining">
/// Findings that are still in the file and were not skipped by the user. Kept in memory so the review screen can show
/// them; their location points at the final file. Empty unless <see cref="Status"/> is <see cref="VerificationStatus.Remaining"/>.
/// </param>
/// <param name="SkippedFound">
/// How many findings in the new file are values the user chose to keep (the same kind and value as a skipped finding of the
/// scan). They are not a warning.
/// </param>
public sealed record Verification(VerificationStatus Status, IReadOnlyList<Finding> Remaining, int SkippedFound)
{
    /// <summary>The result of a file that was not checked.</summary>
    public static Verification NotRun { get; } = new(VerificationStatus.NotRun, [], 0);

    // Overrides the synthesized printing so that no finding value leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Status = ").Append(Status)
            .Append(", Remaining = ").Append(Remaining.Count)
            .Append(", SkippedFound = ").Append(SkippedFound);
        return true;
    }
}
