using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Veil.Core.Detection;

namespace Veil.Core.Restoration;

/// <summary>
/// Finds the pseudonyms of a <see cref="PseudonymLookup"/> in a text, also when an AI bent them a little
/// (<c>SDT_001</c>, <c>[sđt-1]</c>, <c>[ SĐT_001 ]</c>). Only the labels of the lookup are searched, so a word that merely looks like
/// a code is left alone.
/// <para>
/// A code is anchored on its number: the matcher looks for runs of digits, then walks back over the separator and the label.
/// Text without digits costs one vectorized scan; a run of digits that is not preceded by a separator costs one comparison.
/// The matcher is immutable and thread-safe.
/// </para>
/// </summary>
public sealed class TokenMatcher
{
    // The separator between label and number (and between the words of a label) may be this many characters long.
    private const int MaxSeparatorRun = 4;

    // Blanks allowed between a bracket and the code inside it.
    private const int MaxBlanksInsideBrackets = 2;

    // How far to look for the bracket a lone bracket would belong to.
    private const int BalanceScanLimit = 400;

    private readonly Dictionary<long, int> _edges = [];
    private readonly List<LabelGroup> _groups = [];
    private readonly List<int> _terminal = [-1];
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _knownLabels;

    /// <summary>Creates a matcher for the pseudonyms of a lookup.</summary>
    /// <param name="lookup">The pseudonyms to search for.</param>
    public TokenMatcher(PseudonymLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        Lookup = lookup;

        var knownLabels = new HashSet<string>(StringComparer.Ordinal);
        var groupsByLabel = new Dictionary<string, LabelGroup>(StringComparer.Ordinal);
        foreach (string pseudonym in lookup.Pseudonyms)
        {
            if (!TryParsePseudonym(pseudonym, out string label, out string number))
            {
                continue;
            }

            string canonical = Canonicalize(label);
            if (canonical.Length == 0)
            {
                continue;
            }

            knownLabels.Add(label);
            if (!groupsByLabel.TryGetValue(canonical, out LabelGroup? group))
            {
                group = new LabelGroup();
                groupsByLabel[canonical] = group;
                _groups.Add(group);
                Insert(canonical, _groups.Count - 1);
            }

            // Two pseudonyms with the same number once the zeros are dropped cannot be told apart: neither is fuzzy-matched,
            // only an exact spelling of one of them is found.
            if (group.Numbers.TryGetValue(number, out string[]? same))
            {
                group.Numbers[number] = [.. same, pseudonym];
            }
            else
            {
                group.Numbers[number] = [pseudonym];
            }
        }

        _knownLabels = knownLabels.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (LabelGroup group in _groups)
        {
            group.Freeze();
        }
    }

    /// <summary>Gets the lookup this matcher searches for.</summary>
    public PseudonymLookup Lookup { get; }

    /// <summary>Walks over the codes of a text, left to right, without allocating.</summary>
    /// <param name="text">The text to search.</param>
    /// <returns>
    /// An enumerator of non-overlapping matches in text order. One run of digits gives at most one match, and a code that is
    /// exactly a pseudonym is always reported as <see cref="TokenMatchKind.Exact"/>, never as a fuzzy one.
    /// </returns>
    public TokenMatchEnumerator EnumerateMatches(ReadOnlySpan<char> text) => new(this, text);

    /// <summary>Finds every code of a text.</summary>
    /// <param name="text">The text to search.</param>
    /// <returns>The matches in text order; empty when there are none.</returns>
    public IReadOnlyList<TokenMatch> Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<TokenMatch>? matches = null;
        foreach (TokenMatch match in EnumerateMatches(text))
        {
            (matches ??= []).Add(match);
        }

