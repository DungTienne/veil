using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds Vietnamese phone numbers: mobile, landline, 1900/1800 hotline, and the "bare" 9-digit mobile
/// number whose leading 0 was lost. Mobile numbers with a valid prefix are High confidence; landline and hotline
/// numbers are Medium, or High when a phone keyword is nearby.
/// </summary>
public sealed partial class PhoneDetector : IDetector
{
    // Separator allowed between digit groups: space, no-break space, dot or dash.
    // Mobile: leading 0 or country code (+84, (+84), 84), then a prefix from VietnamPhone.IsMobilePrefix and 7 more digits.
    // After +84 a stray "0" (as in "+84 0912...") is tolerated so the whole number is covered.
    [GeneratedRegex(
        @"(?<![0-9])(?:(?:\(\+84\)|\+84)[  .\-]?0?|84[  .\-]?|0)(?:3[2-9]|5[25689]|7[06-9]|8[1-9]|9[0-9])(?:[  .\-]?[0-9]){7}(?![0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex MobilePattern();

    // Landline: 02x area code (kept contiguous so a date such as "02-05-2023 12" is not mistaken for a number),
    // then 7-8 more digits. The area code may be in parentheses, for example "(024) 3999 8888".
    // With a country code the leading 0 is dropped, so the area code is 2x ("+84 24 3999 8888").
    [GeneratedRegex(
        @"(?<![0-9])(?:(?:\(\+84\)|\+84|84)[  .\-]?2[0-9](?:[  .\-]?[0-9]){7,8}|02[0-9](?:[  .\-]?[0-9]){7,8}|\(02[0-9]\)[  .\-]?[0-9](?:[  .\-]?[0-9]){6,7}|\(02[0-9]{2}\)[  .\-]?[0-9](?:[  .\-]?[0-9]){6})(?![0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex LandlinePattern();

    // Hotline: 1900 or 1800 followed by 4 or 6 digits.
    [GeneratedRegex(
        @"(?<![0-9])1[89]00(?:(?:[  .\-]?[0-9]){6}|(?:[  .\-]?[0-9]){4})(?![0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex HotlinePattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a phone rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.Phone"/>.</param>
    public PhoneDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.Phone)
        {
            throw new ArgumentException("The rule must be a phone rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.AsSpan().IndexOfAnyInRange('0', '9') < 0)
        {
            return [];
        }

        // A bare 9-digit cell can only be this one number, so the regexes (which need a prefix) are skipped.
        if (VietnamPhone.TryGetBareMobile(text, out int bareStart, out int bareLength))
        {
            return DetectBare(segment, bareStart, bareLength);
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in MobilePattern().EnumerateMatches(text))
        {
            // A valid mobile prefix is enough for High confidence; the keyword is only recorded as evidence.
            (findings ??= []).Add(CreateFinding(segment, match.Index, match.Length, Confidence.High, ContextKeywords.Phone.Match(segment, match.Index)));
        }

        foreach (ValueMatch match in LandlinePattern().EnumerateMatches(text))
        {
            (findings ??= []).Add(CreateKeywordFinding(segment, match.Index, match.Length));
        }

        foreach (ValueMatch match in HotlinePattern().EnumerateMatches(text))
        {
            (findings ??= []).Add(CreateKeywordFinding(segment, match.Index, match.Length));
        }

        if (findings is null)
        {
            return [];
        }

        if (findings.Count > 1)
        {
            RemoveOverlaps(findings);
        }

        return findings;
    }

    // Landline, hotline and bare numbers are Medium unless a phone keyword is nearby.
    private Finding CreateKeywordFinding(TextSegment segment, int start, int length)
    {
        FindingEvidence keyword = ContextKeywords.Phone.Match(segment, start);
        return CreateFinding(segment, start, length, keyword == FindingEvidence.None ? Confidence.Medium : Confidence.High, keyword);
    }

    private IEnumerable<Finding> DetectBare(TextSegment segment, int start, int length)
    {
        // A legacy ID keyword wins: LegacyIdDetector reports this cell as an ID, so it must not be reported twice.
        if (ContextKeywords.LegacyId.IsNear(segment, start))
        {
            return [];
        }

        return [CreateKeywordFinding(segment, start, length)];
    }

    private Finding CreateFinding(TextSegment segment, int start, int length, Confidence confidence, FindingEvidence keyword) =>
        new(segment.Location, start, length, FindingKind.Phone, segment.Text.Substring(start, length), confidence, _rule.Id)
        {
            Evidence = FindingEvidence.Format | keyword,
        };

    // The three patterns are scanned separately, so sort by position and drop a number that overlaps an earlier one.
    private static void RemoveOverlaps(List<Finding> findings)
    {
        findings.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        int lastEnd = findings[0].Start + findings[0].Length;
        for (int i = 1; i < findings.Count; i++)
        {
            if (findings[i].Start < lastEnd)
            {
                findings.RemoveAt(i--);
            }
            else
            {
                lastEnd = findings[i].Start + findings[i].Length;
            }
        }
    }
}
