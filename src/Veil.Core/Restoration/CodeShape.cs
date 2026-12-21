namespace Veil.Core.Restoration;

// Finds the codes of the exact shape [LABEL_n] in a text without knowing any key: a bracket, a label, an underscore, digits, a
// bracket. It is the cheap pass that lets several keys be compared with one read of the files.
internal sealed class CodeShape
{
    // A label this long is not a pseudonym label; this also bounds the search for the closing bracket.
    private const int MaxLength = 80;

    private readonly HashSet<string> _codes = new(StringComparer.Ordinal);
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _lookup;

    public CodeShape()
    {
        _lookup = _codes.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public HashSet<string> Codes => _codes;

    public void Add(string text) => Add(text.AsSpan());

    public void Add(ReadOnlySpan<char> text)
    {
        int from = 0;
        while (from < text.Length)
        {
            int open = text[from..].IndexOf('[');
            if (open < 0)
            {
                return;
            }

            int start = from + open;
            int end = TryGetCodeEnd(text, start);
            if (end < 0)
            {
                from = start + 1;
                continue;
            }

            ReadOnlySpan<char> code = text[start..(end + 1)];
            if (!_lookup.Contains(code))
            {
                _lookup.Add(code);
            }

            from = end + 1;
        }
    }

    // Returns the index of the closing bracket of the code that starts at the opening bracket, or -1.
    private static int TryGetCodeEnd(ReadOnlySpan<char> text, int open)
    {
        int limit = Math.Min(text.Length, open + MaxLength);
        int underscore = -1;
        for (int i = open + 1; i < limit; i++)
        {
            char c = text[i];
            if (c == ']')
            {
                return underscore > open + 1 && i - underscore > 1 ? i : -1;
            }

            if (c is '[' or '\r' or '\n')
            {
                return -1;
            }

            if (c == '_')
            {
                underscore = i;
            }
            else if (underscore >= 0 && !char.IsAsciiDigit(c))
            {
                // A character after the last underscore that is not a digit: the label goes on, so this was not the underscore of the number.
                underscore = -1;
            }
        }

        return -1;
    }
}
