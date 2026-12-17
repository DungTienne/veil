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
                case FindingKind.PaymentCard:
                    detectors.Add(new PaymentCardDetector(builtIn));
                    break;
                case FindingKind.TaxCode:
                    detectors.Add(new TaxCodeDetector(builtIn));
                    break;
                case FindingKind.Passport:
                    detectors.Add(new PassportDetector(builtIn));
                    break;
                case FindingKind.HealthInsurance:
                    detectors.Add(new HealthInsuranceDetector(builtIn));
                    break;
                case FindingKind.LicensePlate:
                    detectors.Add(new LicensePlateDetector(builtIn));
                    break;
                case FindingKind.IpAddress:
                    detectors.Add(new IpAddressDetector(builtIn));
                    break;
                case FindingKind.MacAddress:
                    detectors.Add(new MacAddressDetector(builtIn));
                    break;
                case FindingKind.BankAccount:
                    detectors.Add(new BankAccountDetector(builtIn));
                    break;
                case FindingKind.SocialInsurance:
                    detectors.Add(new SocialInsuranceDetector(builtIn));
                    break;
                case FindingKind.DriverLicense:
                    detectors.Add(new DriverLicenseDetector(builtIn));
                    break;
                case FindingKind.DateOfBirth:
                    detectors.Add(new DateOfBirthDetector(builtIn, timeProvider));
                    break;
                case FindingKind.Secret:
                    detectors.Add(new SecretDetector(builtIn));
                    break;
                default:
                    // Custom is produced by user-defined rules, not by a built-in detector.
                    break;
            }
        }

        return detectors;
    }
}
