using System.Text;

namespace Veil.Core.Model;

/// <summary>An immutable detection result: a span of sensitive text inside a segment.</summary>
/// <param name="Location">Where the segment containing the match lives.</param>
/// <param name="Start">Zero-based start offset of the match within the segment text.</param>
/// <param name="Length">Length of the match in characters.</param>
/// <param name="Kind">Category of the detected data.</param>
/// <param name="Value">The matched sensitive text. Never printed by <see cref="ToString"/>.</param>
/// <param name="Confidence">How sure the detector is.</param>
/// <param name="RuleId">Id of the rule that produced the match, or null for built-in detection.</param>
public sealed record Finding(
    Location Location,
    int Start,
    int Length,
    FindingKind Kind,
    string Value,
    Confidence Confidence,
    string? RuleId = null)
{
    // Overrides the synthesized printing so that Value never leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Location = ").Append(Location)
            .Append(", Start = ").Append(Start)
            .Append(", Length = ").Append(Length)
            .Append(", Kind = ").Append(Kind)
            .Append(", Value = ***(").Append(Value?.Length ?? 0).Append(')')
            .Append(", Confidence = ").Append(Confidence)
            .Append(", RuleId = ").Append(RuleId);
        return true;
    }
}
