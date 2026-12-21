using Veil.Core.Model;
using Veil.Core.Redaction;

namespace Veil.Core.Pipeline;

/// <summary>Turns findings into edits using the redaction method of the rule that produced each finding.</summary>
public sealed class EditBuilder
{
    private readonly Dictionary<string, (IRedactionStrategy Strategy, string? Label)> _strategies = new(StringComparer.Ordinal);

    // Strategies of the values that the user redacts in their own way, one per method and label.
    private readonly Dictionary<(RedactionMethod Method, string? Label), IRedactionStrategy> _overrideStrategies = [];

    /// <summary>Creates a builder for a profile.</summary>
    /// <param name="profile">The profile whose rules choose the redaction methods.</param>
    public EditBuilder(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        foreach (Rule rule in profile.Rules)
        {
            // First rule wins when ids repeat, the same as the rule order used to break ties.
            _strategies.TryAdd(rule.Id, (RedactionStrategies.Create(rule.Redaction), rule.Redaction.Label));
        }
    }

    /// <summary>Builds the edit that replaces a finding.</summary>
    /// <remarks>
    /// Not thread-safe because of <paramref name="map"/>. Call it for findings in segment then position order (ADR-007),
    /// so that pseudonyms are numbered the same way every time.
    /// </remarks>
    /// <param name="finding">The finding to replace.</param>
    /// <param name="map">Pseudonym state shared by the whole job or session.</param>
    /// <param name="redactionOverride">
    /// Redaction options chosen for this one value; they replace the options of the rule. When they leave out the label,
    /// the label of the rule is used, then the default label of the kind of the finding. Null means the rule decides.
    /// </param>
    /// <returns>An edit at the location of the finding.</returns>
    /// <exception cref="InvalidOperationException">The finding has no rule, or its rule is not in the profile.</exception>
    public TextEdit Build(Finding finding, PseudonymMap map, RedactionOptions? redactionOverride = null) =>
        Build(finding, map, redactionOverride, forcePseudonym: false);

    /// <summary>
    /// Builds the edit that replaces a finding with a numbered pseudonym, whatever method its rule or override says
    /// (restorable exports, plan 24). The label is the one the pseudonym method would use: the label of the override, then
    /// of the rule, then the default label of the kind of the finding.
    /// </summary>
    /// <param name="finding">The finding to replace.</param>
    /// <param name="map">Pseudonym state shared by the whole job; the finding is recorded in it for the recovery key.</param>
    /// <param name="redactionOverride">Redaction options chosen for this one value; only their label is used. Null means the rule decides.</param>
    /// <returns>An edit at the location of the finding.</returns>
    /// <exception cref="InvalidOperationException">The finding has no rule, or its rule is not in the profile.</exception>
    internal TextEdit BuildPseudonym(Finding finding, PseudonymMap map, RedactionOptions? redactionOverride = null) =>
        Build(finding, map, redactionOverride, forcePseudonym: true);

    private TextEdit Build(Finding finding, PseudonymMap map, RedactionOptions? redactionOverride, bool forcePseudonym)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(map);

        if (finding.RuleId is null || !_strategies.TryGetValue(finding.RuleId, out (IRedactionStrategy Strategy, string? Label) rule))
        {
            // Only the rule id is named; the finding itself holds the sensitive value.
            throw new InvalidOperationException($"The rule '{finding.RuleId}' of the finding is not in the profile.");
        }

        IRedactionStrategy strategy = forcePseudonym
            ? GetOverrideStrategy(new RedactionOptions(RedactionMethod.Pseudonym, redactionOverride?.Label), rule.Label)
            : redactionOverride is null ? rule.Strategy : GetOverrideStrategy(redactionOverride, rule.Label);
        return new TextEdit(finding.Location, finding.Start, finding.Length, strategy.Replace(finding, map));
    }

    private IRedactionStrategy GetOverrideStrategy(RedactionOptions options, string? ruleLabel)
    {
        string? label = string.IsNullOrWhiteSpace(options.Label) ? ruleLabel : options.Label;
        if (string.IsNullOrWhiteSpace(label))
        {
            // The strategies fall back to the default label of the kind themselves.
            label = null;
        }

        var key = (options.Method, label);
        if (!_overrideStrategies.TryGetValue(key, out IRedactionStrategy? strategy))
        {
            strategy = RedactionStrategies.Create(new RedactionOptions(options.Method, label));
            _overrideStrategies[key] = strategy;
        }

        return strategy;
    }
}
