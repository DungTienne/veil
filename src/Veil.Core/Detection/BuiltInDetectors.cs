using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Creates the built-in detectors for the rules that are switched on.</summary>
public static class BuiltInDetectors
{
    /// <summary>Creates one detector for each enabled <see cref="BuiltInRule"/>.</summary>
    /// <param name="rules">The rules of a profile. Rules that are not built-in are ignored.</param>
    /// <param name="timeProvider">Clock used to reject birth years in the future; defaults to the system clock.</param>
    /// <returns>The detectors, in the order of the rules.</returns>
    public static IReadOnlyList<IDetector> Create(IEnumerable<Rule> rules, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var detectors = new List<IDetector>();
        foreach (Rule rule in rules)
        {
            if (rule is not BuiltInRule { Enabled: true } builtIn)
            {
                continue;
            }

            switch (builtIn.Kind)
            {
                case FindingKind.Phone:
                    detectors.Add(new PhoneDetector(builtIn));
                    break;
                case FindingKind.Email:
                    detectors.Add(new EmailDetector(builtIn));
                    break;
                case FindingKind.CitizenId:
                    detectors.Add(new CitizenIdDetector(builtIn, timeProvider));
                    break;
                case FindingKind.LegacyId:
                    detectors.Add(new LegacyIdDetector(builtIn));
                    break;
                default:
                    // Custom is produced by user-defined rules, not by a built-in detector. The kinds added later
                    // (cards, tax codes, ...) are skipped until their detectors are registered here.
                    break;
            }
        }

        return detectors;
    }
}
