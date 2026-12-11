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

    /// <summary>Gets the localized name of a built-in data kind (the custom kind gets a generic name).</summary>
    /// <param name="kind">The kind.</param>
    internal static string KindName(FindingKind kind) => kind switch
    {
        FindingKind.Phone => Strings.Kind_Phone_Name,
        FindingKind.Email => Strings.Kind_Email_Name,
        FindingKind.CitizenId => Strings.Kind_CitizenId_Name,
        FindingKind.LegacyId => Strings.Kind_LegacyId_Name,
        _ => Strings.Kind_Custom_Name,
    };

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
