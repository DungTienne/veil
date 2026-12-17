using System.Globalization;
using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>
/// Generates fake values that keep the layout of the original (separators, <c>+84</c>, parentheses, case) and replace
/// only letters and digits. Phone, citizen ID, tax code and card fakes keep a valid structure (including checksums), so they
/// still look real; addresses come from the ranges reserved for documentation and private use so they never point at a real host.
/// </summary>
internal static class FakeValueGenerator
{
    private const int StackLimit = 128;
    private const int CitizenIdLength = 12;
    private const int BareMobileLength = 9;
    private const string FakeEmailDomain = "@example.com";
    private const int MinCardLength = 13;
    private const int MaxCardLength = 19;
    private const int TaxCodeDigits = 10;
    private const int TaxCodeWithBranchDigits = 13;
    private const int TaxCodePayloadDigits = 9;
    private const int MinAge = 18;
    private const int MaxAge = 70;
    private const int MinProvince = 11;
    private const int ProvinceCount = 89;
    private const int HealthInsuranceKeptLength = 3;
    private const int Ipv6RandomGroups = 6;
    private const int MacFirstOctetDigits = 2;
    private const string Ipv6DocumentationPrefix = "2001:db8:";

    // 192.0.2.0/24, 198.51.100.0/24 and 203.0.113.0/24 are reserved for documentation (RFC 5737).
    private static readonly string[] _documentationNetworks = ["192.0.2.", "198.51.100.", "203.0.113."];

    private static readonly int[] _mobilePrefixes = CreateMobilePrefixes();

    /// <summary>Generates one random fake. The result may equal the original; the caller retries.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <param name="value">The original value.</param>
    /// <param name="random">The source of randomness.</param>
    /// <param name="timeProvider">Clock that decides what age a fake date of birth has; defaults to the system clock.</param>
    /// <returns>The fake value.</returns>
    public static string Generate(FindingKind kind, string value, Random random, TimeProvider? timeProvider = null) => kind switch
    {
        FindingKind.Phone => Phone(value, random),
        FindingKind.Email => Email(value, random),
        FindingKind.CitizenId => CitizenId(value, random),
        FindingKind.TaxCode => TaxCode(value, random),
        FindingKind.PaymentCard => PaymentCard(value, random),
        FindingKind.IpAddress => IpAddress(value, random),
        FindingKind.MacAddress => MacAddress(value, random),
        FindingKind.Secret => Secret(value, random),
        FindingKind.DateOfBirth => DateOfBirth(value, random, timeProvider ?? TimeProvider.System),
        FindingKind.Passport => Passport(value, random),
        FindingKind.HealthInsurance => HealthInsurance(value, random),
        FindingKind.LicensePlate => LicensePlate(value, random),
        // Bank account, social insurance and driver license numbers have no checksum: random digits in the same layout.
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

    // Tax code: the first 10 digits get a valid check digit (9 random digits, retried until the formula gives 0-9), a branch
    // suffix such as -001 stays as it is. Any other digit count is not a known layout and gets plain random digits.
    private static string TaxCode(string value, Random random)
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
        if (count is not (TaxCodeDigits or TaxCodeWithBranchDigits))
        {
            FillRandom(digits, 0, random);
            return ReplaceDigits(value, digits);
        }

        int check;
        do
        {
            FillRandom(digits[..TaxCodePayloadDigits], 0, random);
            check = TaxCodeChecksum.CheckDigitFor(digits[..TaxCodePayloadDigits]);
        }
        while (check < 0);

        digits[TaxCodePayloadDigits] = (char)('0' + check);
        return ReplaceDigits(value, digits);
    }

    // Card: the first digit says which network, so it stays; the rest is random and the last digit makes the Luhn sum right.
    private static string PaymentCard(string value, Random random)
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

        if (count is < MinCardLength or > MaxCardLength)
        {
            return Shape(value, random);
        }

