using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds MAC addresses: 6 pairs of hex digits joined by the same <c>:</c> or <c>-</c>, or the Cisco form
/// <c>xxxx.xxxx.xxxx</c>. High confidence. A value made only of decimal digits (<c>12-34-56-78-90-12</c>,
/// <c>1234.5678.9012</c>) looks like a code or a number, so it is reported only with a "MAC" keyword nearby.
/// </summary>
public sealed partial class MacAddressDetector : IDetector
{
    private const int CiscoFormLength = 14;

    // The pairs must not continue into another hex group (an IPv6 address or a longer chain of pairs).
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?<![0-9A-Fa-f][:\-.])(?:[0-9A-Fa-f]{2}(?<sep>[:\-])(?:[0-9A-Fa-f]{2}\k<sep>){4}[0-9A-Fa-f]{2}|[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4})(?![0-9A-Za-z])(?![:\-.][0-9A-Fa-f])",
        RegexOptions.CultureInvariant)]
    private static partial Regex MacPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a MAC address rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.MacAddress"/>.</param>
    public MacAddressDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.MacAddress)
        {
            throw new ArgumentException("The rule must be a MAC address rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < CiscoFormLength || !HasEnoughSeparators(text))
        {
            return [];
        }

        List<Finding>? findings = null;
        foreach (ValueMatch match in MacPattern().EnumerateMatches(text))
        {
            ReadOnlySpan<char> value = text.AsSpan(match.Index, match.Length);
            FindingEvidence keyword = ContextKeywords.MacAddress.Match(segment, match.Index);
            if (keyword == FindingEvidence.None && IsDecimalOnly(value))
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.MacAddress,
                value.ToString(),
                Confidence.High,
                _rule.Id)
            {
                Evidence = FindingEvidence.Format | keyword,
            });
        }

        return findings ?? [];
    }

    // A MAC address has five of the same separator (':' or '-') or two dots; most text has less, and then no regex is run.
    private static bool HasEnoughSeparators(string text)
    {
        ReadOnlySpan<char> span = text;
        return span.Count(':') >= 5 || span.Count('-') >= 5 || span.Count('.') >= 2;
    }
    private static bool IsDecimalOnly(ReadOnlySpan<char> value)
    {
        foreach (char ch in value)
        {
            if (char.IsAsciiLetter(ch))
            {
                return false;
            }
        }

        return true;
    }
}
