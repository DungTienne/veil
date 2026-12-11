using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Values that must never be reported, such as a public hotline. Numbers are compared by their digits
/// (so <c>1900 6868</c>, <c>19006868</c> and <c>1900.6868</c> are the same value) and text ignores case.
/// </summary>
public sealed class Allowlist
{
    private const int StackLimit = 64;
    private const string NumberSeparators = "+.-()  ";

    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _texts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates an allowlist from the user's entries.</summary>
    /// <param name="entries">The entries to allow. Blank values are ignored.</param>
    public Allowlist(IEnumerable<AllowlistEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (AllowlistEntry entry in entries)
        {
            string value = entry.Value.Trim();
            if (value.Length == 0)
            {
                continue;
            }

            // Every entry is also kept as text, so a custom rule that matched a number-like string can still be allowed.
            _texts.Add(value);
            if (LooksLikeNumber(value))
            {
                _numbers.Add(NormalizeNumber(value));
            }
        }
    }

    /// <summary>Checks whether a finding is on the allowlist.</summary>
    /// <param name="finding">The finding to check.</param>
    /// <returns><see langword="true"/> when the finding must not be reported.</returns>
    public bool IsAllowed(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.Kind switch
        {
            FindingKind.Phone or FindingKind.CitizenId or FindingKind.LegacyId =>
                _numbers.Count > 0 && _numbers.Contains(NormalizeNumber(finding.Value)),
            _ => _texts.Count > 0 && _texts.Contains(finding.Value.Trim()),
        };
    }

    private static bool LooksLikeNumber(string value)
    {
        bool hasDigit = false;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                hasDigit = true;
            }
            else if (!NumberSeparators.Contains(ch) && !char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        return hasDigit;
    }

    /// <summary>
    /// Reduces a phone or ID number to digits so that different spellings compare equal.
    /// The country code 84 becomes 0 and a 9-digit number with a valid mobile prefix gets its lost leading 0 back.
    /// </summary>
    private static string NormalizeNumber(string value)
    {
        Span<char> digits = value.Length <= StackLimit ? stackalloc char[value.Length] : new char[value.Length];
        int count = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits[count++] = ch;
            }
        }

        ReadOnlySpan<char> number = digits[..count];

        // 84 + 9 or 10 national digits is a mobile or landline number written with the country code.
        // A CCCD never starts with 8 (province codes start with 0), so this cannot swallow an ID.
        if (number.Length is 11 or 12 && number.StartsWith("84", StringComparison.Ordinal))
        {
            return string.Concat("0", number[2..]);
        }

        if (number.Length == 9 && VietnamPhone.IsMobilePrefix(((number[0] - '0') * 10) + (number[1] - '0')))
        {
            return string.Concat("0", number);
        }

        return new string(number);
    }
}
