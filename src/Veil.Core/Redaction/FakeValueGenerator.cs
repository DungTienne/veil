using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>
/// Generates fake values that keep the layout of the original (separators, <c>+84</c>, parentheses, case) and replace
/// only letters and digits. Phone and citizen ID fakes keep a valid structure, so they still look real.
/// </summary>
internal static class FakeValueGenerator
{
    private const int StackLimit = 128;
    private const int CitizenIdLength = 12;
    private const int BareMobileLength = 9;
    private const string FakeEmailDomain = "@example.com";

    private static readonly int[] _mobilePrefixes = CreateMobilePrefixes();

    /// <summary>Generates one random fake. The result may equal the original; the caller retries.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <param name="value">The original value.</param>
    /// <param name="random">The source of randomness.</param>
    /// <returns>The fake value.</returns>
    public static string Generate(FindingKind kind, string value, Random random) => kind switch
    {
        FindingKind.Phone => Phone(value, random),
        FindingKind.Email => Email(value, random),
        FindingKind.CitizenId => CitizenId(value, random),
        _ => Shape(value, random),
    };

    // Phone digits are replaced in place. What is kept depends on the number type, found from its digits:
    // 9 digits = bare mobile (lost leading 0); starts with 1 = 1900/1800 hotline; starts with 0 = national format;
    // starts with 8 and long = country code 84 (optionally followed by a stray 0).
    private static string Phone(string value, Random random)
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

        digits = digits[..count];
        int randomFrom = 0;
        if (count == BareMobileLength)
        {
            SetMobilePrefix(digits, 0, random);
            randomFrom = 2;
        }
        else if (count >= 8 && digits[0] == '1')
        {
            randomFrom = 4;
        }
        else if (count >= 9 && digits[0] == '0')
        {
            randomFrom = 3;
            if (digits[1] != '2')
            {
                SetMobilePrefix(digits, 1, random);
            }
        }
        else if (count >= 11 && digits[0] == '8')
        {
            int national = digits[2] == '0' ? 3 : 2;
            randomFrom = national + 2;
            if (digits[national] != '2')
            {
                SetMobilePrefix(digits, national, random);
            }
        }

        FillRandom(digits, randomFrom, random);
        return ReplaceDigits(value, digits);
    }

    private static string Email(string value, Random random)
    {
        int at = value.LastIndexOf('@');
        return at < 0
            ? Shape(value, random)
            : string.Concat(Shape(value.AsSpan(0, at), random), FakeEmailDomain);
    }

    // Valid structure: province code, 4th digit 0 or 1 (born 19xx, never in the future), the rest random.
    private static string CitizenId(string value, Random random)
    {
        Span<char> digits = stackalloc char[CitizenIdLength];
        int count = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                count++;
            }
        }

        if (count != CitizenIdLength)
        {
            return Shape(value, random);
        }

        ReadOnlySpan<int> provinces = VietnamProvinces.Codes;
        int province = provinces[random.Next(provinces.Length)];
        digits[0] = (char)('0' + (province / 100));
        digits[1] = (char)('0' + (province / 10 % 10));
        digits[2] = (char)('0' + (province % 10));
        digits[3] = (char)('0' + random.Next(2));
        FillRandom(digits, 4, random);
        return ReplaceDigits(value, digits);
    }

    // Letters become random ASCII letters of the same case (also for Vietnamese letters), digits become digits,
    // every other character stays, so KH-1234 becomes something like QX-8071.
    private static string Shape(ReadOnlySpan<char> value, Random random)
    {
        Span<char> buffer = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (char.IsDigit(ch))
            {
                buffer[i] = (char)('0' + random.Next(10));
            }
            else if (char.IsLetter(ch))
            {
                buffer[i] = (char)((char.IsUpper(ch) ? 'A' : 'a') + random.Next(26));
            }
            else
            {
                buffer[i] = ch;
            }
        }

        return new string(buffer);
    }

    private static void SetMobilePrefix(Span<char> digits, int index, Random random)
    {
        int prefix = _mobilePrefixes[random.Next(_mobilePrefixes.Length)];
        digits[index] = (char)('0' + (prefix / 10));
        digits[index + 1] = (char)('0' + (prefix % 10));
    }

    private static void FillRandom(Span<char> digits, int from, Random random)
    {
        for (int i = from; i < digits.Length; i++)
        {
            digits[i] = (char)('0' + random.Next(10));
        }
    }

    // Writes the new digits over the digits of the original, in order, so the layout is unchanged.
    private static string ReplaceDigits(string value, ReadOnlySpan<char> digits)
    {
        Span<char> buffer = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        int next = 0;
        for (int i = 0; i < value.Length; i++)
        {
            buffer[i] = char.IsAsciiDigit(value[i]) ? digits[next++] : value[i];
        }

        return new string(buffer);
    }

    private static int[] CreateMobilePrefixes()
    {
        var prefixes = new List<int>();
        for (int prefix = 0; prefix < 100; prefix++)
        {
            if (VietnamPhone.IsMobilePrefix(prefix))
            {
                prefixes.Add(prefix);
            }
        }

        return [.. prefixes];
    }
}
