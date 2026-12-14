using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>Maps rules and rule types to their icon and texts.</summary>
internal static class CustomRuleTypeInfo
{
    /// <summary>Gets the type of a rule.</summary>
    /// <param name="rule">A rule; built-in rules have no custom type.</param>
    /// <returns>The type, or null for a built-in rule.</returns>
    public static CustomRuleType? Of(Rule rule) => rule switch
    {
        KeywordRule => CustomRuleType.Keyword,
        PatternRule => CustomRuleType.Pattern,
        ColumnRule => CustomRuleType.Column,
        RowConditionRule => CustomRuleType.RowCondition,
        LabelRule => CustomRuleType.Label,
        _ => null,
    };

    /// <summary>Gets the icon name of a type; the view resolves the <c>Icon.&lt;name&gt;.regular</c> resource.</summary>
    /// <param name="type">The type.</param>
    public static string IconName(CustomRuleType type) => type switch
    {
        CustomRuleType.Keyword => "text_t",
        CustomRuleType.Pattern => "slash_forward",
        CustomRuleType.Column => "table",
        CustomRuleType.RowCondition => "filter",
        _ => "tag",
    };

    /// <summary>Gets the name of a type in the table of custom rules.</summary>
    /// <param name="type">The type.</param>
    public static string TableText(CustomRuleType type) => type switch
    {
        CustomRuleType.Keyword => Strings.Rules_Type_Keyword_Text,
        CustomRuleType.Pattern => Strings.Rules_Type_Pattern_Text,
        CustomRuleType.Column => Strings.Rules_Type_Column_Text,
        CustomRuleType.RowCondition => Strings.Rules_Type_RowCondition_Text,
        _ => Strings.Rules_Type_Label_Text,
    };

    /// <summary>Gets the title of the card of a type in the rule form.</summary>
    /// <param name="type">The type.</param>
    public static string CardTitle(CustomRuleType type) => type switch
    {
        CustomRuleType.Keyword => Strings.Rules_TypeCard_Keyword_Title,
        CustomRuleType.Pattern => Strings.Rules_TypeCard_Pattern_Title,
        CustomRuleType.Column => Strings.Rules_TypeCard_Column_Title,
        CustomRuleType.RowCondition => Strings.Rules_TypeCard_RowCondition_Title,
        _ => Strings.Rules_TypeCard_Label_Title,
    };

    /// <summary>Gets the caption of the card of a type in the rule form.</summary>
    /// <param name="type">The type.</param>
    public static string CardCaption(CustomRuleType type) => type switch
    {
        CustomRuleType.Keyword => Strings.Rules_TypeCard_Keyword_Caption,
        CustomRuleType.Pattern => Strings.Rules_TypeCard_Pattern_Caption,
        CustomRuleType.Column => Strings.Rules_TypeCard_Column_Caption,
        CustomRuleType.RowCondition => Strings.Rules_TypeCard_RowCondition_Caption,
        _ => Strings.Rules_TypeCard_Label_Caption,
    };
}
