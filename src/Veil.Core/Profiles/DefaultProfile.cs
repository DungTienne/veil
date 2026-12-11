using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>Builds the profile a new user starts with.</summary>
public static class DefaultProfile
{
    /// <summary>
    /// Creates a profile with the four built-in rules enabled: phone and email become pseudonyms,
    /// citizen id and legacy id are masked completely. The allowlist is empty.
    /// </summary>
    /// <param name="name">Display name of the profile (a UI string supplied by the caller).</param>
    public static Profile Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new Profile(
            name,
            [
                CreateRule("builtin.phone", FindingKind.Phone, new RedactionOptions(RedactionMethod.Pseudonym, "SĐT")),
                CreateRule("builtin.email", FindingKind.Email, new RedactionOptions(RedactionMethod.Pseudonym, "EMAIL")),
                CreateRule("builtin.citizen-id", FindingKind.CitizenId, new RedactionOptions(RedactionMethod.MaskAll)),
                CreateRule("builtin.legacy-id", FindingKind.LegacyId, new RedactionOptions(RedactionMethod.MaskAll)),
            ],
            []);
    }

    private static BuiltInRule CreateRule(string id, FindingKind kind, RedactionOptions redaction) =>
        new(id, kind.ToString(), Enabled: true, redaction, kind);
}
