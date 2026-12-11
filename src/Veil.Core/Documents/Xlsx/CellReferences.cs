using System.Globalization;

namespace Veil.Core.Documents.Xlsx;

/// <summary>Converts between A1-style cell references and zero-based column / one-based row numbers.</summary>
internal static class CellReferences
{
    private const int LettersInAlphabet = 26;
    private const int MaxColumnCount = 16384;

    /// <summary>Parses a reference such as <c>AB12</c> (an optional <c>$</c> before the letters or digits is tolerated).</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="columnIndex">Zero-based column index (<c>A</c> is 0).</param>
    /// <param name="rowNumber">One-based row number.</param>
    /// <returns>True when the reference is well formed.</returns>
    public static bool TryParse(ReadOnlySpan<char> reference, out int columnIndex, out int rowNumber)
    {
        columnIndex = 0;
        rowNumber = 0;

        int position = 0;
        int column = 0;
        if (position < reference.Length && reference[position] == '$')
        {
            position++;
        }

        int lettersStart = position;
        while (position < reference.Length && char.IsAsciiLetter(reference[position]))
        {
            column = (column * LettersInAlphabet) + (char.ToUpperInvariant(reference[position]) - 'A' + 1);
            position++;
            if (column > MaxColumnCount)
            {
                return false;
            }
        }

        if (position == lettersStart)
        {
            return false;
        }

        if (position < reference.Length && reference[position] == '$')
        {
            position++;
        }

        int digitsStart = position;
        long row = 0;
        while (position < reference.Length && char.IsAsciiDigit(reference[position]))
        {
            row = (row * 10) + (reference[position] - '0');
            position++;
            if (row > int.MaxValue)
            {
                return false;
            }
        }

        if (position == digitsStart || position != reference.Length || row == 0)
        {
            return false;
        }

        columnIndex = column - 1;
        rowNumber = (int)row;
        return true;
    }

    /// <summary>Builds a reference such as <c>AB12</c>.</summary>
    /// <param name="columnIndex">Zero-based column index.</param>
    /// <param name="rowNumber">One-based row number.</param>
    public static string Build(int columnIndex, int rowNumber)
    {
        Span<char> letters = stackalloc char[3];
        int length = 0;
        int remaining = columnIndex + 1;
        while (remaining > 0 && length < letters.Length)
        {
            remaining--;
            letters[length++] = (char)('A' + (remaining % LettersInAlphabet));
            remaining /= LettersInAlphabet;
        }

        letters[..length].Reverse();
        return string.Concat(letters[..length], rowNumber.ToString(CultureInfo.InvariantCulture));
    }
}
