using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Creates the detectors for user-defined keyword, pattern, label, column and row condition rules.</summary>
public static class CustomRuleDetectors
{
    /// <summary>Creates one detector for each enabled, valid rule.</summary>
    /// <param name="rules">The rules of a profile. Disabled rules and rules of other kinds are ignored.</param>
    /// <param name="regexTimeout">Per-segment time limit of user-written regexes; defaults to <see cref="PatternDetector.DefaultMatchTimeout"/>.</param>
    /// <returns>The detectors in the order of the rules, and the enabled rules that were skipped because they are invalid.</returns>
    public static CustomRuleDetectorSet Create(IEnumerable<Rule> rules, TimeSpan? regexTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var detectors = new List<IDetector>();
        var invalid = new List<InvalidRule>();
        foreach (Rule rule in rules)
        {
            if (rule is not (KeywordRule or PatternRule or LabelRule or ColumnRule or RowConditionRule) || !rule.Enabled)
            {
                continue;
            }

            CustomRuleError error = CustomRuleValidator.Validate(rule);
            if (error != CustomRuleError.None)
            {
                invalid.Add(new InvalidRule(rule.Id, error));
                continue;
            }

            detectors.Add(rule switch
            {
                KeywordRule keyword => new KeywordDetector(keyword),
                PatternRule pattern => new PatternDetector(pattern, regexTimeout),
                ColumnRule column => new ColumnDetector(column),
                RowConditionRule condition => new RowConditionDetector(condition),
                _ => new LabelDetector((LabelRule)rule),
            });
        }

        return new CustomRuleDetectorSet(detectors, invalid);
    }
}