        return matches ?? (IReadOnlyList<TokenMatch>)[];
    }

    // True when no label of the lookup can be searched.
    internal bool IsEmpty => _groups.Count == 0;

    // Tries to read a code whose number is text[digitStart..digitEnd]. Matches must start at or after minStart.
    internal bool TryMatchAt(ReadOnlySpan<char> text, int digitStart, int digitEnd, int minStart, out TokenMatch match)
    {
        match = default;

        // The separator between label and number: at least one character.
        int i = digitStart - 1;
        int separatorLength = 0;
        while (i >= 0 && IsSeparator(text[i]))
        {
            i--;
            if (++separatorLength > MaxSeparatorRun)
            {
                return false;
            }
        }

        if (separatorLength == 0)
        {
            return false;
        }

        // Walk back over the label through the trie of reversed labels. A label may be followed (towards the left) by a longer
        // one that also fits, so keep the longest one that stands on its own.
        int node = 0;
        int labelStart = -1;
        int bracketIndex = -1;
        int groupIndex = -1;
        while (i >= 0)
        {
            char step;
            if (IsSeparator(text[i]))
            {
                int run = 0;
                while (i >= 0 && IsSeparator(text[i]))
                {
                    i--;
                    run++;
                }

                if (run > MaxSeparatorRun)
                {
                    break;
                }

                step = '_';
            }
            else
            {
                char ch = text[i--];
                if (!TryFoldChar(ch, out step))
                {
                    continue;
                }
            }

            if (!_edges.TryGetValue(EdgeKey(node, step), out node))
            {
                break;
            }

            int terminalGroup = _terminal[node];
            if (terminalGroup < 0)
            {
                continue;
            }

            int start = i + 1;
            int bracket = FindOpenBracket(text, start);
            if ((bracket >= 0 || start == 0 || !IsWordChar(text[start - 1])) && (bracket >= 0 ? bracket : start) >= minStart)
            {
                labelStart = start;
                bracketIndex = bracket;
                groupIndex = terminalGroup;
            }
        }

        if (groupIndex < 0)
        {
            return false;
        }

        // Never inside a longer word or number: "SDT_0012x" is not a code.
        if (digitEnd < text.Length && IsWordChar(text[digitEnd]))
        {
            return false;
        }

        int closeIndex = FindCloseBracket(text, digitEnd);
        ReadOnlySpan<char> number = TrimZeros(text[digitStart..digitEnd]);
        LabelGroup group = _groups[groupIndex];
        if (!group.TryGetPseudonyms(number, out string[]? candidates))
        {
            // The label is known but not the number. Only the exact shape [LABEL_n] counts as a stray code.
            return TryMatchUnknown(text, labelStart, bracketIndex, digitStart, digitEnd, closeIndex, separatorLength, out match);
        }

        string? pseudonym = null;
        if (candidates.Length == 1)
        {
            pseudonym = candidates[0];
        }
        else
        {
            // Ambiguous number: only a code written exactly like one of the candidates is taken.
            if (bracketIndex < 0 || closeIndex < 0)
            {
                return false;
            }

            ReadOnlySpan<char> written = text[bracketIndex..(closeIndex + 1)];
            foreach (string candidate in candidates)
            {
                if (written.SequenceEqual(candidate))
                {
                    pseudonym = candidate;
                    break;
                }
            }

            if (pseudonym is null)
            {
                return false;
            }
        }

        // A bracket is part of the code when both sides have one. A lone one is taken only when no other bracket of the text claims it.
        bool takeOpen = bracketIndex >= 0;
        bool takeClose = closeIndex >= 0;
        if (takeOpen && !takeClose && HasUnmatchedCloseAfter(text, digitEnd))
        {
            takeOpen = false;
        }
        else if (takeClose && !takeOpen && HasUnmatchedOpenBefore(text, labelStart))
        {
            takeClose = false;
        }

        int from = takeOpen ? bracketIndex : labelStart;
        int to = takeClose ? closeIndex + 1 : digitEnd;
        TokenMatchKind kind = text[from..to].SequenceEqual(pseudonym) ? TokenMatchKind.Exact : TokenMatchKind.Fuzzy;
        match = new TokenMatch(from, to - from, pseudonym, kind);
        return true;
    }

    private bool TryMatchUnknown(
        ReadOnlySpan<char> text,
        int labelStart,
        int bracketIndex,
        int digitStart,
        int digitEnd,
        int closeIndex,
        int separatorLength,
        out TokenMatch match)
    {
        match = default;
        if (bracketIndex != labelStart - 1 || closeIndex != digitEnd || separatorLength != 1 || text[digitStart - 1] != '_')
        {
            return false;
        }

        if (!_knownLabels.Contains(text[labelStart..(digitStart - 1)]))
        {
            return false;
        }

        match = new TokenMatch(bracketIndex, closeIndex + 1 - bracketIndex, null, TokenMatchKind.Unknown);
        return true;
    }

    // Index of the '[' right before a label (blanks allowed in between), or -1.
    private static int FindOpenBracket(ReadOnlySpan<char> text, int labelStart)
    {
        int j = labelStart - 1;
        int blanks = 0;
        while (j >= 0 && blanks < MaxBlanksInsideBrackets && IsBlank(text[j]))
        {
            j--;
            blanks++;
        }

        return j >= 0 && text[j] == '[' ? j : -1;
    }

    // Index of the ']' right after a number (blanks allowed in between), or -1.
    private static int FindCloseBracket(ReadOnlySpan<char> text, int numberEnd)
    {
        int k = numberEnd;
        int blanks = 0;
        while (k < text.Length && blanks < MaxBlanksInsideBrackets && IsBlank(text[k]))
        {
            k++;
            blanks++;
        }

        return k < text.Length && text[k] == ']' ? k : -1;
    }

    // A ']' further on the line closes a '[' that is before it; that '[' is not ours when it is before the code.
    private static bool HasUnmatchedCloseAfter(ReadOnlySpan<char> text, int from)
    {
        int depth = 0;
        int end = Math.Min(text.Length, from + BalanceScanLimit);
        for (int i = from; i < end && !IsLineBreak(text[i]); i++)
        {
            if (text[i] == '[')
            {
                depth++;
            }
            else if (text[i] == ']')
            {
                if (depth == 0)
                {
                    return true;
                }

                depth--;
            }
        }

        return false;
    }

    // A '[' earlier on the line that nothing closes before the code; a lone ']' after the code then belongs to it.
    private static bool HasUnmatchedOpenBefore(ReadOnlySpan<char> text, int before)
    {
        int depth = 0;
        int end = Math.Max(0, before - BalanceScanLimit);
        for (int i = before - 1; i >= end && !IsLineBreak(text[i]); i--)
        {
            if (text[i] == ']')
            {
                depth++;
            }
            else if (text[i] == '[')
            {
                if (depth == 0)
                {
                    return true;
                }

                depth--;
            }
        }

        return false;
    }

    // Splits "[LABEL_001]" into the label and the number without leading zeros. False when it does not have that shape.
    private static bool TryParsePseudonym(string pseudonym, out string label, out string number)
    {
        label = string.Empty;
        number = string.Empty;
        if (pseudonym.Length < 5 || pseudonym[0] != '[' || pseudonym[^1] != ']')
        {
            return false;
        }

        int underscore = pseudonym.LastIndexOf('_');
        if (underscore < 2 || underscore >= pseudonym.Length - 2)
        {
            return false;
        }

        ReadOnlySpan<char> digits = pseudonym.AsSpan(underscore + 1, pseudonym.Length - underscore - 2);
        foreach (char ch in digits)
        {
            if (!char.IsAsciiDigit(ch))
            {
                return false;
            }
        }

        label = pseudonym[1..underscore];
        number = new string(TrimZeros(digits));
        return true;
    }

    // Drops the leading zeros of a run of digits but keeps at least one digit.
    private static ReadOnlySpan<char> TrimZeros(ReadOnlySpan<char> digits)
    {
        int skip = 0;
        while (skip < digits.Length - 1 && digits[skip] == '0')
        {
            skip++;
        }

        return digits[skip..];
    }

    // The text a label is compared by: folded, and every run of separators (_ - blank) is one '_'.
    private static string Canonicalize(string label)
    {
        var builder = new StringBuilder(label.Length);
        bool pendingSeparator = false;
        foreach (char ch in label)
        {
            if (IsSeparator(ch))
            {
                pendingSeparator = true;
                continue;
            }

            if (!TryFoldChar(ch, out char folded))
            {
                continue;
            }

            if (pendingSeparator && builder.Length > 0)
            {
                builder.Append('_');
            }

            pendingSeparator = false;
            builder.Append(folded);
        }

        return builder.ToString();
    }

    // Adds the label to the trie, last character first, because the matcher walks from the number back to the label.
    private void Insert(string canonicalLabel, int groupIndex)
    {
        int node = 0;
        for (int i = canonicalLabel.Length - 1; i >= 0; i--)
        {
            long key = EdgeKey(node, canonicalLabel[i]);
            if (!_edges.TryGetValue(key, out int next))
            {
                next = _terminal.Count;
                _terminal.Add(-1);
                _edges[key] = next;
            }

            node = next;
        }

        _terminal[node] = groupIndex;
    }

    private static long EdgeKey(int node, char ch) => ((long)node << 16) | ch;

    // One char folded like TextNormalizer.Fold: lower case, no diacritics, đ as d. False when the char only adds a loose diacritic.
    private static bool TryFoldChar(char ch, out char folded)
    {
        if (ch < '\u0080')
        {
            folded = char.IsAsciiLetterUpper(ch) ? (char)(ch | 0x20) : ch;
            return true;
        }

        Span<char> buffer = stackalloc char[1];
        if (TextNormalizer.TryFold(new ReadOnlySpan<char>(in ch), buffer, out int length))
        {
            folded = length == 0 ? default : buffer[0];
            return length > 0;
        }

        folded = char.ToLowerInvariant(ch);
        return true;
    }

    private static bool IsBlank(char ch) => ch is ' ' or '\t' or '\u00A0';

    private static bool IsSeparator(char ch) => ch is ' ' or '\t' or '\u00A0' or '_' or '-';

    private static bool IsLineBreak(char ch) => ch is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';

    // A character a longer word or number could be made of (a combining mark belongs to the letter before it).
    private static bool IsWordChar(char ch) =>
        char.IsLetterOrDigit(ch) || ch == '_' || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark;

    // The numbers of one label, by value (zeros dropped), each with the pseudonyms that have it. More than one means ambiguous.
    private sealed class LabelGroup
    {
        private Dictionary<string, string[]>.AlternateLookup<ReadOnlySpan<char>> _lookup;

        public Dictionary<string, string[]> Numbers { get; } = new(StringComparer.Ordinal);

        public void Freeze() => _lookup = Numbers.GetAlternateLookup<ReadOnlySpan<char>>();

        public bool TryGetPseudonyms(ReadOnlySpan<char> number, [NotNullWhen(true)] out string[]? pseudonyms) =>
            _lookup.TryGetValue(number, out pseudonyms);
    }
}
