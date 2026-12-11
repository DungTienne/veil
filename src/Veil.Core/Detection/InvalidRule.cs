namespace Veil.Core.Detection;

/// <summary>A rule that was left out of a detector set, and why.</summary>
/// <param name="RuleId">Id of the rule.</param>
/// <param name="Error">Why the rule cannot be used.</param>
public sealed record InvalidRule(string RuleId, CustomRuleError Error);
