using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Checks that a user-defined rule can be turned into a detector.</summary>
public static class CustomRuleValidator
{
    /// <summary>Validates a rule. Rules that are not keyword, pattern, label, column or row condition rules are not checked here.</summary>
    /// <param name="rule">The rule to check.</param>
    /// <returns><see cref="CustomRuleError.None"/> when the rule is valid.</returns>
    public static CustomRuleError Validate(Rule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule switch
        {
            KeywordRule keyword => LiteralSetRegex.Clean(keyword.Values, false, false).Count == 0 ? CustomRuleError.NoValues : CustomRuleError.None,
            PatternRule pattern => ValidatePattern(pattern),
            LabelRule label => ValidateLabel(label),
            ColumnRule column => ValidateHeader(column.HeaderContains),
            RowConditionRule condition => ValidateCondition(condition),
            _ => CustomRuleError.None,
        };
    }

    private static CustomRuleError ValidateHeader(string? header) =>
        LiteralSetRegex.Clean([header], false, true).Count == 0 ? CustomRuleError.NoColumnHeader : CustomRuleError.None;

    private static CustomRuleError ValidateCondition(RowConditionRule rule)
    {
        CustomRuleError header = ValidateHeader(rule.ColumnHeader);
        if (header != CustomRuleError.None)
        {
            return header;
        }

        return string.IsNullOrWhiteSpace(rule.Value) ? CustomRuleError.NoConditionValue : CustomRuleError.None;
    }

    private static CustomRuleError ValidatePattern(PatternRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Pattern))
        {
            return CustomRuleError.EmptyPattern;
        }

        if (!rule.IsRegex)
        {
            return CustomRuleError.None;
        }

        try
        {
            // Only the syntax is checked, so the cheap interpreted form is enough.
            _ = new Regex(rule.Pattern, RegexOptions.CultureInvariant);
            return CustomRuleError.None;
        }
        catch (ArgumentException)
        {
            return CustomRuleError.InvalidRegex;
        }
    }

    private static CustomRuleError ValidateLabel(LabelRule rule)
    {
        if (LiteralSetRegex.Clean(rule.Labels, true, true).Count == 0)
        {
            return CustomRuleError.NoLabels;
        }

        return rule.End == LabelValueEnd.WordCount && rule.WordCount < 1 ? CustomRuleError.InvalidWordCount : CustomRuleError.None;
    }
}
