using System.Globalization;

namespace Veil.Core.Detection;

/// <summary>
/// Parses the dates of birth people write in Vietnamese documents: <c>dd/mm/yyyy</c>, <c>d-m-yyyy</c>, <c>dd.mm.yyyy</c>,
/// <c>yyyy-mm-dd</c>, <c>ngày 05 tháng 3 năm 1990</c> and a bare year. Shared by the date detector and the value key.
/// </summary>
internal static class VietnamDate
{
    private const int MinYear = 1900;
    private const int YearDigits = 4;
    private const int MaxPartDigits = 2;
    private const string NumericSeparators = "/-.";
    private const int MaxRuns = 3;

    /// <summary>Parses a date and checks that it is a real calendar date from 1900 on.</summary>
    /// <param name="text">The text of the date, without surrounding words.</param>
    /// <param name="timeProvider">Clock used to reject dates in the future; <see langword="null"/> skips that check.</param>
    /// <param name="year">The year.</param>
    /// <param name="month">The month (1-12), or 0 when the text is only a year.</param>
    /// <param name="day">The day, or 0 when the text is only a year.</param>
    /// <returns><see langword="true"/> when the text is a valid date or a valid year.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, TimeProvider? timeProvider, out int year, out int month, out int day)
    {
        year = month = day = 0;
        string folded = TextNormalizer.Fold(text.Trim());
        if (folded.Length == 0)
        {
            return false;
        }

        // Digit runs of the text and where each one starts and ends; at most three are allowed.
        Span<(int Start, int End)> runs = stackalloc (int, int)[MaxRuns];
        int count = 0;
        for (int i = 0; i < folded.Length; i++)
        {
            if (!char.IsAsciiDigit(folded[i]))
            {
                continue;
            }

            int start = i;
            while (i + 1 < folded.Length && char.IsAsciiDigit(folded[i + 1]))
            {
                i++;
            }

            if (count == MaxRuns)
            {
                return false;
            }

            runs[count++] = (start, i + 1);
        }

        bool parsed = count switch
        {
            1 => TryParseYearOnly(folded, runs[0], out year),
            3 => TryParseFull(folded, runs, out year, out month, out day),
            _ => false,
        };

        if (!parsed || year < MinYear || (timeProvider is not null && IsInFuture(year, month, day, timeProvider)))
        {
            year = month = day = 0;
            return false;
        }

        return true;
    }

    /// <summary>Builds the comparison key of a date: <c>yyyy-mm-dd</c>, or <c>yyyy</c> for a bare year.</summary>
    /// <param name="text">The text of the date.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the text is a valid date.</returns>
    public static bool TryGetKey(ReadOnlySpan<char> text, out string key)
    {
        if (!TryParse(text, timeProvider: null, out int year, out int month, out int day))
        {
            key = string.Empty;
            return false;
        }

        key = month == 0
            ? year.ToString("D4", CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2}");
        return true;
    }

    private static bool TryParseYearOnly(string folded, (int Start, int End) run, out int year)
    {
        year = 0;
        // Nothing but the year: "1990" is a year, "năm 1990" or "(1990)" is not what this parser is asked about.
        return run.Start == 0 && run.End == folded.Length && run.End - run.Start == YearDigits
            && int.TryParse(folded, NumberStyles.None, CultureInfo.InvariantCulture, out year);
    }

    private static bool TryParseFull(string folded, ReadOnlySpan<(int Start, int End)> runs, out int year, out int month, out int day)
    {
        year = month = day = 0;
        string head = folded[..runs[0].Start].Trim();
        string firstGap = folded[runs[0].End..runs[1].Start].Trim();
        string secondGap = folded[runs[1].End..runs[2].Start].Trim();
        string tail = folded[runs[2].End..].Trim();
        if (tail.Length != 0)
        {
            return false;
        }

        bool written = firstGap == "thang" && secondGap == "nam" && (head.Length == 0 || head == "ngay");
        bool numeric = head.Length == 0 && firstGap.Length == 1 && secondGap == firstGap && NumericSeparators.Contains(firstGap[0]);
        if (!written && !numeric)
        {
            return false;
        }

        int firstLength = runs[0].End - runs[0].Start;
        int secondLength = runs[1].End - runs[1].Start;
        int thirdLength = runs[2].End - runs[2].Start;
        int first = ParsePart(folded, runs[0]);
        int second = ParsePart(folded, runs[1]);
        int third = ParsePart(folded, runs[2]);

        if (numeric && firstLength == YearDigits && secondLength <= MaxPartDigits && thirdLength <= MaxPartDigits)
        {
            (year, month, day) = (first, second, third);
        }
        else if (firstLength <= MaxPartDigits && secondLength <= MaxPartDigits && thirdLength == YearDigits)
        {
            (year, month, day) = (third, second, first);
        }
        else
        {
            return false;
        }

        return month is >= 1 and <= 12 && year >= 1 && day >= 1 && day <= DateTime.DaysInMonth(year, month);
    }

    private static int ParsePart(string folded, (int Start, int End) run) =>
        int.Parse(folded.AsSpan(run.Start, run.End - run.Start), NumberStyles.None, CultureInfo.InvariantCulture);

    private static bool IsInFuture(int year, int month, int day, TimeProvider timeProvider)
    {
        DateTimeOffset now = timeProvider.GetLocalNow();
        if (year != now.Year)
        {
            return year > now.Year;
        }

        // A bare year is the current year at worst, which is not in the future.
        return month != 0 && (month != now.Month ? month > now.Month : day > now.Day);
    }
}
