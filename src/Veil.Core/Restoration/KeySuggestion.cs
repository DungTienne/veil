namespace Veil.Core.Restoration;

/// <summary>How well a key fits the files: "contains <paramref name="MatchedCount"/> of the <paramref name="TotalCount"/> codes found".</summary>
/// <param name="KeyId">The id of the key.</param>
/// <param name="MatchedCount">How many of the different codes found in the files are pseudonyms of the key.</param>
/// <param name="TotalCount">How many different codes of the exact shape <c>[LABEL_n]</c> the files have (the same for every key).</param>
public readonly record struct KeySuggestion(Guid KeyId, int MatchedCount, int TotalCount);
