namespace Veil.Core.Detection;

/// <summary>Vietnamese phone number facts shared by the phone and legacy ID detectors.</summary>
internal static class VietnamPhone
{
    private const int BareLength = 9;

    /// <summary>
    /// Checks the two digits that follow the leading 0 of a mobile number:
    /// 32-39, 52, 55, 56, 58, 59, 70, 76-79, 81-89 and 90-99.
    /// The phone regex spells out the same list; keep both in sync.
    /// </summary>
    /// <param name="prefix">The two digits after the leading 0, as a number (for example 91).</param>
    /// <returns><see langword="true"/> for a prefix that is assigned to a mobile carrier.</returns>
    public static bool IsMobilePrefix(int prefix) => prefix switch
    {
        >= 32 and <= 39 => true,
        52 or 55 or 56 or 58 or 59 => true,
        70 or (>= 76 and <= 79) => true,
        >= 81 and <= 89 => true,
        >= 90 and <= 99 => true,
        _ => false,
    };

    /// <summary>
    /// Finds the "bare" mobile case: the whole text (after trimming) is exactly 9 digits that would be a valid
    /// mobile number if the leading 0 had not been lost, which spreadsheets do when a cell is stored as a number.
    /// A 9-digit number in the middle of a sentence is never bare; it is only considered as a legacy ID.
    /// </summary>
    /// <param name="text">The segment text.</param>
    /// <param name="start">Start offset of the digits within <paramref name="text"/>.</param>
    /// <param name="length">Length of the digits (always 9 when the result is true).</param>
    /// <returns><see langword="true"/> when the text is a bare mobile number.</returns>
    public static bool TryGetBareMobile(string text, out int start, out int length)
    {
        ReadOnlySpan<char> span = text.AsSpan();
        ReadOnlySpan<char> trimmed = span.Trim();
        start = 0;
        length = 0;
        if (trimmed.Length != BareLength)
        {
            return false;
        }

        foreach (char ch in trimmed)
        {
            if (!char.IsAsciiDigit(ch))
            {
                return false;
            }
        }

        if (!IsMobilePrefix(((trimmed[0] - '0') * 10) + (trimmed[1] - '0')))
        {
            return false;
        }

        start = span.Length - span.TrimStart().Length;
        length = BareLength;
        return true;
    }
}
