using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Values that must never be reported, such as a public hotline. Numbers are compared by their digits
/// (so <c>1900 6868</c>, <c>19006868</c> and <c>1900.6868</c> are the same value) and text ignores case.
/// </summary>
public sealed class Allowlist
{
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
                _numbers.Add(ValueKey.NormalizeNumber(value));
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
                _numbers.Count > 0 && _numbers.Contains(ValueKey.For(finding.Kind, finding.Value)),
            _ => _texts.Count > 0 && _texts.Contains(finding.Value.Trim()),
        };
    }

    /// <summary>
    /// Checks whether a raw value is already on the allowlist without knowing what it is: a number-like value matches
    /// by its digits (<c>+84 912 345 678</c> equals <c>0912345678</c>), any value matches as case-insensitive text.
    /// </summary>
    /// <param name="value">The value as typed by the user.</param>
    /// <returns><see langword="true"/> when the value, in any normalization, is already allowed. Blank values give false.</returns>
    public bool ContainsValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (_texts.Contains(trimmed))
        {
            return true;
        }

        return _numbers.Count > 0 && LooksLikeNumber(trimmed) && _numbers.Contains(ValueKey.NormalizeNumber(trimmed));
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
}
