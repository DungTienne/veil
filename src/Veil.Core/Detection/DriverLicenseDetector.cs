using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds driver license numbers (GPLX). The current number is 12 digits; the old forms are 0-2 upper case letters followed
/// by 6-12 digits. Both look like other numbers (citizen IDs, phone numbers), so a driver license keyword in the text just
/// before or in the column header is always required (High).
/// </summary>
public sealed partial class DriverLicenseDetector : IDetector
{
    private const int MinLength = 6;

    // A whole token. Case sensitive on purpose (the letters of a license number are upper case).
    [GeneratedRegex(@"(?<![0-9A-Za-z])[A-Z]{0,2}[0-9]{6,12}(?![0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex LicensePattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a driver license rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.DriverLicense"/>.</param>
    public DriverLicenseDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.DriverLicense)
        {
            throw new ArgumentException("The rule must be a driver license rule.", nameof(rule));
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
        foreach (ValueMatch match in LicensePattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.DriverLicense.Match(segment, match.Index);
            if (keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.DriverLicense,
                text.Substring(match.Index, match.Length),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }
}
