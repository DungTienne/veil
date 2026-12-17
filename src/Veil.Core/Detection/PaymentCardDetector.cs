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
    private const int MinDigits = 13;
    private const int MaxDigits = 19;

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

    private enum CardCheck
    {
        Reject,
        Valid,
        NeedsKeyword,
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
                CardCheck check = Classify(digits[..count]);
                if (check != CardCheck.Reject)
                {
                    best = check;
                    length = groupEnd;
                }
            }
        }

        return best;
    }

    private static CardCheck Classify(ReadOnlySpan<char> digits)
    {
        if (!HasKnownPrefix(digits, out bool isNapas))
        {
            return CardCheck.Reject;
        }

        if (Luhn.IsValid(digits))
        {
            return CardCheck.Valid;
        }

        return isNapas ? CardCheck.NeedsKeyword : CardCheck.Reject;
    }

    // Card network prefixes and lengths: Visa 4 (13/16/19), Mastercard 51-55 and 2221-2720 (16), Amex 34/37 (15),
    // JCB 3528-3589 (16-19), UnionPay 62 (16-19), Napas 9704 (16/19).
    private static bool HasKnownPrefix(ReadOnlySpan<char> digits, out bool isNapas)
    {
        isNapas = false;
        int length = digits.Length;
        int prefix2 = ((digits[0] - '0') * 10) + (digits[1] - '0');
        int prefix4 = (prefix2 * 100) + ((digits[2] - '0') * 10) + (digits[3] - '0');

        if (digits[0] == '4')
        {
            return length is 13 or 16 or 19;
        }

        if (length == 16 && (prefix2 is >= 51 and <= 55 || prefix4 is >= 2221 and <= 2720))
        {
            return true;
        }

        if (length == 15 && prefix2 is 34 or 37)
        {
            return true;
        }

        if (length is >= 16 and <= 19 && (prefix4 is >= 3528 and <= 3589 || prefix2 == 62))
        {
            return true;
        }

        if (prefix4 == 9704 && length is 16 or 19)
        {
            isNapas = true;
            return true;
        }

        return false;
    }
}
