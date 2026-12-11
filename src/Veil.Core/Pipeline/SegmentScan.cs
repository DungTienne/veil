using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The result of scanning one segment.</summary>
/// <param name="Findings">Findings to redact, without overlaps, sorted by <see cref="Finding.Start"/>.</param>
/// <param name="Allowed">Findings that are on the allowlist and are left as they are, sorted by <see cref="Finding.Start"/>.</param>
public sealed record SegmentScan(IReadOnlyList<Finding> Findings, IReadOnlyList<Finding> Allowed)
{
    /// <summary>A scan that found nothing.</summary>
    public static SegmentScan Empty { get; } = new([], []);
}
