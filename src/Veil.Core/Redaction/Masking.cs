using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Replaces letters and digits with <c>*</c> and keeps every other character (spaces, dots, dashes, @, parentheses, +).</summary>
internal static class Masking
{
    private const char MaskChar = '*';
    private const int YearDigits = 4;
    private const int UnknownSecretPrefix = 0;

    // Below this many letters/digits at least half must be masked; the usual 3 + 3 phone rule would show most of a short number.
    private const int ShortLength = 10;

    /// <summary>Masks every letter and digit.</summary>
    /// <param name="value">The value to mask.</param>
    /// <returns>A string of the same length.</returns>
    public static string MaskAll(string value) => Apply(value, 0, value.Length, 0, 0);

    /// <summary>Masks a value but keeps some letters or digits visible, depending on its kind.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <param name="value">The value to mask.</param>
    /// <returns>A string of the same length.</returns>
    public static string MaskPartial(FindingKind kind, string value)
    {
        switch (kind)
        {
            case FindingKind.Phone:
                return Apply(value, 0, value.Length, 3, 3);
            case FindingKind.CitizenId:
            case FindingKind.LegacyId:
                return Apply(value, 0, value.Length, 0, 3);
            case FindingKind.Email:
                // Split at the last '@': the local part may contain quoted '@', the domain never does.
                int at = value.LastIndexOf('@');
                return at < 0
                    ? Apply(value, 0, value.Length, 1, 1)
                    : Apply(value, 0, at, 1, 0);
            case FindingKind.PaymentCard:
            case FindingKind.BankAccount:
                return Apply(value, 0, value.Length, 0, 4);
            case FindingKind.DateOfBirth:
                return MaskDate(value);
            case FindingKind.LicensePlate:
                // The first two digits are the province code, which says little about who owns the vehicle.
                return Apply(value, 0, value.Length, 2, 0);
            case FindingKind.Secret:
                return Apply(value, 0, value.Length, SecretPrefixLength(value), 0);
            case FindingKind.TaxCode:
            case FindingKind.Passport:
            case FindingKind.SocialInsurance:
            case FindingKind.HealthInsurance:
            case FindingKind.DriverLicense:
            case FindingKind.IpAddress:
            case FindingKind.MacAddress:
                return Apply(value, 0, value.Length, 0, 3);
            default:
                return Apply(value, 0, value.Length, 1, 1);
        }
    }

    // Counts the letters and digits of the known prefix of a secret (the part that says what kind of key it is). A secret without a
    // known prefix (a password or an OTP after a label) keeps nothing: any visible character would give away part of it. Separators
    // in the prefix are not counted because Apply only counts letters/digits.
    private static int SecretPrefixLength(string value)
    {
        int prefix = SecretPrefixes.LengthOf(value);
        return prefix == 0 ? UnknownSecretPrefix : CountLettersOrDigits(value.AsSpan(0, prefix));
    }

    private static int CountLettersOrDigits(ReadOnlySpan<char> text)
    {
        int count = 0;
        foreach (char ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                count++;
            }
        }

        return count;
    }

    // Masks the day and month of a date of birth and keeps the year (and any words such as "ngày", "tháng"). The year is the
    // first run of exactly four digits. A bare year has nothing else to mask, so it is masked completely.
    private static string MaskDate(string value)
    {
        int yearStart = -1;
        int firstDigit = -1;
        int digitTotal = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsAsciiDigit(value[i]))
            {
                continue;
            }

            firstDigit = firstDigit < 0 ? i : firstDigit;
            int runEnd = i;
            while (runEnd < value.Length && char.IsAsciiDigit(value[runEnd]))
            {
                runEnd++;
            }

            digitTotal += runEnd - i;
            if (yearStart < 0 && runEnd - i == YearDigits)
            {
                yearStart = i;
            }

            i = runEnd - 1;
        }

        if (yearStart < 0)
        {
            return Apply(value, 0, value.Length, 0, 3);
        }

        if (digitTotal == YearDigits)
        {
            return MaskAll(value);
        }

        // Same budget as Apply: below ShortLength letters/digits, at least half must be hidden, so 5/3/1990 shows less of the year.
        int total = CountLettersOrDigits(value);
        int keep = total <= 2 ? 0 : (total < ShortLength ? Math.Min(YearDigits, total / 2) : YearDigits);
        bool yearFirst = yearStart == firstDigit;
        int keepFrom = yearFirst ? yearStart : yearStart + YearDigits - keep;
        int keepTo = keepFrom + keep;

        return string.Create(value.Length, (value, keepFrom, keepTo), static (buffer, state) =>
        {
            for (int i = 0; i < state.value.Length; i++)
            {
                char ch = state.value[i];
                buffer[i] = char.IsAsciiDigit(ch) && (i < state.keepFrom || i >= state.keepTo) ? MaskChar : ch;
            }
        });
    }

    // Masks the letters/digits inside [start, start + length), keeping the first keepFirst and last keepLast of them.
    // Everything outside the range is copied as is. One allocation.
    private static string Apply(string value, int start, int length, int keepFirst, int keepLast)
    {
        if (value.Length == 0)
        {
            return value;
        }

        ReadOnlySpan<char> range = value.AsSpan(start, length);
        int total = 0;
        foreach (char ch in range)
        {
            if (char.IsLetterOrDigit(ch))
            {
                total++;
            }
        }

        // 2 or fewer letters/digits: nothing can be shown without exposing at least half of the value.
        int budget = total <= 2 ? 0 : (total < ShortLength ? total / 2 : total);
        while (keepFirst + keepLast > budget)
        {
            if (keepFirst > keepLast)
            {
                keepFirst--;
            }
            else
            {
                keepLast--;
            }
        }

        return string.Create(value.Length, (value, start, length, keepFirst, keepLast, total), static (buffer, state) =>
        {
            state.value.AsSpan().CopyTo(buffer);
            int seen = 0;
            for (int i = state.start; i < state.start + state.length; i++)
            {
                if (!char.IsLetterOrDigit(buffer[i]))
                {
                    continue;
                }

                seen++;
                bool keep = seen <= state.keepFirst || seen > state.total - state.keepLast;
                if (!keep)
                {
                    buffer[i] = MaskChar;
                }
            }
        });
    }
}
