using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds social insurance numbers (BHXH): exactly 10 contiguous digits. They look like phone numbers and tax codes, so a
/// social insurance keyword in the text just before or in the column header is required (High).
/// </summary>
public sealed partial class SocialInsuranceDetector : IDetector
{
    private const int Length = 10;

    [GeneratedRegex(@"(?<![0-9A-Za-z])[0-9]{10}(?![0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a social insurance rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.SocialInsurance"/>.</param>
    public SocialInsuranceDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.SocialInsurance)
        {
            throw new ArgumentException("The rule must be a social insurance rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < Length || text.AsSpan().IndexOfAnyInRange('0', '9') < 0)
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in NumberPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.SocialInsurance.Match(segment, match.Index);
            if (keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.SocialInsurance,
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