        digits = digits[..count];
        FillRandom(digits[..(count - 1)], 1, random);
        digits[count - 1] = (char)('0' + Luhn.CheckDigitFor(digits[..(count - 1)]));
        return ReplaceDigits(value, digits);
    }

    private static string IpAddress(string value, Random random)
    {
        // A "/nn" prefix length is not part of the address and says nothing about who owns it.
        int slash = value.IndexOf('/', StringComparison.Ordinal);
        string suffix = slash < 0 ? string.Empty : value[slash..];
        string address = slash < 0 ? value : value[..slash];
        if (address.Contains(':', StringComparison.Ordinal))
        {
            bool upper = HasUpperHex(address);
            var builder = new StringBuilder(Ipv6DocumentationPrefix);
            for (int group = 0; group < Ipv6RandomGroups; group++)
            {
                builder.Append(group == 0 ? string.Empty : ":");
                builder.Append(random.Next(0x1000, 0x10000).ToString(upper ? "X" : "x", CultureInfo.InvariantCulture));
            }

            return builder.Append(suffix).ToString();
        }

        string network = _documentationNetworks[random.Next(_documentationNetworks.Length)];
        return string.Concat(network, random.Next(1, 255).ToString(CultureInfo.InvariantCulture), suffix);
    }

    // MAC: the first octet 02 marks a locally administered unicast address, which no vendor ever ships; the other hex digits are
    // random. Separators and the case of the letters stay as written.
    private static string MacAddress(string value, Random random)
    {
        bool upper = HasUpperHex(value);
        string digitSet = upper ? "0123456789ABCDEF" : "0123456789abcdef";
        Span<char> buffer = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        int hex = 0;
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (!char.IsAsciiHexDigit(ch))
            {
                buffer[i] = ch;
                continue;
            }

            buffer[i] = hex < MacFirstOctetDigits ? (hex == 0 ? '0' : '2') : digitSet[random.Next(digitSet.Length)];
            hex++;
        }

        return new string(buffer);
    }

    // Secret: the known prefix (AKIA, ghp_, ...) stays so the fake still looks like the same kind of key; the rest is random.
    private static string Secret(string value, Random random)
    {
        int prefix = SecretPrefixes.LengthOf(value);
        return string.Concat(value.AsSpan(0, prefix), Shape(value.AsSpan(prefix), random));
    }

    // Date of birth: the same written layout (digit runs keep their width, words stay) around a random date of an adult.
    private static string DateOfBirth(string value, Random random, TimeProvider timeProvider)
    {
        if (!VietnamDate.TryParse(value, timeProvider: null, out int year, out int month, out _))
        {
            return Shape(value, random);
        }

        DateTime today = timeProvider.GetLocalNow().Date;
        DateTime oldest = today.AddYears(-MaxAge);
        DateTime newest = today.AddYears(-MinAge);
        DateTime fake = oldest.AddDays(random.Next((newest - oldest).Days + 1));

        List<(int Start, int End)> runs = [];
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsAsciiDigit(value[i]))
            {
                continue;
            }

            int end = i;
            while (end < value.Length && char.IsAsciiDigit(value[end]))
            {
                end++;
            }

            runs.Add((i, end));
            i = end - 1;
        }

        // A year on its own, or day/month/year in the order the original used (year first when its first run has 4 digits).
        bool yearOnly = month == 0;
        bool yearFirst = runs[0].End - runs[0].Start == 4;
        int[] numbers = yearOnly ? [fake.Year] : (yearFirst ? [fake.Year, fake.Month, fake.Day] : [fake.Day, fake.Month, fake.Year]);
        var result = new StringBuilder(value.Length);
        int copied = 0;
        for (int i = 0; i < runs.Count; i++)
        {
            result.Append(value, copied, runs[i].Start - copied);
            int width = runs[i].End - runs[i].Start;
            result.Append(width >= 2
                ? numbers[i].ToString("D" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
                : numbers[i].ToString(CultureInfo.InvariantCulture));
            copied = runs[i].End;
        }

        return result.Append(value, copied, value.Length - copied).ToString();
    }

    // Passport: the leading letters name the series, so they stay; the digits after them are random.
    private static string Passport(string value, Random random)
    {
        int letters = 0;
        while (letters < value.Length && char.IsLetter(value[letters]))
        {
            letters++;
        }

        return string.Concat(value.AsSpan(0, letters), Shape(value.AsSpan(letters), random));
    }

    // Health insurance: the first three letters/digits are the 2-letter target group code and the benefit level; the province
    // and card number that follow are random.
    private static string HealthInsurance(string value, Random random)
    {
        int kept = 0;
        int index = 0;
        while (index < value.Length && kept < HealthInsuranceKeptLength)
        {
            if (char.IsLetterOrDigit(value[index]))
            {
                kept++;
            }

            index++;
        }

        return string.Concat(value.AsSpan(0, index), Shape(value.AsSpan(index), random));
    }

    // License plate: a random province code 11-99, then the series and number in the same shape.
    private static string LicensePlate(string value, Random random)
    {
        if (value.Length < 2 || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[1]))
        {
            return Shape(value, random);
        }

        int province = MinProvince + random.Next(ProvinceCount);
        return string.Concat(province.ToString(CultureInfo.InvariantCulture), Shape(value.AsSpan(2), random));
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

    private static bool HasUpperHex(string text)
    {
        foreach (char ch in text)
        {
            if (ch is >= 'A' and <= 'F')
            {
                return true;
            }
        }

        return false;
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
