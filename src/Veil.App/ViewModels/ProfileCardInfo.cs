namespace Veil.App.ViewModels;

/// <summary>What the profile card shows about a profile.</summary>
/// <param name="Kinds">One line per enabled built-in kind (or kind group), in rule order.</param>
/// <param name="CustomRuleCount">How many enabled custom rules the profile has.</param>
public sealed record ProfileCardInfo(IReadOnlyList<ProfileKindLine> Kinds, int CustomRuleCount);
