using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds health insurance card numbers (BHYT). The old card number is 2 uppercase letters, a level digit 1-5 and 12 digits
/// (15 characters; single spaces are allowed between the three parts) and is High confidence without a keyword.
/// The new card number is 10 digits and is reported only with a health insurance keyword nearby (High).
/// </summary>
public sealed partial class HealthInsuranceDetector : IDetector
{
    private const int NewCardLength = 10;

    // Whole token. Case sensitive on purpose (the letters of a card number are upper case).
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:[A-Z]{2} ?[1-5] ?[0-9]{12}|[0-9]{10})(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant)]
    private static partial Regex CardPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a health insurance rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.HealthInsurance"/>.</param>
    public HealthInsuranceDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.HealthInsurance)
        {
            throw new ArgumentException("The rule must be a health insurance rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < NewCardLength || !HasDigitRun(text))
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in CardPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.HealthInsurance.Match(segment, match.Index);
            bool isNewCard = char.IsAsciiDigit(text[match.Index]);
            if (isNewCard && keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.HealthInsurance,
                text.Substring(match.Index, match.Length),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // Both card forms contain a run of at least ten digits (the old one has twelve), so text without one is skipped before the regex.
    private static bool HasDigitRun(string text)
    {
        ReadOnlySpan<char> span = text;
        int position = 0;
        while (span.Length - position >= NewCardLength)
        {
            int digit = span[position..].IndexOfAnyInRange('0', '9');
            if (digit < 0)
            {
                return false;
            }

            position += digit;
            int start = position;
            while (position < span.Length && char.IsAsciiDigit(span[position]))
            {
                position++;
            }

            if (position - start >= NewCardLength)
            {
                return true;
            }
        }

        return false;
    }
}
