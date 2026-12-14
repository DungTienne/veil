namespace Veil.Core.Model;

/// <summary>Creates ids for rules.</summary>
public static class RuleIds
{
    /// <summary>Prefix of the ids of user-defined rules; built-in rules use <c>builtin.</c>.</summary>
    public const string CustomPrefix = "custom.";

    /// <summary>Creates a new, unique id for a user-defined rule, such as <c>custom.0f8fad5bd9cb469fa16570867728950e</c>.</summary>
    public static string NewCustomId() => CustomPrefix + Guid.NewGuid().ToString("N");
}
