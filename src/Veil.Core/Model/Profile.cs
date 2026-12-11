namespace Veil.Core.Model;

/// <summary>A named set of rules plus an allowlist. Persisted as JSON.</summary>
/// <param name="Name">Display name of the profile.</param>
/// <param name="Rules">The rules, in order.</param>
/// <param name="Allowlist">Values that are never reported.</param>
/// <param name="SchemaVersion">Version of the JSON schema this profile was written with.</param>
public sealed record Profile(
    string Name,
    IReadOnlyList<Rule> Rules,
    IReadOnlyList<AllowlistEntry> Allowlist,
    int SchemaVersion = Profile.CurrentSchemaVersion)
{
    /// <summary>The schema version written by this build.</summary>
    public const int CurrentSchemaVersion = 1;
}
