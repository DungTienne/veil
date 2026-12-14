using System.Buffers;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>Cuts the short text before and after a finding out of its segment, for the review screen.</summary>
internal static class FindingContextBuilder
{
    // Characters kept on each side of the value. Wider windows make the review list hard to scan.
    internal const int WindowLength = 40;

    // Characters that must not reach the screen as they are: they would break a one-line context.
    private static readonly SearchValues<char> _breakChars = SearchValues.Create(['\r', '\n', '\t', '\v', '\f', '\u0085', '\u2028', '\u2029']);

    /// <summary>Builds the context of a span of a segment.</summary>
    /// <param name="text">The segment text.</param>
    /// <param name="start">Start of the finding in <paramref name="text"/>.</param>
    /// <param name="length">Length of the finding.</param>
    /// <returns>
    /// Up to <see cref="WindowLength"/> characters on each side. A cut that falls inside a word moves to the nearest word
    /// boundary inside the window when there is one. Line breaks and tabs become one space and the sides are trimmed.
    /// </returns>
    public static FindingContext Create(string text, int start, int length)
    {
        int matchStart = Math.Clamp(start, 0, text.Length);
        int matchEnd = Math.Clamp(start + length, matchStart, text.Length);

        int from = Math.Max(0, matchStart - WindowLength);
        if (from > 0 && from < matchStart && char.IsLetterOrDigit(text[from - 1]) && char.IsLetterOrDigit(text[from]))
        {
            // The window starts inside a word: drop the rest of that word, unless that leaves nothing but blanks.
            int next = from;
            while (next < matchStart && char.IsLetterOrDigit(text[next]))
            {
                next++;
            }

            int content = next;
            while (content < matchStart && char.IsWhiteSpace(text[content]))
            {
                content++;
            }

            if (content < matchStart)
            {
                from = next;
            }
        }

        int to = Math.Min(text.Length, matchEnd + WindowLength);
        if (to < text.Length && to > matchEnd && char.IsLetterOrDigit(text[to - 1]) && char.IsLetterOrDigit(text[to]))
        {
            int previous = to;
            while (previous > matchEnd && char.IsLetterOrDigit(text[previous - 1]))
            {
                previous--;
            }

            int content = previous;
            while (content > matchEnd && char.IsWhiteSpace(text[content - 1]))
            {
                content--;
            }

            if (content > matchEnd)
            {
                to = previous;
            }
        }

        ReadOnlySpan<char> before = text.AsSpan(from, matchStart - from).TrimStart();
        ReadOnlySpan<char> after = text.AsSpan(matchEnd, to - matchEnd).TrimEnd();

        // Cut when real text (not only blanks) is left outside the window.
        return new FindingContext(Tidy(before), Tidy(after), HasTextBefore(text, from), HasTextAfter(text, to));
    }

    // True when a non-blank character stands before the index.
    private static bool HasTextBefore(string text, int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    // True when a non-blank character stands at or after the index.
    private static bool HasTextAfter(string text, int index)
    {
        for (int i = index; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    // Trims the sides and turns every run of blanks that holds a line break or a tab into one space.
    private static string Tidy(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (text.IsEmpty)
        {
            return string.Empty;
        }

        if (text.IndexOfAny(_breakChars) < 0)
        {
            return new string(text);
        }

        Span<char> buffer = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        int length = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                buffer[length++] = text[i];
                continue;
            }

            int runEnd = i;
            bool hasBreak = false;
            while (runEnd < text.Length && char.IsWhiteSpace(text[runEnd]))
            {
                hasBreak |= _breakChars.Contains(text[runEnd]);
                runEnd++;
            }

            if (hasBreak)
            {
                buffer[length++] = ' ';
            }
            else
            {
                text[i..runEnd].CopyTo(buffer[length..]);
                length += runEnd - i;
            }

            i = runEnd - 1;
        }

        return new string(buffer[..length]);
    }
}
