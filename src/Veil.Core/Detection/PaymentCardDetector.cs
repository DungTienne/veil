using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds payment card numbers: 13-19 digits written contiguously or in groups separated by one space or one dash.
/// The card network prefix and length must be valid and the Luhn checksum must pass, so order numbers and phone numbers
/// are not reported. Napas cards (9704) that fail the checksum are reported only when a card keyword is nearby.
/// Always High confidence.
/// </summary>
public sealed partial class PaymentCardDetector : IDetector
{
    private const int MinDigits = PaymentCardNumber.MinDigits;
    private const int MaxDigits = PaymentCardNumber.MaxDigits;

    // Contiguous 13-19 digits, or at least three groups that use the same single space or dash. A candidate that is too long
    // (a card followed by a CVV or a date) is trimmed to its longest valid group prefix by TryFindCard.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:[0-9]{13,19}|[0-9]{1,7}(?<sep>[ \-])[0-9]{1,7}(?:\k<sep>[0-9]{1,7}){1,5})(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant)]
    private static partial Regex CardPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a payment card rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.PaymentCard"/>.</param>
    public PaymentCardDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.PaymentCard)
        {
            throw new ArgumentException("The rule must be a payment card rule.", nameof(rule));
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
        foreach (ValueMatch match in CardPattern().EnumerateMatches(text))
        {
            CardCheck check = TryFindCard(text.AsSpan(match.Index, match.Length), out int length);
            if (check == CardCheck.Reject)
            {
                continue;
            }

            FindingEvidence keyword = ContextKeywords.PaymentCard.Match(segment, match.Index);
            if (check == CardCheck.NeedsKeyword && keyword == FindingEvidence.None)
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                length,
                FindingKind.PaymentCard,
                text.Substring(match.Index, length),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // Walks the digit groups of the candidate and keeps the longest group prefix that has a valid card number.
    private static CardCheck TryFindCard(ReadOnlySpan<char> candidate, out int length)
    {
        Span<char> digits = stackalloc char[MaxDigits];
        int count = 0;
        length = 0;
        CardCheck best = CardCheck.Reject;
        for (int i = 0; i < candidate.Length; i++)
        {
            char ch = candidate[i];
            int groupEnd;
            if (char.IsAsciiDigit(ch))
            {
                if (count == MaxDigits)
                {
                    break;
                }

                digits[count++] = ch;
                if (i < candidate.Length - 1)
                {
                    continue;
                }

                groupEnd = i + 1;
            }
            else
            {
                groupEnd = i;
            }

            if (count >= MinDigits)
            {
                CardCheck check = PaymentCardNumber.Classify(digits[..count]);
                if (check != CardCheck.Reject)
                {
                    best = check;
                    length = groupEnd;
                }
            }
        }

        return best;
    }
}
