using Veil.Core.Model;

namespace Veil.App.Tests.ViewModels;

/// <summary>A profile as version 0.1.0 wrote it: only the four original built-in kinds.</summary>
internal static class OldProfileData
{
    public static Profile Version010(string name) => new(
        name,
        [
            new BuiltInRule("builtin.phone", "Phone", true, new RedactionOptions(RedactionMethod.Pseudonym, "SĐT"), FindingKind.Phone),
            new BuiltInRule("builtin.email", "Email", true, new RedactionOptions(RedactionMethod.Pseudonym, "EMAIL"), FindingKind.Email),
            new BuiltInRule("builtin.citizen-id", "CitizenId", true, new RedactionOptions(RedactionMethod.MaskAll), FindingKind.CitizenId),
            new BuiltInRule("builtin.legacy-id", "LegacyId", true, new RedactionOptions(RedactionMethod.MaskAll), FindingKind.LegacyId),
        ],
        []);
}
