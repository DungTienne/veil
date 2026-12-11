namespace Veil.Core.Model;

/// <summary>A piece of document text handed to detectors.</summary>
/// <param name="Location">Where the text was read from.</param>
/// <param name="Text">The text to scan.</param>
/// <param name="Context">
/// Nearby text for keyword-aware detectors (for example a column header or the preceding paragraph), or null.
/// </param>
public sealed record TextSegment(Location Location, string Text, string? Context = null);
