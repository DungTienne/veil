namespace Veil.Core.Restoration;

/// <summary>Where a restored value stands in the restored text, so that the screen can highlight it.</summary>
/// <param name="Start">Offset of the value in the restored text.</param>
/// <param name="Length">Length of the value in the restored text.</param>
/// <param name="Pseudonym">The pseudonym that was replaced, with brackets.</param>
/// <param name="Kind">Whether the code was written exactly or was a distortion the user accepted.</param>
public readonly record struct RestoredSpan(int Start, int Length, string Pseudonym, TokenMatchKind Kind);
