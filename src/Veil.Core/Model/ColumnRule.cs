namespace Veil.Core.Model;

/// <summary>Rule that treats every value under a spreadsheet column as sensitive.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="HeaderContains">Text the column header must contain.</param>
public sealed record ColumnRule(string Id, string Name, bool Enabled, RedactionOptions Redaction, string HeaderContains)
    : Rule(Id, Name, Enabled, Redaction);
