using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>A replacement inside the cleaned text. It never holds the original value.</summary>
/// <param name="Start">Offset of the replacement in the cleaned text.</param>
/// <param name="Length">Length of the replacement in characters.</param>
/// <param name="Kind">Kind of data that was replaced.</param>
/// <param name="RuleId">Id of the rule that found the data.</param>
/// <param name="Confidence">How sure the detector was.</param>
public sealed record CleanedSpan(int Start, int Length, FindingKind Kind, string? RuleId, Confidence Confidence);
