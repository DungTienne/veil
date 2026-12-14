using Veil.App.Resources;
using Veil.Core.Detection;

namespace Veil.App.ViewModels;

/// <summary>Turns a <see cref="CustomRuleError"/> into the message shown under the field of the rule form.</summary>
public static class RuleErrorText
{
    /// <summary>Gets the message for a reason a custom rule is not valid.</summary>
    /// <param name="error">The reason; <see cref="CustomRuleError.None"/> has no message.</param>
    /// <returns>A Vietnamese sentence that tells the user what to fill in.</returns>
    public static string For(CustomRuleError error) => error switch
    {
        CustomRuleError.NoValues => Strings.RuleError_NoValues_Text,
        CustomRuleError.EmptyPattern => Strings.RuleError_EmptyPattern_Text,
        CustomRuleError.InvalidRegex => Strings.RuleError_InvalidRegex_Text,
        CustomRuleError.InvalidWordCount => Strings.RuleError_InvalidWordCount_Text,
        CustomRuleError.NoLabels => Strings.RuleError_NoLabels_Text,
        CustomRuleError.NoColumnHeader => Strings.RuleError_NoColumnHeader_Text,
        CustomRuleError.NoConditionValue => Strings.RuleError_NoConditionValue_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, "No message for this error."),
    };
}
