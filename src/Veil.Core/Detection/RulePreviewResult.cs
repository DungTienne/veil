namespace Veil.Core.Detection;

/// <summary>The outcome of trying one rule on a sample text.</summary>
/// <param name="Matches">The spans the rule matched, sorted by start and without overlaps; empty when nothing matched or the rule cannot be previewed.</param>
/// <param name="TimedOut">True when a user-written regex ran out of time, so <paramref name="Matches"/> may be incomplete.</param>
/// <param name="Error">Why the rule cannot be used, or <see cref="CustomRuleError.None"/>.</param>
public sealed record RulePreviewResult(IReadOnlyList<PreviewMatch> Matches, bool TimedOut, CustomRuleError Error)
{
    /// <summary>The result of a rule that was not run.</summary>
    internal static RulePreviewResult Empty(CustomRuleError error = CustomRuleError.None) => new([], false, error);
}
