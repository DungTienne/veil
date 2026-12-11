using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Builds findings for user-defined rules, which are always <see cref="FindingKind.Custom"/> with High confidence.</summary>
internal static class CustomFinding
{
    /// <summary>Creates a finding from a span of the composed text; offsets and value refer to the original text.</summary>
    public static Finding Create(TextSegment segment, in ComposedText composed, int start, int length, string ruleId)
    {
        (int originalStart, int originalLength) = composed.MapSpan(start, length);
        return new Finding(
            segment.Location,
            originalStart,
            originalLength,
            FindingKind.Custom,
            segment.Text.Substring(originalStart, originalLength),
            Confidence.High,
            ruleId);
    }
}
