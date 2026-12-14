using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Finds email addresses. A well-formed address is always High confidence.</summary>
public sealed partial class EmailDetector : IDetector
{
    // Simplified address: local@domain.tld with a TLD of at least 2 letters. The lookbehind makes the scan start
    // only at the beginning of a local part, so a long run of letters without '@' is not rescanned from every position.
    // ':' is not a local-part character, so "mailto:a@b.com" yields just "a@b.com".
    [GeneratedRegex(
        @"(?<![A-Za-z0-9._%+\-])[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for an email rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.Email"/>.</param>
    public EmailDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.Email)
        {
            throw new ArgumentException("The rule must be an email rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (!text.Contains('@'))
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in EmailPattern().EnumerateMatches(text))
        {
            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.Email,
                text.Substring(match.Index, match.Length),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format,
            });
        }

        return findings ?? [];
    }
}
