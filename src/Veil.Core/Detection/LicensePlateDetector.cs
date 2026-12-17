using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds Vietnamese vehicle license plates: province code 11-99, a series of 1-2 uppercase letters with an optional digit
/// (<c>A</c>, <c>X1</c>, <c>LD</c>), then 4 digits or 5 digits (optionally <c>123.45</c>), for example <c>30A-123.45</c>.
/// The written-out forms are High confidence without a keyword. The compact form without a separator (<c>30A12345</c>), and a
/// plate with only a space and 4 digits before the number (<c>12A 2024</c>, which reads like a room or a year), need a plate
/// keyword nearby.
/// </summary>
public sealed partial class LicensePlateDetector : IDetector
{
    private const int MinLength = 7;
    private const int SpacedDigits = 4;

    // Province 11-99; series; separator (dash, dash with spaces, or one space); number. A dash may also stand between the
    // province and a series with a digit or two letters ("59-X1 123.45"). Case sensitive: a plate is upper case.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:(?:1[1-9]|[2-9][0-9])[A-Z]{1,2}[0-9]?|(?:1[1-9]|[2-9][0-9])-(?:[A-Z][0-9]|[A-Z]{2}))(?: - |-| )(?:[0-9]{3}\.[0-9]{2}|[0-9]{4,5})(?![0-9A-Za-z]|[.,][0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex FullPattern();

    // Province, series and 5-6 digits written together.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:1[1-9]|[2-9][0-9])[A-Z]{1,2}[0-9]{5,6}(?![0-9A-Za-z]|[.,][0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex CompactPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a license plate rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.LicensePlate"/>.</param>
    public LicensePlateDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.LicensePlate)
        {
            throw new ArgumentException("The rule must be a license plate rule.", nameof(rule));
        }

        _rule = rule;
    }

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
        foreach (ValueMatch match in FullPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.LicensePlate.Match(segment, match.Index);
            if (keyword == FindingEvidence.None && IsSpacedYearLike(text.AsSpan(match.Index, match.Length)))
            {
                continue;
            }

            (findings ??= []).Add(CreateFinding(segment, match.Index, match.Length, keyword));
        }

        int fullCount = findings?.Count ?? 0;
        foreach (ValueMatch match in CompactPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.LicensePlate.Match(segment, match.Index);
            if (keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(CreateFinding(segment, match.Index, match.Length, keyword));
        }

        // The two patterns are scanned separately; the compact form cannot overlap the full one (it has no separator).
        if (fullCount > 0 && findings!.Count > fullCount)
        {
            findings.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        }

        return findings ?? [];
    }

    // "12A 2024": province, series, one space and 4 plain digits. Rooms, floors and years look like this.
    private static bool IsSpacedYearLike(ReadOnlySpan<char> plate)
    {
        if (plate.Length < SpacedDigits + 2 || plate[^(SpacedDigits + 1)] != ' ' || plate[^(SpacedDigits + 2)] == '-')
        {
            return false;
        }

        foreach (char ch in plate[^SpacedDigits..])
        {
            if (!char.IsAsciiDigit(ch))
            {
                return false;
            }
        }

        return true;
    }

    private Finding CreateFinding(TextSegment segment, int start, int length, FindingEvidence keyword) =>
        new(segment.Location, start, length, FindingKind.LicensePlate, segment.Text.Substring(start, length), Confidence.High, _rule.Id)
        {
            Evidence = FindingEvidence.Format | keyword,
        };
}
