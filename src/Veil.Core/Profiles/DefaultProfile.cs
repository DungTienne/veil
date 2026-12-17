using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>Builds the profile a new user starts with.</summary>
public static class DefaultProfile
{
    /// <summary>
    /// Creates a profile with one enabled built-in rule for each kind in <see cref="FindingKinds.BuiltInOrder"/>
    /// (see <see cref="CreateBuiltInRule"/> for how each kind is redacted). The allowlist is empty.
    /// </summary>
    /// <param name="name">Display name of the profile (a UI string supplied by the caller).</param>
    public static Profile Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var rules = new List<Rule>(FindingKinds.BuiltInOrder.Count);
        foreach (FindingKind kind in FindingKinds.BuiltInOrder)
        {
            rules.Add(CreateBuiltInRule(kind));
        }

        return new Profile(name, rules, []);
    }

    /// <summary>
    /// Creates the default rule of a built-in kind: enabled, with the id <c>builtin.&lt;kind in kebab-case&gt;</c> and the
    /// redaction a new user starts with. Phone, email, bank account, card, IP and MAC become pseudonyms (the same value always
    /// gets the same code), a secret is replaced by a label, everything else is masked completely.
    /// </summary>
    /// <param name="kind">A kind from <see cref="FindingKinds.BuiltInOrder"/>.</param>
    /// <returns>The rule.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> has no built-in detector (<see cref="FindingKind.Custom"/>).</exception>
    public static BuiltInRule CreateBuiltInRule(FindingKind kind) => kind switch
    {
        FindingKind.Phone => CreateRule("builtin.phone", kind, new RedactionOptions(RedactionMethod.Pseudonym, "SĐT")),
        FindingKind.Email => CreateRule("builtin.email", kind, new RedactionOptions(RedactionMethod.Pseudonym, "EMAIL")),
        FindingKind.CitizenId => CreateRule("builtin.citizen-id", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.LegacyId => CreateRule("builtin.legacy-id", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.Passport => CreateRule("builtin.passport", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.DriverLicense => CreateRule("builtin.driver-license", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.TaxCode => CreateRule("builtin.tax-code", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.SocialInsurance => CreateRule("builtin.social-insurance", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.HealthInsurance => CreateRule("builtin.health-insurance", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.BankAccount => CreateRule("builtin.bank-account", kind, new RedactionOptions(RedactionMethod.Pseudonym, "STK")),
        FindingKind.PaymentCard => CreateRule("builtin.payment-card", kind, new RedactionOptions(RedactionMethod.Pseudonym, "THẺ")),
        FindingKind.DateOfBirth => CreateRule("builtin.date-of-birth", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.LicensePlate => CreateRule("builtin.license-plate", kind, new RedactionOptions(RedactionMethod.MaskAll)),
        FindingKind.IpAddress => CreateRule("builtin.ip-address", kind, new RedactionOptions(RedactionMethod.Pseudonym, "IP")),
        FindingKind.MacAddress => CreateRule("builtin.mac-address", kind, new RedactionOptions(RedactionMethod.Pseudonym, "MAC")),
        FindingKind.Secret => CreateRule("builtin.secret", kind, new RedactionOptions(RedactionMethod.Label, "BÍ_MẬT")),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no built-in rule."),
    };

    private static BuiltInRule CreateRule(string id, FindingKind kind, RedactionOptions redaction) =>
        new(id, kind.ToString(), Enabled: true, redaction, kind);
}
