using System.Collections.Frozen;
using System.Text;
using Veil.Core.Pipeline;

namespace Veil.Core.Restoration;

/// <summary>
/// Puts the original values back into a text in place of its pseudonyms (F19 and the text tab of the Restore screen).
/// An exact code is restored at once; a code the AI bent is only restored when the caller accepts it, so the screen can run
/// once, show <see cref="TextRestoreResult.Pending"/>, and run again with the user's choice. Line breaks are never touched.
/// The restorer is immutable and thread-safe.
/// </summary>
public sealed class TextRestorer
{
    private readonly TokenMatcher _matcher;

    /// <summary>Creates a restorer for the pseudonyms of a lookup.</summary>
    /// <param name="lookup">The pseudonyms and the values they stand for.</param>
    public TextRestorer(PseudonymLookup lookup)
        : this(new TokenMatcher(lookup))
    {
    }

    /// <summary>Creates a restorer that shares a matcher, so that a batch builds the label index once.</summary>
    /// <param name="matcher">The matcher over the lookup to restore from.</param>
    public TextRestorer(TokenMatcher matcher)
    {
        ArgumentNullException.ThrowIfNull(matcher);
        _matcher = matcher;
    }

    /// <summary>Restores the codes of a text.</summary>
    /// <param name="text">The text, for example an answer pasted back from an AI.</param>
    /// <param name="accepted">The fuzzy matches to restore; none by default.</param>
    /// <returns>
    /// The restored text and what is left to decide. The text is the same instance when there is nothing to restore. A code is
    /// restored to the spelling the lookup remembers (the first spelling seen).
    /// </returns>
    public TextRestoreResult Restore(string text, FuzzyAcceptance accepted = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        StringBuilder? output = null;
        List<RestoredSpan>? restored = null;
        List<PendingFuzzyMatch>? pending = null;
        List<UnknownCode>? unknown = null;
        HashSet<string>? found = null;
        int copied = 0;
        int exactCount = 0;
        int fuzzyCount = 0;

        foreach (TokenMatch match in _matcher.EnumerateMatches(text))
        {
            if (match.Kind == TokenMatchKind.Unknown)
            {
                (unknown ??= []).Add(new UnknownCode(match.Start, text.Substring(match.Start, match.Length)));
                continue;
            }

            string pseudonym = match.Pseudonym!;
            (found ??= new HashSet<string>(StringComparer.Ordinal)).Add(pseudonym);
            if (match.Kind == TokenMatchKind.Fuzzy && !accepted.Accepts(match.Start))
            {
                (pending ??= []).Add(new PendingFuzzyMatch(
                    match.Start,
                    match.Length,
                    text.Substring(match.Start, match.Length),
                    pseudonym,
                    FindingContextBuilder.Create(text, match.Start, match.Length)));
                continue;
            }

            if (!_matcher.Lookup.TryGetEntry(pseudonym, out RecoveryEntry? entry))
            {
                continue;
            }

            output ??= new StringBuilder(text.Length);
            output.Append(text, copied, match.Start - copied);
            (restored ??= []).Add(new RestoredSpan(output.Length, entry.Original.Length, pseudonym, match.Kind));
            output.Append(entry.Original);
            copied = match.Start + match.Length;
            if (match.Kind == TokenMatchKind.Exact)
            {
                exactCount++;
            }
            else
            {
                fuzzyCount++;
            }
        }

        string restoredText = text;
        if (output is not null)
        {
            output.Append(text, copied, text.Length - copied);
            restoredText = output.ToString();
        }

        return new TextRestoreResult(
            restoredText,
            restored ?? (IReadOnlyList<RestoredSpan>)[],
            pending ?? (IReadOnlyList<PendingFuzzyMatch>)[],
            unknown ?? (IReadOnlyList<UnknownCode>)[],
            found is null ? FrozenSet<string>.Empty : found,
            exactCount,
            fuzzyCount);
    }
}
