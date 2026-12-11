using System.Text;
using System.Text.RegularExpressions;

namespace Veil.Core.Detection;

/// <summary>
/// Finds any of a set of literals (keywords or labels) in composed text with one regex per boundary kind.
/// Built once per rule; the regex instances are thread-safe.
/// </summary>
internal sealed class LiteralSetRegex
{
    // A letter, digit or loose diacritic. A literal edge that is a letter or digit must not touch one of these.
    private const string WordChar = @"[\p{L}\p{N}\p{M}]";

    private readonly Regex[] _regexes;

    /// <summary>Creates the matcher.</summary>
    /// <param name="literals">Literals cleaned by <see cref="Clean"/>; must not be empty.</param>
    /// <param name="ignoreCase">Whether letter case is ignored.</param>
    /// <param name="wholeWord">Whether a literal edge that is a letter or digit must sit on a word boundary.</param>
    public LiteralSetRegex(IReadOnlyList<string> literals, bool ignoreCase, bool wholeWord)
    {
        RegexOptions options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        if (ignoreCase)
        {
            options |= RegexOptions.IgnoreCase;
        }

        // Group 0..3 by (needs leading boundary, needs trailing boundary). Lookarounds shared by a whole group keep
        // the alternation of plain literals optimizable, which matters for lists of thousands of keywords.
        var groups = new StringBuilder?[4];
        foreach (string literal in literals)
        {
            int group = wholeWord ? (IsWordEdge(literal[0]) ? 1 : 0) | (IsWordEdge(literal[^1]) ? 2 : 0) : 0;
            StringBuilder builder = groups[group] ??= new StringBuilder();
            if (builder.Length > 0)
            {
                builder.Append('|');
            }

            AppendLiteral(builder, literal);
        }

        var regexes = new List<Regex>(4);
        for (int group = 0; group < groups.Length; group++)
        {
            if (groups[group] is not { } alternation)
            {
                continue;
            }

            string lead = (group & 1) != 0 ? $"(?<!{WordChar})" : string.Empty;
            string trail = (group & 2) != 0 ? $"(?!{WordChar})" : string.Empty;
            regexes.Add(new Regex($"{lead}(?:{alternation}){trail}", options));
        }

        _regexes = [.. regexes];
    }

    /// <summary>
    /// Normalizes rule literals: composes them (NFC), trims, joins inner whitespace to single spaces, optionally
    /// strips a trailing colon, drops blanks and duplicates, and orders longest first so that a longer literal wins
    /// over a shorter one that starts at the same place.
    /// </summary>
    /// <param name="values">The literals as entered.</param>
    /// <param name="stripTrailingColon">Whether a trailing <c>:</c> (as in a label "Tên:") is removed.</param>
    /// <param name="ignoreCase">Whether duplicates are detected ignoring case.</param>
    /// <returns>The cleaned literals; empty when none is left.</returns>
    public static List<string> Clean(IEnumerable<string?>? values, bool stripTrailingColon, bool ignoreCase)
    {
        var result = new List<string>();
        if (values is null)
        {
            return result;
        }

        var seen = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (string? value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            string[] words = ComposedText.ComposeLiteral(value).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string literal = string.Join(' ', words);
            if (stripTrailingColon)
            {
                literal = literal.TrimEnd(':', ' ');
            }

            if (literal.Length > 0 && seen.Add(literal))
            {
                result.Add(literal);
            }
        }

        result.Sort(static (left, right) => left.Length != right.Length
            ? right.Length.CompareTo(left.Length)
            : string.CompareOrdinal(left, right));
        return result;
    }

    /// <summary>Tells whether any literal occurs in a text.</summary>
    /// <param name="text">The composed text.</param>
    public bool IsMatch(string text)
    {
        foreach (Regex regex in _regexes)
        {
            if (regex.IsMatch(text))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the non-overlapping matches in a text, earliest first and longest first among equal starts.</summary>
    /// <param name="text">The composed text.</param>
    /// <returns>The matches, or null when there is none.</returns>
    public List<(int Start, int Length)>? FindMatches(string text)
    {
        List<(int Start, int Length)>? matches = null;
        foreach (Regex regex in _regexes)
        {
            foreach (ValueMatch match in regex.EnumerateMatches(text))
            {
                (matches ??= []).Add((match.Index, match.Length));
            }
        }

        if (matches is null || _regexes.Length == 1)
        {
            return matches;
        }

        // Several regexes ran independently, so their matches may overlap: keep the earliest, then the longest.
        matches.Sort(static (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : right.Length.CompareTo(left.Length));
        int kept = 0;
        int lastEnd = 0;
        for (int i = 0; i < matches.Count; i++)
        {
            (int start, int length) = matches[i];
            if (start >= lastEnd)
            {
                matches[kept++] = (start, length);
                lastEnd = start + length;
            }
        }

        matches.RemoveRange(kept, matches.Count - kept);
        return matches;
    }

    private static bool IsWordEdge(char ch) => char.IsLetterOrDigit(ch);

    private static void AppendLiteral(StringBuilder builder, string literal)
    {
        // Whitespace inside a literal matches any run of whitespace, including non-breaking spaces.
        string[] words = literal.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(@"\s+");
            }

            builder.Append(Regex.Escape(words[i]));
        }
    }
}
