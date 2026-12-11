using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Finds sensitive data in a text segment.</summary>
public interface IDetector
{
    /// <summary>Scans one segment.</summary>
    /// <param name="segment">The segment to scan.</param>
    /// <returns>The findings in the segment; empty when nothing is found.</returns>
    IEnumerable<Finding> Detect(TextSegment segment);
}
