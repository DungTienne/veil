using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds 12-digit citizen identity numbers (CCCD, and old 12-digit CMND which share the same structure).
/// Only numbers with a valid structure are reported, always with High confidence.
/// </summary>
public sealed partial class CitizenIdDetector : IDetector
{
    // The 63 official province codes (the first 3 digits of a CCCD).
    private static readonly bool[] _provinceCodes = CreateProvinceTable(
    [
        1, 2, 4, 6, 8, 10, 11, 12, 14, 15, 17, 19, 20, 22, 24, 25, 26, 27, 30, 31, 33, 34, 35, 36, 37, 38, 40, 42, 44,
        45, 46, 48, 49, 51, 52, 54, 56, 58, 60, 62, 64, 66, 67, 68, 70, 72, 74, 75, 77, 79, 80, 82, 83, 84, 86, 87,
        89, 91, 92, 93, 94, 95, 96,
    ]);

    // Digits must be contiguous: spaces or dots between digit groups are far more likely to be money or an order number.
    [GeneratedRegex(@"(?<![0-9])[0-9]{12}(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex CitizenIdPattern();

    private readonly BuiltInRule _rule;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the detector for a citizen ID rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.CitizenId"/>.</param>
    /// <param name="timeProvider">Clock used to reject birth years in the future; defaults to the system clock.</param>
    public CitizenIdDetector(BuiltInRule rule, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.CitizenId)
        {
            throw new ArgumentException("The rule must be a citizen ID rule.", nameof(rule));
        }

        _rule = rule;
        _timeProvider = timeProvider ?? TimeProvider.System;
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

        List<Finding>? findings = null;
        int currentYear = 0;
        foreach (ValueMatch match in CitizenIdPattern().EnumerateMatches(text))
        {
            if (currentYear == 0)
            {
                currentYear = _timeProvider.GetLocalNow().Year;
            }

            if (!HasValidStructure(text.AsSpan(match.Index, match.Length), currentYear))
            {
                continue;
            }

            (findings ??= []).Add(new Finding(
                segment.Location,
                match.Index,
                match.Length,
                FindingKind.CitizenId,
                text.Substring(match.Index, match.Length),
                Confidence.High,
                _rule.Id));
        }

        return findings ?? [];
    }

    // CCCD: first 3 digits = province code (001-096); 4th digit = gender + birth century
    // (0/1 = born 19xx, 2/3 = born 20xx, higher values are not assigned); digits 5-6 = last two digits of the birth year.
    private static bool HasValidStructure(ReadOnlySpan<char> digits, int currentYear)
    {
        int province = ((digits[0] - '0') * 100) + ((digits[1] - '0') * 10) + (digits[2] - '0');
        if (province >= _provinceCodes.Length || !_provinceCodes[province])
        {
            return false;
        }

        int genderCentury = digits[3] - '0';
        if (genderCentury > 3)
        {
            return false;
        }

        if (genderCentury < 2)
        {
            return true;
        }

        int birthYear = 2000 + ((digits[4] - '0') * 10) + (digits[5] - '0');
        return birthYear <= currentYear;
    }

    private static bool[] CreateProvinceTable(ReadOnlySpan<int> codes)
    {
        var table = new bool[97];
        foreach (int code in codes)
        {
            table[code] = true;
        }

        return table;
    }
}
