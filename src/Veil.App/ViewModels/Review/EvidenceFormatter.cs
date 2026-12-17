using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>Turns the reasons a detector gave for a finding (<see cref="FindingEvidence"/>) into the lines of the detail pane.</summary>
internal static class EvidenceFormatter
{
    private enum PhoneNumberKind
    {
        Unknown,
        Mobile,
        Landline,
    }

    private static readonly CompositeFormat _customRuleFormat = CompositeFormat.Parse(Strings.Review_Reason_CustomRule_Format);

    /// <summary>Builds the reason lines of a value.</summary>
    /// <param name="kind">The kind of the value.</param>
    /// <param name="evidence">The reasons of the findings of the value, merged.</param>
    /// <param name="value">One spelling of the value; it decides whether a number is a mobile or a landline number.</param>
    /// <param name="ruleName">The name of the rule that found the value, used for custom rules; null for a generic name.</param>
    /// <returns>One line per reason that applies, in a fixed order; empty when the reason is not known.</returns>
    public static IReadOnlyList<string> Reasons(FindingKind kind, FindingEvidence evidence, string value, string? ruleName)
    {
        ArgumentNullException.ThrowIfNull(value);

        var reasons = new List<string>(3);
        if (evidence.HasFlag(FindingEvidence.Format))
        {
            reasons.Add(FormatReason(kind, value));
        }

        if (evidence.HasFlag(FindingEvidence.ContextKeyword))
        {
            reasons.Add(Strings.Review_Reason_ContextKeyword_Text);
        }

        if (evidence.HasFlag(FindingEvidence.ColumnHeader))
        {
            reasons.Add(Strings.Review_Reason_ColumnHeader_Text);
        }

        if (evidence.HasFlag(FindingEvidence.CustomRule))
        {
            reasons.Add(string.Format(
                CultureInfo.CurrentCulture,
                _customRuleFormat,
                string.IsNullOrWhiteSpace(ruleName) ? Strings.Kind_Custom_Name : ruleName));
        }

        return reasons;
    }

    private static string FormatReason(FindingKind kind, string value) => kind switch
    {
        FindingKind.Phone => Classify(value) switch
        {
            PhoneNumberKind.Mobile => Strings.Review_Reason_Format_PhoneMobile_Text,
            PhoneNumberKind.Landline => Strings.Review_Reason_Format_PhoneLandline_Text,
            _ => Strings.Review_Reason_Format_Phone_Text,
        },
        FindingKind.Email => Strings.Review_Reason_Format_Email_Text,
        FindingKind.CitizenId => Strings.Review_Reason_Format_CitizenId_Text,
        FindingKind.LegacyId => Strings.Review_Reason_Format_LegacyId_Text,
        FindingKind.PaymentCard => Strings.Review_Reason_Format_PaymentCard_Text,
        FindingKind.BankAccount => Strings.Review_Reason_Format_BankAccount_Text,
        FindingKind.TaxCode => Strings.Review_Reason_Format_TaxCode_Text,
        FindingKind.Passport => Strings.Review_Reason_Format_Passport_Text,
        FindingKind.SocialInsurance => Strings.Review_Reason_Format_SocialInsurance_Text,
        FindingKind.HealthInsurance => Strings.Review_Reason_Format_HealthInsurance_Text,
        FindingKind.DriverLicense => Strings.Review_Reason_Format_DriverLicense_Text,
        FindingKind.DateOfBirth => Strings.Review_Reason_Format_DateOfBirth_Text,
        FindingKind.LicensePlate => Strings.Review_Reason_Format_LicensePlate_Text,
        FindingKind.IpAddress => Strings.Review_Reason_Format_IpAddress_Text,
        FindingKind.MacAddress => Strings.Review_Reason_Format_MacAddress_Text,
        FindingKind.Secret => Strings.Review_Reason_Format_Secret_Text,
        _ => Strings.Review_Reason_Format_Other_Text,
    };

    // Reads the digits the way the detectors do: the country code 84 becomes 0 and a lost leading 0 comes back.
    private static PhoneNumberKind Classify(string value)
    {
        Span<char> digits = value.Length <= 64 ? stackalloc char[value.Length] : new char[value.Length];
        int count = 0;
        foreach (char ch in value)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits[count++] = ch;
            }
        }

        ReadOnlySpan<char> number = digits[..count];
        if (number.Length is 11 or 12 && number.StartsWith("84", StringComparison.Ordinal))
        {
            number = number[2..];
        }
        else if (number.Length > 0 && number[0] == '0')
        {
            number = number[1..];
        }

        // Nine digits are left for a mobile number, nine or ten for a landline (area code 2x).
        if (number.Length == 9 && IsMobilePrefix(((number[0] - '0') * 10) + (number[1] - '0')))
        {
            return PhoneNumberKind.Mobile;
        }

        return number.Length is 9 or 10 && number[0] == '2' ? PhoneNumberKind.Landline : PhoneNumberKind.Unknown;
    }

    // The two digits after the leading 0 of a mobile number. The list is the one of the phone detector of the core.
    private static bool IsMobilePrefix(int prefix) => prefix switch
    {
        >= 32 and <= 39 => true,
        52 or 55 or 56 or 58 or 59 => true,
        70 or (>= 76 and <= 79) => true,
        >= 81 and <= 99 => true,
        _ => false,
    };
}
