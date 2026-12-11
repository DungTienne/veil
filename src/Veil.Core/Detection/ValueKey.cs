using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Builds the comparison key of a detected value, so that different spellings of the same value
/// (<c>0912 345 678</c> and <c>+84912345678</c>, or <c>A@x.com</c> and <c>a@x.com</c>) compare equal.
/// Shared by the allowlist and the pseudonym map.
/// </summary>
internal static class ValueKey
{
    private const int StackLimit = 64;

    /// <summary>Builds the key of a value.</summary>
    /// <param name="kind">The kind of the value; numbers are compared by digits, anything else by trimmed lower-case text.</param>
    /// <param name="value">The value as found in the document.</param>
    /// <returns>A key that is equal for equivalent spellings of the same value.</returns>
    public static string For(FindingKind kind, string value) => kind switch
    {
        FindingKind.Phone or FindingKind.CitizenId or FindingKind.LegacyId => NormalizeNumber(value),
        _ => value.Trim().ToLowerInvariant(),
    };

    /// <summary>
    /// Reduces a phone or ID number to digits so that different spellings compare equal.
    /// The country code 84 becomes 0 and a 9-digit number with a valid mobile prefix gets its lost leading 0 back.
    /// </summary>
    /// <param name="value">The number as written.</param>
    /// <returns>The normalized digits.</returns>
    public static string NormalizeNumber(string value)
    {
        Span<char> digits = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        int count = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits[count++] = ch;
            }
        }

        ReadOnlySpan<char> number = digits[..count];

        // 84 + 9 or 10 national digits is a mobile or landline number written with the country code.
        // A CCCD never starts with 8 (province codes start with 0), so this cannot swallow an ID.
        if (number.Length is 11 or 12 && number.StartsWith("84", StringComparison.Ordinal))
        {
            return string.Concat("0", number[2..]);
        }

        if (number.Length == 9 && VietnamPhone.IsMobilePrefix(((number[0] - '0') * 10) + (number[1] - '0')))
        {
            return string.Concat("0", number);
        }

        return new string(number);
    }
}
