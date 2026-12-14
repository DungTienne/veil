using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds 9-digit legacy identity numbers (CMND). Confidence is Medium, or High when an ID keyword is nearby.
/// A cell that holds only 9 digits with a valid mobile prefix is a phone number whose leading 0 was lost,
/// so it is reported here only when a CMND keyword is nearby (otherwise <see cref="PhoneDetector"/> reports it).
/// </summary>
public sealed partial class LegacyIdDetector : IDetector
{
    // Digits must be contiguous: spaces or dots between digit groups are far more likely to be money or an order number.
    [GeneratedRegex(@"(?<![0-9])[0-9]{9}(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyIdPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a legacy ID rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.LegacyId"/>.</param>
    public LegacyIdDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.LegacyId)
        {
            throw new ArgumentException("The rule must be a legacy ID rule.", nameof(rule));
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

        bool isBareMobile = VietnamPhone.TryGetBareMobile(text, out int bareStart, out int bareLength);
        List<Finding>? findings = null;
        foreach (ValueMatch match in LegacyIdPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.LegacyId.Match(segment, match.Index);
            if (isBareMobile && match.Index == bareStart && match.Length == bareLength && keyword == FindingEvidence.None)
            {
                continue;
            }

            if (keyword == FindingEvidence.None)
            {
                keyword = ContextKeywords.CitizenId.Match(segment, match.Index);
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.LegacyId,
                text.Substring(match.Index, match.Length),
                keyword != FindingEvidence.None ? Confidence.High : Confidence.Medium,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }
}
