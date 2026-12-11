namespace Veil.Core.Model;

/// <summary>Rule that switches on a built-in detector. The UI looks up the display name from resources by <see cref="Kind"/>.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Name of the rule (the kind name by default).</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="Kind">Which built-in detector this rule controls.</param>
public sealed record BuiltInRule(string Id, string Name, bool Enabled, RedactionOptions Redaction, FindingKind Kind)
    : Rule(Id, Name, Enabled, Redaction);
