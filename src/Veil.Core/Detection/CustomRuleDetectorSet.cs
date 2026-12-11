namespace Veil.Core.Detection;

/// <summary>The detectors made from user-defined rules, and the rules that could not be used.</summary>
/// <param name="Detectors">One detector per valid enabled rule, in the order of the rules.</param>
/// <param name="Invalid">The enabled rules that were skipped because they are invalid.</param>
public sealed record CustomRuleDetectorSet(IReadOnlyList<IDetector> Detectors, IReadOnlyList<InvalidRule> Invalid);
