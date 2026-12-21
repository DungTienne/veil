namespace Veil.Core.Restoration;

/// <summary>A code found in a text. It holds no original value.</summary>
/// <param name="Start">Offset of the first character of the code in the searched text; for a fuzzy match this includes the brackets that were taken.</param>
/// <param name="Length">Length of the code as written in the text.</param>
/// <param name="Pseudonym">The pseudonym of the lookup the code stands for (with brackets); null for <see cref="TokenMatchKind.Unknown"/>.</param>
/// <param name="Kind">How the text relates to the pseudonym.</param>
public readonly record struct TokenMatch(int Start, int Length, string? Pseudonym, TokenMatchKind Kind);
