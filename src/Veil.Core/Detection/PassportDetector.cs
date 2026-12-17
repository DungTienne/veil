using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds passport numbers. The Vietnamese form is one uppercase letter and 7 digits (<c>B1234567</c>). With a passport
/// keyword nearby it is High confidence and 1-2 letters followed by 6-9 digits (foreign passports) are accepted too.
/// Without a keyword only the Vietnamese form that starts with B, C or N is reported, with Medium confidence.
/// </summary>
public sealed partial class PassportDetector : IDetector
{
    private const int VietnameseDigits = 7;
    private const int MinLength = 7;

    // Whole token: not stuck to other letters or digits. Case sensitive on purpose (a passport number is upper case).
    [GeneratedRegex(@"(?<![0-9A-Za-z])[A-Z]{1,2}[0-9]{6,9}(?![0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex PassportPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a passport rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.Passport"/>.</param>
    public PassportDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.Passport)
        {
            throw new ArgumentException("The rule must be a passport rule.", nameof(rule));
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
        foreach (ValueMatch match in PassportPattern().EnumerateMatches(text))
        {
            FindingEvidence keyword = ContextKeywords.Passport.Match(segment, match.Index);
            Confidence confidence;
            if (keyword != FindingEvidence.None)
            {
                confidence = Confidence.High;
            }
            else if (IsVietnameseForm(text.AsSpan(match.Index, match.Length)))
            {
                confidence = Confidence.Medium;
            }
            else
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.Passport,
                text.Substring(match.Index, match.Length),
                confidence,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // One letter (B, C or N: the series of the current passports) and exactly 7 digits.
    private static bool IsVietnameseForm(ReadOnlySpan<char> value) =>
        value.Length == 1 + VietnameseDigits && value[0] is 'B' or 'C' or 'N';
}
