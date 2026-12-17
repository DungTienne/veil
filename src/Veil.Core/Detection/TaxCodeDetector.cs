using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds Vietnamese tax codes (MST): 10 digits, 10 digits with a 3-digit branch suffix (<c>0101234567-001</c>), and the
/// 12-digit personal tax code (which is the citizen ID). A tax code keyword nearby gives High confidence for all forms.
/// Without a keyword only the branch form with a valid check digit is reported (Medium); bare 10 or 12 digits are skipped
/// because they look like phone numbers and citizen IDs.
/// </summary>
public sealed partial class TaxCodeDetector : IDetector
{
    private const int EnterpriseLength = 10;
    private const int PersonalLength = 12;
    private const int BranchDigits = 3;

    // Digits stay contiguous. The branch suffix may have spaces around the dash. A 10-digit number that is followed by
    // "-digits" is not a bare 10-digit code, so that case only matches as the branch form.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:[0-9]{10}(?: ?- ?[0-9]{3}|(?!-[0-9]))|[0-9]{12})(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant)]
    private static partial Regex TaxCodePattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a tax code rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.TaxCode"/>.</param>
    public TaxCodeDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.TaxCode)
        {
            throw new ArgumentException("The rule must be a tax code rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < EnterpriseLength || text.AsSpan().IndexOfAnyInRange('0', '9') < 0)
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in TaxCodePattern().EnumerateMatches(text))
        {
            ReadOnlySpan<char> value = text.AsSpan(match.Index, match.Length);
            bool isBranchForm = value.Length > PersonalLength;
            if (isBranchForm && IsZeroBranch(value))
            {
                continue;
            }

            FindingEvidence keyword = ContextKeywords.TaxCode.Match(segment, match.Index);
            Confidence confidence;
            if (keyword != FindingEvidence.None)
            {
                confidence = Confidence.High;
            }
            else if (isBranchForm && TaxCodeChecksum.IsValid(value[..EnterpriseLength]))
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
                FindingKind.TaxCode,
                value.ToString(),
                confidence,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // Branch numbers run from 001; 000 is not a branch.
    private static bool IsZeroBranch(ReadOnlySpan<char> value) =>
        value[^BranchDigits..].SequenceEqual("000");
}
