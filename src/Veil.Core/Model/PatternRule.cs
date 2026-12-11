namespace Veil.Core.Model;

/// <summary>Rule that matches a pattern: a regular expression or a simple mask where <c>#</c> is a digit and <c>A</c> a letter.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="Pattern">The pattern text.</param>
/// <param name="IsRegex">True if <paramref name="Pattern"/> is a regular expression, false if it is a simple mask.</param>
public sealed record PatternRule(string Id, string Name, bool Enabled, RedactionOptions Redaction, string Pattern, bool IsRegex)
    : Rule(Id, Name, Enabled, Redaction);
