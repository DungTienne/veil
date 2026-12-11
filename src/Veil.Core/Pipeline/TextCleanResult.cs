using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of cleaning a text.</summary>
/// <param name="CleanedText">The text with every finding replaced.</param>
/// <param name="Replacements">Where each replacement is in <paramref name="CleanedText"/>, in text order. Original values are not included.</param>
/// <param name="CountsByKind">How many findings were replaced, by kind. Kinds with no finding are absent.</param>
/// <param name="Allowed">
/// Findings left as they are because they are on the allowlist. <see cref="Finding.Start"/> is relative to its line
/// (the <see cref="TextLocation.SegmentIndex"/> of the location). The values are ones the user put on the allowlist.
/// </param>
/// <param name="InvalidRules">Enabled rules that were skipped because they are invalid (rule id and reason only).</param>
/// <param name="TimedOutRuleIds">Ids of regex rules that ran out of time during this call, so their matches may be incomplete.</param>
public sealed record TextCleanResult(
    string CleanedText,
    IReadOnlyList<CleanedSpan> Replacements,
    IReadOnlyDictionary<FindingKind, int> CountsByKind,
    IReadOnlyList<Finding> Allowed,
    IReadOnlyList<InvalidRule> InvalidRules,
    IReadOnlyList<string> TimedOutRuleIds)
{
    /// <summary>How many findings were left alone because they are on the allowlist.</summary>
    public int AllowedCount => Allowed.Count;

    // Overrides the synthesized printing so that no text, original or cleaned, leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("CleanedText = ***(").Append(CleanedText.Length).Append(')')
            .Append(", Replacements = ").Append(Replacements.Count)
            .Append(", Allowed = ").Append(Allowed.Count)
            .Append(", InvalidRules = ").Append(InvalidRules.Count)
            .Append(", TimedOutRuleIds = ").Append(TimedOutRuleIds.Count);
        return true;
    }
}
