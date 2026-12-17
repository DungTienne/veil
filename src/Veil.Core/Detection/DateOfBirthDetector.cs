using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds dates of birth. A date is not personal data by itself, so a birth date keyword ("ngày sinh", "sinh ngày", "NS",
/// "DOB"...) in the text just before or in the column header is always required (High). Accepted forms:
/// <c>dd/mm/yyyy</c>, <c>d-m-yyyy</c>, <c>dd.mm.yyyy</c> (one separator throughout), <c>yyyy-mm-dd</c>, the written
/// <c>05 tháng 3 năm 1990</c> (the finding starts at the day number, so a leading "ngày" is not part of it), and a bare
/// year, which is accepted only after the "năm sinh" keyword. The date must be real, from 1900 on and not in the future.
/// </summary>
public sealed partial class DateOfBirthDetector : IDetector
{
    private const int MinLength = 4;

    // Three kinds of whole tokens, in this order: numeric dates (day first or year first, one separator throughout,
    // not part of a longer chain of numbers), written dates (the words are checked by VietnamDate, so any diacritics
    // and case are accepted), and a year alone.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?<![0-9][/.\-])(?:[0-9]{1,2}(?<a>[/.\-])[0-9]{1,2}\k<a>[0-9]{4}|[0-9]{4}(?<b>[/.\-])[0-9]{1,2}\k<b>[0-9]{1,2})(?![0-9A-Za-z])(?![/.\-][0-9])"
        + @"|(?<![0-9A-Za-z])[0-9]{1,2}[ \t\u00A0]+[\p{L}\p{M}]{4,8}[ \t\u00A0]+[0-9]{1,2}[ \t\u00A0]+[\p{L}\p{M}]{2,4}[ \t\u00A0]+[0-9]{4}(?![0-9A-Za-z])"
        + @"|(?<![0-9A-Za-z])(?<![0-9][/.\-])[0-9]{4}(?![0-9A-Za-z])(?![/.\-][0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    private readonly BuiltInRule _rule;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the detector for a date of birth rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.DateOfBirth"/>.</param>
    /// <param name="timeProvider">Clock used to reject dates in the future; defaults to the system clock.</param>
    public DateOfBirthDetector(BuiltInRule rule, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.DateOfBirth)
        {
            throw new ArgumentException("The rule must be a date of birth rule.", nameof(rule));
        }

        _rule = rule;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// True when a column header names a birth date or a birth year. Used by the worksheet reader to decide which date cells
    /// are scanned.
    /// </summary>
    /// <param name="header">The header text of the column.</param>
    internal static bool IsBirthDateHeader(string? header) =>
        !string.IsNullOrEmpty(header) && (ContextKeywords.DateOfBirth.IsMatch(header) || ContextKeywords.BirthYear.IsMatch(header));

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < MinLength || text.AsSpan().IndexOfAnyInRange('0', '9') < 0)
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in DatePattern().EnumerateMatches(text))
        {
            // The keyword check is the cheaper of the two and rejects most candidates.
            ReadOnlySpan<char> value = text.AsSpan(match.Index, match.Length);
            bool yearOnly = match.Length == MinLength;
            FindingEvidence keyword = yearOnly
                ? ContextKeywords.BirthYear.Match(segment, match.Index)
                : DateKeyword(segment, match.Index);
            if (keyword == FindingEvidence.None || !VietnamDate.TryParse(value, _timeProvider, out _, out _, out _))
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.DateOfBirth,
                value.ToString(),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // A full date follows either keyword set: the birth year keyword names the same thing as "ngày sinh".
    private static FindingEvidence DateKeyword(TextSegment segment, int start)
    {
        FindingEvidence keyword = ContextKeywords.DateOfBirth.Match(segment, start);
        return keyword != FindingEvidence.None ? keyword : ContextKeywords.BirthYear.Match(segment, start);
    }
}
