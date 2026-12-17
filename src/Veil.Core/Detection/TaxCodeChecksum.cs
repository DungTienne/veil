namespace Veil.Core.Detection;

/// <summary>
/// The check digit of a Vietnamese enterprise tax code. The first 9 digits are weighted 31, 29, 23, 19, 17, 13, 7, 5, 3;
/// the 10th digit is 10 minus the weighted sum modulo 11, and a result of 10 means no valid code exists for those digits.
/// A branch suffix (<c>-001</c>) and the 12-digit personal tax code (which is the citizen ID) are not covered by the checksum.
/// </summary>
internal static class TaxCodeChecksum
{
    /// <summary>Number of digits the checksum covers: 9 digits plus the check digit.</summary>
    public const int CodeLength = 10;

    private const int PayloadLength = 9;
    private const int Modulus = 11;
    private const int InvalidCheck = 10;
    private static readonly int[] _weights = [31, 29, 23, 19, 17, 13, 7, 5, 3];

    /// <summary>Computes the check digit of the first 9 digits.</summary>
    /// <param name="payload">The first 9 digits, ASCII digits only.</param>
    /// <returns>The check digit 0-9, or -1 when the digits cannot be part of a valid code (the formula gives 10).</returns>
    public static int CheckDigitFor(ReadOnlySpan<char> payload)
    {
        if (payload.Length != PayloadLength)
        {
            return -1;
        }

        int sum = 0;
        for (int i = 0; i < PayloadLength; i++)
        {
            if (!char.IsAsciiDigit(payload[i]))
            {
                return -1;
            }

            sum += (payload[i] - '0') * _weights[i];
        }

        int check = InvalidCheck - (sum % Modulus);
        return check >= InvalidCheck ? -1 : check;
    }

    /// <summary>Checks the 10-digit tax code.</summary>
    /// <param name="digits">Exactly 10 ASCII digits (for a code with a branch suffix, pass the first 10).</param>
    /// <returns><see langword="true"/> when the check digit is correct.</returns>
    public static bool IsValid(ReadOnlySpan<char> digits)
    {
        if (digits.Length != CodeLength || !char.IsAsciiDigit(digits[PayloadLength]))
        {
            return false;
        }

        int check = CheckDigitFor(digits[..PayloadLength]);
        return check >= 0 && check == digits[PayloadLength] - '0';
    }
}
