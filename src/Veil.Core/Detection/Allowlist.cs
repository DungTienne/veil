using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Values that must never be reported, such as a public hotline. Every kind is compared the way <see cref="ValueKey"/> keys it:
/// phone numbers and IDs by their digits (so <c>1900 6868</c>, <c>19006868</c> and <c>1900.6868</c> are the same value), other
/// numbers by digits only, passports and plates by letters and digits, dates by calendar date, MAC addresses by hex pairs,
/// secrets exactly, and text without regard to case.
/// </summary>
public sealed class Allowlist
{
    private const string CodeSeparators = " .-/";
    private const int MacHexDigits = 12;

    private const string NumberSeparators = "+.-()  ";

    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _digits = new(StringComparer.Ordinal);
    private readonly HashSet<string> _alphanumerics = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _macs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _exact = new(StringComparer.Ordinal);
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
            _exact.Add(value);
            if (LooksLikeNumber(value))
            {
                _numbers.Add(ValueKey.NormalizeNumber(value));
                _digits.Add(ValueKey.DigitsOnly(value));
            }

            if (LooksLikeCode(value))
            {
                _alphanumerics.Add(ValueKey.LettersAndDigits(value));
            }

            if (VietnamDate.TryGetKey(value, out string dateKey))
            {
                _dates.Add(dateKey);
            }

            if (LooksLikeMac(value))
            {
                _macs.Add(ValueKey.MacKey(value));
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
            FindingKind.TaxCode
                or FindingKind.SocialInsurance
                or FindingKind.DriverLicense
                or FindingKind.BankAccount
                or FindingKind.PaymentCard =>
                _digits.Count > 0 && _digits.Contains(ValueKey.For(finding.Kind, finding.Value)),
            FindingKind.Passport or FindingKind.LicensePlate or FindingKind.HealthInsurance =>
                _alphanumerics.Count > 0 && _alphanumerics.Contains(ValueKey.For(finding.Kind, finding.Value)),
            FindingKind.DateOfBirth =>
                (_dates.Count > 0 && _dates.Contains(ValueKey.For(finding.Kind, finding.Value))) || IsAllowedText(finding.Value),
            FindingKind.MacAddress =>
                (_macs.Count > 0 && _macs.Contains(ValueKey.For(finding.Kind, finding.Value))) || IsAllowedText(finding.Value),
            FindingKind.Secret => _exact.Count > 0 && _exact.Contains(finding.Value.Trim()),
            _ => IsAllowedText(finding.Value),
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

        if (_numbers.Count > 0 && LooksLikeNumber(trimmed) && _numbers.Contains(ValueKey.NormalizeNumber(trimmed)))
        {
            return true;
        }

        // The same value in another spelling: the digits of an account or card, a date, a MAC address.
        return (_digits.Count > 0 && LooksLikeNumber(trimmed) && _digits.Contains(ValueKey.DigitsOnly(trimmed)))
            || (_dates.Count > 0 && VietnamDate.TryGetKey(trimmed, out string dateKey) && _dates.Contains(dateKey))
            || (_macs.Count > 0 && LooksLikeMac(trimmed) && _macs.Contains(ValueKey.MacKey(trimmed)));
    }

    private bool IsAllowedText(string value) => _texts.Count > 0 && _texts.Contains(value.Trim());

    // A passport, plate or insurance number: letters and digits, possibly split by spaces, dots or dashes.
    private static bool LooksLikeCode(string value)
    {
        bool hasLetterOrDigit = false;
        foreach (char ch in value)
        {
            if (char.IsLetterOrDigit(ch))
            {
                hasLetterOrDigit = true;
            }
            else if (!CodeSeparators.Contains(ch))
            {
                return false;
            }
        }

        return hasLetterOrDigit;
    }

    // Six pairs of hex digits split by ':' or '-', or three groups of four split by '.'.
    private static bool LooksLikeMac(string value)
    {
        int hex = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiHexDigit(ch))
            {
                hex++;
            }
            else if (ch is not (':' or '-' or '.'))
            {
                return false;
            }
        }

        return hex == MacHexDigits;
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
