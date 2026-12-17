namespace Veil.Core.Detection;

/// <summary>The Luhn checksum that payment card numbers carry in their last digit.</summary>
internal static class Luhn
{
    private const int MinLength = 2;
    private const int DoubleLimit = 9;

    /// <summary>Checks the Luhn checksum of a card number.</summary>
    /// <param name="digits">The number, ASCII digits only (strip spaces and dashes first).</param>
    /// <returns><see langword="true"/> when the checksum is correct. Anything that is not at least 2 digits gives false.</returns>
    public static bool IsValid(ReadOnlySpan<char> digits)
    {
        if (digits.Length < MinLength)
        {
            return false;
        }

        int sum = 0;
        bool doubleIt = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            if (!char.IsAsciiDigit(digits[i]))
            {
                return false;
            }

            int digit = digits[i] - '0';
            if (doubleIt)
            {
                digit *= 2;
                if (digit > DoubleLimit)
                {
                    digit -= DoubleLimit;
                }
            }

            sum += digit;
            doubleIt = !doubleIt;
        }

        return sum % 10 == 0;
    }

    /// <summary>Computes the check digit that makes <paramref name="payload"/> followed by that digit pass <see cref="IsValid"/>.</summary>
    /// <param name="payload">The number without its last digit, ASCII digits only.</param>
    /// <returns>The check digit, 0-9.</returns>
    public static int CheckDigitFor(ReadOnlySpan<char> payload)
    {
        int sum = 0;
        // The check digit will be the rightmost digit, so the payload's rightmost digit is doubled.
        bool doubleIt = true;
        for (int i = payload.Length - 1; i >= 0; i--)
        {
            int digit = payload[i] - '0';
            if (doubleIt)
            {
                digit *= 2;
                if (digit > DoubleLimit)
                {
                    digit -= DoubleLimit;
                }
            }

            sum += digit;
            doubleIt = !doubleIt;
        }

        return (10 - (sum % 10)) % 10;
    }
}
