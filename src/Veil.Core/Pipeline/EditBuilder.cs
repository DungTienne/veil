using Veil.Core.Model;
using Veil.Core.Redaction;

namespace Veil.Core.Pipeline;

/// <summary>Turns findings into edits using the redaction method of the rule that produced each finding.</summary>
public sealed class EditBuilder
{
    private readonly Dictionary<string, IRedactionStrategy> _strategies = new(StringComparer.Ordinal);

    /// <summary>Creates a builder for a profile.</summary>
    /// <param name="profile">The profile whose rules choose the redaction methods.</param>
    public EditBuilder(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        foreach (Rule rule in profile.Rules)
        {
            // First rule wins when ids repeat, the same as the rule order used to break ties.
            _strategies.TryAdd(rule.Id, RedactionStrategies.Create(rule.Redaction));
        }
    }

    /// <summary>Builds the edit that replaces a finding.</summary>
    /// <remarks>
    /// Not thread-safe because of <paramref name="map"/>. Call it for findings in segment then position order (ADR-007),
    /// so that pseudonyms are numbered the same way every time.
    /// </remarks>
    /// <param name="finding">The finding to replace.</param>
    /// <param name="map">Pseudonym state shared by the whole job or session.</param>
    /// <returns>An edit at the location of the finding.</returns>
    /// <exception cref="InvalidOperationException">The finding has no rule, or its rule is not in the profile.</exception>
    public TextEdit Build(Finding finding, PseudonymMap map)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(map);

        if (finding.RuleId is null || !_strategies.TryGetValue(finding.RuleId, out IRedactionStrategy? strategy))
        {
            // Only the rule id is named; the finding itself holds the sensitive value.
            throw new InvalidOperationException($"The rule '{finding.RuleId}' of the finding is not in the profile.");
        }

        return new TextEdit(finding.Location, finding.Start, finding.Length, strategy.Replace(finding, map));
    }
}
