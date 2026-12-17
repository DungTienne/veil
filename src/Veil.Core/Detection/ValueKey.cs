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
    private const int MacHexDigits = 12;

    /// <summary>Builds the key of a value.</summary>
    /// <param name="kind">
    /// The kind of the value. Phone numbers and IDs are compared by normalized digits, other numbers by digits, document and plate
    /// numbers by upper-case letters and digits, dates by calendar date, MAC addresses by their hex digits, secrets exactly,
    /// anything else by trimmed lower-case text.
    /// </param>
    /// <param name="value">The value as found in the document.</param>
    /// <returns>A key that is equal for equivalent spellings of the same value.</returns>
    public static string For(FindingKind kind, string value) => kind switch
    {
        FindingKind.Phone or FindingKind.CitizenId or FindingKind.LegacyId => NormalizeNumber(value),
        FindingKind.TaxCode
            or FindingKind.SocialInsurance
            or FindingKind.DriverLicense
            or FindingKind.BankAccount
            or FindingKind.PaymentCard => DigitsOnly(value),
        FindingKind.Passport or FindingKind.LicensePlate or FindingKind.HealthInsurance => LettersAndDigits(value),
        FindingKind.DateOfBirth => DateKey(value),
        FindingKind.MacAddress => MacKey(value),
        // A secret is compared exactly: two keys that differ only in case are different secrets.
        FindingKind.Secret => value.Trim(),
        _ => value.Trim().ToLowerInvariant(),
    };

    /// <summary>Keeps only the ASCII digits of a value.</summary>
    /// <param name="value">The number as written.</param>
    /// <returns>The digits, with no country-code or leading-zero repair.</returns>
    public static string DigitsOnly(string value)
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

        return new string(digits[..count]);
    }

    /// <summary>Keeps only the letters and digits of a value, in upper case, so <c>30a-123.45</c> equals <c>30A12345</c>.</summary>
    /// <param name="value">The value as written.</param>
    /// <returns>The upper-case letters and digits.</returns>
    public static string LettersAndDigits(string value)
    {
        Span<char> buffer = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        int count = 0;
        foreach (char ch in value)
        {
            if (char.IsLetterOrDigit(ch))
            {
                buffer[count++] = char.ToUpperInvariant(ch);
            }
        }

        return new string(buffer[..count]);
    }

    /// <summary>Builds the key of a MAC address: lower-case hex pairs joined by <c>:</c>, whatever separator was written.</summary>
    /// <param name="value">The address as written.</param>
    /// <returns>The key; a value that is not 12 hex digits gets its trimmed lower-case text with <c>-</c> turned into <c>:</c>.</returns>
    public static string MacKey(string value)
    {
        Span<char> hex = stackalloc char[MacHexDigits];
        int count = 0;
        foreach (char ch in value)
        {
            if (!char.IsAsciiHexDigit(ch))
            {
                continue;
            }

            if (count == MacHexDigits)
            {
                count++;
                break;
            }

            hex[count++] = char.ToLowerInvariant(ch);
        }

        if (count != MacHexDigits)
        {
            return value.Trim().ToLowerInvariant().Replace('-', ':');
        }

        return string.Create(MacHexDigits + 5, hex.ToString(), static (buffer, digits) =>
        {
            for (int i = 0; i < MacHexDigits; i++)
            {
                int position = i + (i / 2);
                buffer[position] = digits[i];
                if (i % 2 == 1 && i < MacHexDigits - 1)
                {
                    buffer[position + 1] = ':';
                }
            }
        });
    }

    private static string DateKey(string value) =>
        VietnamDate.TryGetKey(value, out string key) ? key : value.Trim().ToLowerInvariant();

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
