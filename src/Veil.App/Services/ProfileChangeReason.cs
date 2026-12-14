namespace Veil.App.Services;

/// <summary>Why the profile in use changed.</summary>
public enum ProfileChangeReason
{
    /// <summary>Another profile became the one in use (chosen, created, duplicated, imported, or what remained after a delete).</summary>
    Selected,

    /// <summary>The profile in use was changed (rules, allowlist, name or restored to the default).</summary>
    Edited,
}
