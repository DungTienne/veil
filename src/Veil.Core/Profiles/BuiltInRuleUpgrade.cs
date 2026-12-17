using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>
/// Brings a profile saved by an older version up to date: every built-in kind the profile has no rule for is added with
/// its default rule, enabled, so new kinds of data work without the user visiting the rules screen.
/// </summary>
public static class BuiltInRuleUpgrade
{
    /// <summary>Adds the built-in rules a profile is missing.</summary>
    /// <param name="profile">The profile to upgrade.</param>
    /// <returns>
    /// The upgraded profile and the number of rules added. New rules go right after the profile's last built-in rule (or at
    /// the start when it has none) in <see cref="FindingKinds.BuiltInOrder"/> order; no existing rule is changed or moved
    /// relative to the others. When nothing is missing the same instance is returned with 0.
    /// </returns>
    public static (Profile Upgraded, int Added) AddMissing(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // A rule counts as present whether it is on or off: switching a kind off is the user's choice and must stay.
        var present = new HashSet<FindingKind>();
        int lastBuiltIn = -1;
        for (int i = 0; i < profile.Rules.Count; i++)
        {
            if (profile.Rules[i] is BuiltInRule builtIn)
            {
                present.Add(builtIn.Kind);
                lastBuiltIn = i;
            }
        }

        var missing = new List<Rule>();
        foreach (FindingKind kind in FindingKinds.BuiltInOrder)
        {
            if (!present.Contains(kind))
            {
                missing.Add(DefaultProfile.CreateBuiltInRule(kind));
            }
        }

        if (missing.Count == 0)
        {
            return (profile, 0);
        }

        var rules = new List<Rule>(profile.Rules.Count + missing.Count);
        for (int i = 0; i < profile.Rules.Count; i++)
        {
            rules.Add(profile.Rules[i]);
            if (i == lastBuiltIn)
            {
                rules.AddRange(missing);
            }
        }

        if (lastBuiltIn < 0)
        {
            rules.InsertRange(0, missing);
        }

        return (profile with { Rules = rules }, missing.Count);
    }
}
