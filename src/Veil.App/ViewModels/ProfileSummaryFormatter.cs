using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels;

/// <summary>Describes what a profile does in one line, for example "Liên hệ, Tài chính → mã giả · Giấy tờ → che toàn bộ".</summary>
internal static class ProfileSummaryFormatter
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _groupFormat = CompositeFormat.Parse(Strings.Profile_Summary_Group_Format);
    private static readonly CompositeFormat _customRulesFormat = CompositeFormat.Parse(Strings.Profile_Summary_CustomRules_Format);
    private static readonly CompositeFormat _categoryFormat = CompositeFormat.Parse(Strings.Profile_Summary_Category_Format);

    private static readonly FindingCategory[] _categoryOrder =
    [
        FindingCategory.Contact,
        FindingCategory.Identity,
        FindingCategory.Finance,
        FindingCategory.Other,
    ];

    /// <summary>Builds the summary from the enabled rules of a profile.</summary>
    /// <param name="profile">The profile to describe.</param>
    /// <returns>
    /// One part per group of categories that are handled alike, for example "Liên hệ, Tài chính → mã giả · Giấy tờ → che toàn bộ":
    /// a category shows the method its enabled kinds share, or "nhiều cách" when they differ. Then the number of custom rules.
    /// </returns>
    public static string Format(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // Categories with the same text are merged into the part of the first one.
        var groups = new List<(string Method, List<string> Names)>();
        foreach (CategoryLine line in CategoryLines(profile))
        {
            var group = groups.FindIndex(existing => existing.Method == line.MethodText);
            if (group < 0)
            {
                groups.Add((line.MethodText, []));
                group = groups.Count - 1;
            }

            groups[group].Names.Add(CategoryName(line.Category));
        }

        var parts = groups
            .Select(group => string.Format(
                CultureInfo.CurrentCulture,
                _groupFormat,
                string.Join(Strings.Common_ListSeparator_Text, group.Names),
                group.Method))
            .ToList();

        int customCount = profile.Rules.Count(rule => rule.Enabled && rule is not BuiltInRule);
        if (customCount > 0)
        {
            parts.Add(string.Format(CultureInfo.CurrentCulture, _customRulesFormat, customCount));
        }

        return parts.Count == 0 ? Strings.Profile_Summary_None_Text : string.Join(Strings.Profile_Summary_Separator_Text, parts);
    }

    /// <summary>Builds the lines of the profile card: each category with enabled kinds and what happens to them, and the custom rule count.</summary>
    /// <param name="profile">The profile to describe.</param>
    /// <returns>
    /// One line per category that has enabled kinds, for example "Liên hệ (2)" with "Mã giả" (the method text starts with a capital
    /// letter; "Nhiều cách" when the kinds of the category use different methods).
    /// </returns>
    public static ProfileCardInfo Describe(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var lines = CategoryLines(profile)
            .Select(line => new ProfileKindLine(
                KindChip.ForCategory(
                    line.Category,
                    string.Format(CultureInfo.CurrentCulture, _categoryFormat, CategoryName(line.Category), line.KindCount)),
                Capitalize(line.MethodText)))
            .ToList();

        int customCount = profile.Rules.Count(rule => rule.Enabled && rule is not BuiltInRule);
        return new ProfileCardInfo(lines, customCount);
    }

    /// <summary>Gets the localized name of a category of built-in kinds, for example "Giấy tờ".</summary>
    /// <param name="category">The category.</param>
    internal static string CategoryName(FindingCategory category) => category switch
    {
        FindingCategory.Contact => Strings.Category_Contact_Name,
        FindingCategory.Identity => Strings.Category_Identity_Name,
        FindingCategory.Finance => Strings.Category_Finance_Name,
        FindingCategory.Other => Strings.Category_Other_Name,
        _ => Strings.Kind_Custom_Name,
    };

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

    // The built-in categories that have an enabled rule, in display order, each with the method its kinds share.
    private static IEnumerable<CategoryLine> CategoryLines(Profile profile)
    {
        var enabled = profile.Rules.Where(rule => rule.Enabled).OfType<BuiltInRule>().ToList();
        foreach (FindingCategory category in _categoryOrder)
        {
            var rules = enabled.Where(rule => FindingKinds.CategoryOf(rule.Kind) == category).ToList();
            if (rules.Count == 0)
            {
                continue;
            }

            bool sameMethod = rules.TrueForAll(rule => rule.Redaction.Method == rules[0].Redaction.Method);
            yield return new CategoryLine(category, rules.Count, sameMethod ? MethodName(rules[0].Redaction.Method) : Strings.Profile_Summary_Mixed_Text);
        }
    }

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

    private readonly record struct CategoryLine(FindingCategory Category, int KindCount, string MethodText);
}
