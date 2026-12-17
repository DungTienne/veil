using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds IP addresses. IPv4 is four dotted parts 0-255 without leading zeros, optionally with a <c>/0-32</c> prefix length:
/// High confidence with an IP keyword nearby, otherwise Medium; when all four parts are one digit (<c>1.2.3.4</c>, usually
/// a section number or a version) a keyword is required. IPv6 (full, or compressed with <c>::</c>) is High confidence;
/// times such as <c>12:30:45</c> and MAC addresses are not IPv6 addresses.
/// </summary>
public sealed partial class IpAddressDetector : IDetector
{
    private const int PartCount = 4;
    private const int MaxPartLength = 3;
    private const int MaxPartValue = 255;
    private const int MaxIpv4Prefix = 32;
    private const int MaxIpv6Prefix = 128;
    private const int MinIpv6Colons = 4;

    // Not part of a longer dotted number ("1.2.3.4.5", "10.0.19041.1") or a word.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?<![0-9]\.)(?:[0-9]{1,3}\.){3}[0-9]{1,3}(?:/[0-9]{1,2})?(?![0-9A-Za-z]|\.[0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex Ipv4Pattern();

    // Candidate chunks of hex digits and colons; IPAddress.TryParse decides whether they are real addresses.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z:.])(?:[0-9A-Fa-f]{0,4}:){2,7}[0-9A-Fa-f]{0,4}(?:/[0-9]{1,3})?(?![0-9A-Za-z:]|\.[0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex Ipv6Pattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for an IP address rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.IpAddress"/>.</param>
    public IpAddressDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.IpAddress)
        {
            throw new ArgumentException("The rule must be an IP address rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        ReadOnlySpan<char> span = text;
        // An IPv4 address has three dots and an IPv6 address at least two colons; most text has fewer, and then no regex is run.
        bool mayHaveIpv6 = span.Count(':') >= 2;
        bool mayHaveIpv4 = span.Count('.') >= 3 && span.IndexOfAnyInRange('0', '9') >= 0;
        if (!mayHaveIpv4 && !mayHaveIpv6)
        {
            return [];
        }

        List<Finding>? findings = null;
        int ipv4Count = 0;
        if (mayHaveIpv4)
        {
            foreach (ValueMatch match in Ipv4Pattern().EnumerateMatches(text))
            {
                if (TryCreateIpv4(segment, match.Index, match.Length) is { } finding)
                {
                    (findings ??= []).Add(finding);
                    ipv4Count++;
                }
            }
        }

        if (mayHaveIpv6)
        {
            foreach (ValueMatch match in Ipv6Pattern().EnumerateMatches(text))
            {
                if (TryCreateIpv6(segment, match.Index, match.Length) is { } finding)
                {
                    (findings ??= []).Add(finding);
                }
            }
        }

        // The two patterns are scanned separately; keep the findings in text order.
        if (ipv4Count > 0 && findings!.Count > ipv4Count)
        {
            findings.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        }

        return findings ?? [];
    }

    private Finding? TryCreateIpv4(TextSegment segment, int start, int length)
    {
        ReadOnlySpan<char> candidate = segment.Text.AsSpan(start, length);
        int slash = candidate.IndexOf('/');
        ReadOnlySpan<char> address = slash < 0 ? candidate : candidate[..slash];
        if (!TryParseIpv4(address, out bool allSingleDigit))
        {
            return null;
        }

        // An invalid prefix length ("/45") is not part of the address.
        int totalLength = length;
        if (slash >= 0 && !IsValidPrefix(candidate[(slash + 1)..], MaxIpv4Prefix))
        {
            totalLength = slash;
        }

        FindingEvidence keyword = ContextKeywords.IpAddress.Match(segment, start);
        if (keyword == FindingEvidence.None && allSingleDigit)
        {
            return null;
        }

        return CreateFinding(segment, start, totalLength, keyword != FindingEvidence.None ? Confidence.High : Confidence.Medium, keyword);
    }

    private Finding? TryCreateIpv6(TextSegment segment, int start, int length)
    {
        ReadOnlySpan<char> candidate = segment.Text.AsSpan(start, length);
        int slash = candidate.IndexOf('/');
        ReadOnlySpan<char> address = slash < 0 ? candidate : candidate[..slash];
        if (!LooksLikeIpv6(address))
        {
            return null;
        }

        if (!IPAddress.TryParse(address, out IPAddress? parsed) || parsed.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return null;
        }

        int totalLength = length;
        if (slash >= 0 && !IsValidPrefix(candidate[(slash + 1)..], MaxIpv6Prefix))
        {
            totalLength = slash;
        }

        return CreateFinding(segment, start, totalLength, Confidence.High, ContextKeywords.IpAddress.Match(segment, start));
    }

    // A real address is either compressed with "::" or has at least 5 groups, and is not made of decimal digits only
    // (12:30:45 is a time). "::" alone is the unspecified address and carries no information.
    private static bool LooksLikeIpv6(ReadOnlySpan<char> address)
    {
        bool compressed = address.Contains("::", StringComparison.Ordinal);
        if (!compressed && address.Count(':') < MinIpv6Colons)
        {
            return false;
        }

        bool hasDigit = false;
        bool hasHexLetter = false;
        foreach (char ch in address)
        {
            hasDigit |= char.IsAsciiDigit(ch);
            hasHexLetter |= char.IsAsciiHexDigit(ch) && !char.IsAsciiDigit(ch);
        }

        return (hasDigit || hasHexLetter) && (compressed || hasHexLetter);
    }

    private static bool IsValidPrefix(ReadOnlySpan<char> digits, int max) =>
        int.TryParse(digits, out int prefix) && prefix <= max;

    // Four parts of 1-3 digits, 0-255, no leading zero (except a single "0").
    private static bool TryParseIpv4(ReadOnlySpan<char> address, out bool allSingleDigit)
    {
        allSingleDigit = true;
        int parts = 0;
        foreach (Range range in address.Split('.'))
        {
            ReadOnlySpan<char> part = address[range];
            if (part.Length is 0 or > MaxPartLength || (part.Length > 1 && part[0] == '0'))
            {
                return false;
            }

            if (int.Parse(part, System.Globalization.CultureInfo.InvariantCulture) > MaxPartValue)
            {
                return false;
            }

            allSingleDigit &= part.Length == 1;
            parts++;
        }

        return parts == PartCount;
    }

    private Finding CreateFinding(TextSegment segment, int start, int length, Confidence confidence, FindingEvidence keyword) =>
        new(segment.Location, start, length, FindingKind.IpAddress, segment.Text.Substring(start, length), confidence, _rule.Id)
        {
            Evidence = FindingEvidence.Format | keyword,
        };
}
