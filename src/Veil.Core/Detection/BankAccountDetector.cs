using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds bank account numbers: 6-19 digits written contiguously or in groups separated by the same single dot, dash or
/// space. A bank account has no structure of its own, so it is reported only when an account keyword or a bank name stands
/// in the text just before it or in the column header (High). Without a keyword a number is never reported.
/// </summary>
public sealed partial class BankAccountDetector : IDetector
{
    private const int MinDigits = 6;
    private const int MaxDigits = 19;

    // A whole token (not part of a longer chain joined by dots or dashes either). Dots and dashes allow two or more groups; a space needs three or more, because two numbers that
    // happen to stand side by side are far more common than an account written with one space.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?<![0-9][.\-])(?:[0-9]{6,19}|[0-9]{1,10}(?:(?<dash>[.\-])[0-9]{1,10}(?:\k<dash>[0-9]{1,10}){0,4}| [0-9]{1,10}(?: [0-9]{1,10}){1,4}))(?![0-9A-Za-z])(?![.\-][0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex AccountPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a bank account rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.BankAccount"/>.</param>
    public BankAccountDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.BankAccount)
        {
            throw new ArgumentException("The rule must be a bank account rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < MinDigits || text.AsSpan().IndexOfAnyInRange('0', '9') < 0)
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in AccountPattern().EnumerateMatches(text))
        {
            if (!HasValidDigitCount(text.AsSpan(match.Index, match.Length)))
            {
                continue;
            }

            FindingEvidence keyword = ContextKeywords.BankAccount.Match(segment, match.Index);
            if (keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.BankAccount,
                text.Substring(match.Index, match.Length),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    private static bool HasValidDigitCount(ReadOnlySpan<char> value)
    {
        int digits = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits++;
            }
        }

        return digits is >= MinDigits and <= MaxDigits;
    }
}
