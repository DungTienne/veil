namespace Veil.Core.Restoration;

/// <summary>How a code found in a text relates to the pseudonyms of a lookup.</summary>
public enum TokenMatchKind
{
    /// <summary>The text is exactly a pseudonym of the lookup; it is restored automatically.</summary>
    Exact,

    /// <summary>The text is a light distortion of exactly one pseudonym (missing bracket, other case, no diacritics...); needs a manual review.</summary>
    Fuzzy,

    /// <summary>The text has the shape <c>[LABEL_n]</c> with a label of the lookup but a number the lookup does not have.</summary>
    Unknown,
}
