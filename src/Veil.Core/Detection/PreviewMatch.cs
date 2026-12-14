namespace Veil.Core.Detection;

/// <summary>A span of the previewed text that a rule matched. Holds offsets only, never the text itself.</summary>
/// <param name="Start">Zero-based offset of the match in the whole text that was previewed.</param>
/// <param name="Length">Length of the match in characters.</param>
public sealed record PreviewMatch(int Start, int Length);
