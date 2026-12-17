using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels;

/// <summary>Describes what a profile does in one line, for example "SĐT, email → mã giả · CCCD → che toàn bộ".</summary>
internal static class ProfileSummaryFormatter
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _groupFormat = CompositeFormat.Parse(Strings.Profile_Summary_Group_Format);
    private static readonly CompositeFormat _customRulesFormat = CompositeFormat.Parse(Strings.Profile_Summary_CustomRules_Format);

    /// <summary>Builds the summary from the enabled rules of a profile.</summary>
    /// <param name="profile">The profile to describe.</param>
    /// <returns>Built-in kinds grouped by redaction method (in rule order), then the number of custom rules.</returns>
    public static string Format(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var groups = new List<(RedactionMethod Method, List<string> Names)>();
        var customCount = 0;
        foreach (Rule rule in profile.Rules.Where(rule => rule.Enabled))
        {
            if (rule is not BuiltInRule builtIn)
            {
                customCount++;
                continue;
            }

            var group = groups.FindIndex(existing => existing.Method == rule.Redaction.Method);
            if (group < 0)
            {
                groups.Add((rule.Redaction.Method, []));
                group = groups.Count - 1;
            }

            groups[group].Names.Add(KindName(builtIn.Kind));
        }

        var parts = groups
            .Select(group => string.Format(
                CultureInfo.CurrentCulture,
                _groupFormat,
                string.Join(Strings.Common_ListSeparator_Text, group.Names),
                MethodName(group.Method)))
            .ToList();

        if (customCount > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _customRulesFormat, customCount));
        }

        return parts.Count == 0 ? Strings.Profile_Summary_None_Text : string.Join(Strings.Profile_Summary_Separator_Text, parts);
    }

    /// <summary>Builds the lines of the profile card: each enabled built-in kind with what happens to it, and the custom rule count.</summary>
    /// <param name="profile">The profile to describe.</param>
    /// <returns>
    /// The lines in rule order (the method text starts with a capital letter). Citizen and legacy ids share one line when
    /// both are enabled with the same method.
    /// </returns>
    public static ProfileCardInfo Describe(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var enabledBuiltIns = profile.Rules.Where(rule => rule.Enabled).OfType<BuiltInRule>().ToList();
        var citizen = enabledBuiltIns.FirstOrDefault(rule => rule.Kind == FindingKind.CitizenId);
        var legacy = enabledBuiltIns.FirstOrDefault(rule => rule.Kind == FindingKind.LegacyId);
        bool mergeIds = citizen is not null && legacy is not null && citizen.Redaction.Method == legacy.Redaction.Method;

        var lines = new List<ProfileKindLine>();
        foreach (BuiltInRule rule in enabledBuiltIns)
        {
            if (mergeIds && rule.Kind == FindingKind.LegacyId)
            {
                continue;
            }

            string name = mergeIds && rule.Kind == FindingKind.CitizenId ? Strings.CleanFiles_Detected_Id_Name : Capitalize(KindName(rule.Kind));
            lines.Add(new ProfileKindLine(new KindChip(rule.Kind, name), Capitalize(MethodName(rule.Redaction.Method))));
        }

        int customCount = profile.Rules.Count(rule => rule.Enabled && rule is not BuiltInRule);
        return new ProfileCardInfo(lines, customCount);
    }

    /// <summary>Gets the localized text "N custom rules".</summary>
    /// <param name="count">The number of custom rules.</param>
    internal static string CustomRulesText(int count) =>
        string.Format(CultureInfo.CurrentCulture, _customRulesFormat, count);

    /// <summary>Gets the localized name of a built-in data kind (the custom kind gets a generic name).</summary>
    /// <param name="kind">The kind.</param>
    internal static string KindName(FindingKind kind) => kind switch
    {
        FindingKind.Phone => Strings.Kind_Phone_Name,
        FindingKind.Email => Strings.Kind_Email_Name,
        FindingKind.CitizenId => Strings.Kind_CitizenId_Name,
        FindingKind.LegacyId => Strings.Kind_LegacyId_Name,
        FindingKind.BankAccount => Strings.Kind_BankAccount_Name,
        FindingKind.PaymentCard => Strings.Kind_PaymentCard_Name,
        FindingKind.TaxCode => Strings.Kind_TaxCode_Name,
        FindingKind.Passport => Strings.Kind_Passport_Name,
        FindingKind.SocialInsurance => Strings.Kind_SocialInsurance_Name,
        FindingKind.HealthInsurance => Strings.Kind_HealthInsurance_Name,
        FindingKind.DriverLicense => Strings.Kind_DriverLicense_Name,
        FindingKind.DateOfBirth => Strings.Kind_DateOfBirth_Name,
        FindingKind.LicensePlate => Strings.Kind_LicensePlate_Name,
        FindingKind.IpAddress => Strings.Kind_IpAddress_Name,
        FindingKind.MacAddress => Strings.Kind_MacAddress_Name,
        FindingKind.Secret => Strings.Kind_Secret_Name,
        _ => Strings.Kind_Custom_Name,
    };

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : string.Concat(char.ToUpper(text[0], CultureInfo.CurrentCulture).ToString(), text.AsSpan(1));

    private static string MethodName(RedactionMethod method) => method switch
    {
        RedactionMethod.Remove => Strings.Profile_Method_Remove_Text,
        RedactionMethod.MaskAll => Strings.Profile_Method_MaskAll_Text,
        RedactionMethod.MaskPartial => Strings.Profile_Method_MaskPartial_Text,
        RedactionMethod.Label => Strings.Profile_Method_Label_Text,
        RedactionMethod.Pseudonym => Strings.Profile_Method_Pseudonym_Text,
        RedactionMethod.Fake => Strings.Profile_Method_Fake_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown redaction method."),
    };
}
