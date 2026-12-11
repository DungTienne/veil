namespace Veil.Core.Model;

/// <summary>An approved replacement that a document handler applies to the output document.</summary>
/// <param name="Location">Where the segment to edit lives.</param>
/// <param name="Start">Zero-based start offset within the segment text.</param>
/// <param name="Length">Number of characters to replace.</param>
/// <param name="Replacement">The clean replacement text (already free of sensitive data).</param>
public sealed record TextEdit(Location Location, int Start, int Length, string Replacement);
