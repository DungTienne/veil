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
    /// <summary>
    /// Why the detector reported this value. Set by the detectors; a finding built by hand has <see cref="FindingEvidence.None"/>.
    /// </summary>
    public FindingEvidence Evidence { get; init; }

    /// <summary>
    /// The text around the match, attached by <c>Scanner</c> for the review screen; null on a finding straight from a detector.
    /// It holds document text, so it is never printed by <see cref="ToString"/>. Like every other member it takes part in
    /// equality, but exports match a finding by its location, start and length, never by equality.
    /// </summary>
    public FindingContext? Context { get; init; }

    /// <summary>
    /// Set by <c>Scanner</c> when the finding covers the whole text of a spreadsheet cell that held a number or a date:
    /// how the cell stored it, so a restore can write the same kind of value back (plan 24). Null otherwise. Not printed
    /// by <see cref="ToString"/>.
    /// </summary>
    public OriginalCell? Cell { get; init; }

    // Overrides the synthesized printing so that Value and Context never leak through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Location = ").Append(Location)
            .Append(", Start = ").Append(Start)
            .Append(", Length = ").Append(Length)
            .Append(", Kind = ").Append(Kind)
            .Append(", Value = ***(").Append(Value?.Length ?? 0).Append(')')
            .Append(", Confidence = ").Append(Confidence)
            .Append(", RuleId = ").Append(RuleId)
            .Append(", Evidence = ").Append(Evidence);
        return true;
    }
}
