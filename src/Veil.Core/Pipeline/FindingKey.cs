using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The identity of a finding inside its file: where it is. A copy of a finding has the same key.</summary>
/// <param name="Location">The segment the finding is in.</param>
/// <param name="Start">Start offset of the finding in the segment.</param>
/// <param name="Length">Length of the finding.</param>
internal readonly record struct FindingKey(Location Location, int Start, int Length)
{
    /// <summary>Gets the key of a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>Its place.</returns>
    public static FindingKey Of(Finding finding) => new(finding.Location, finding.Start, finding.Length);

    /// <summary>Gets the set of the keys of the approved findings of a file.</summary>
    /// <param name="approved">The approved findings; their order does not matter.</param>
    /// <returns>The distinct places of the findings.</returns>
    public static HashSet<FindingKey> SetOf(IReadOnlyList<Finding> approved)
    {
        var keys = new HashSet<FindingKey>(approved.Count);
        foreach (Finding finding in approved)
        {
            keys.Add(Of(finding));
        }

        return keys;
    }
}
