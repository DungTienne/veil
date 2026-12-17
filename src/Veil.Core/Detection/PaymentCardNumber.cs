namespace Veil.Core.Detection;

/// <summary>How a run of digits fares as a payment card number.</summary>
internal enum CardCheck
{
    /// <summary>Not a card number (unknown network prefix or length, or the checksum fails).</summary>
    Reject,

    /// <summary>A card number: known network prefix and length, and the Luhn checksum passes.</summary>
    Valid,

    /// <summary>A Napas card (9704) whose checksum fails: a card number only with a card keyword nearby.</summary>
    NeedsKeyword,
}

/// <summary>The card network prefix, length and checksum rules shared by the detectors that must tell a card number from other numbers.</summary>
internal static class PaymentCardNumber
{
    /// <summary>The fewest digits of a card number.</summary>
    public const int MinDigits = 13;

    /// <summary>The most digits of a card number.</summary>
    public const int MaxDigits = 19;

    /// <summary>Tells whether the digits are a payment card number for certain (network prefix, length and Luhn checksum).</summary>
    /// <param name="digits">ASCII digits only (spaces and dashes removed).</param>
    /// <returns><see langword="true"/> when the digits are a card number; a Napas number with a bad checksum gives false.</returns>
    public static bool IsValid(ReadOnlySpan<char> digits) =>
        digits.Length is >= MinDigits and <= MaxDigits && Classify(digits) == CardCheck.Valid;

    /// <summary>Classifies digits as a card number.</summary>
    /// <param name="digits">ASCII digits only, 13-19 of them.</param>
    /// <returns>The check result.</returns>
    public static CardCheck Classify(ReadOnlySpan<char> digits)
    {
        if (!HasKnownPrefix(digits, out bool isNapas))
        {
            return CardCheck.Reject;
        }

        if (Luhn.IsValid(digits))
        {
            return CardCheck.Valid;
        }

        return isNapas ? CardCheck.NeedsKeyword : CardCheck.Reject;
    }
    // Card network prefixes and lengths: Visa 4 (13/16/19), Mastercard 51-55 and 2221-2720 (16), Amex 34/37 (15),
    // JCB 3528-3589 (16-19), UnionPay 62 (16-19), Napas 9704 (16/19).
    private static bool HasKnownPrefix(ReadOnlySpan<char> digits, out bool isNapas)
    {
        isNapas = false;
        int length = digits.Length;
        int prefix2 = ((digits[0] - '0') * 10) + (digits[1] - '0');
        int prefix4 = (prefix2 * 100) + ((digits[2] - '0') * 10) + (digits[3] - '0');

        if (digits[0] == '4')
        {
            return length is 13 or 16 or 19;
        }

        if (length == 16 && (prefix2 is >= 51 and <= 55 || prefix4 is >= 2221 and <= 2720))
        {
            return true;
        }

        if (length == 15 && prefix2 is 34 or 37)
        {
            return true;
        }

        if (length is >= 16 and <= 19 && (prefix4 is >= 3528 and <= 3589 || prefix2 == 62))
        {
            return true;
        }

        if (prefix4 == 9704 && length is 16 or 19)
        {
            isNapas = true;
            return true;
        }

        return false;
    }
}

