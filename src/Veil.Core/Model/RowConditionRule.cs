namespace Veil.Core.Model;

/// <summary>Rule that selects spreadsheet rows whose cell in a given column holds a given value.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How matched values are replaced.</param>
/// <param name="ColumnHeader">Header of the column to test.</param>
/// <param name="Value">The cell value that selects a row.</param>
public sealed record RowConditionRule(
    string Id,
    string Name,
    bool Enabled,
    RedactionOptions Redaction,
    string ColumnHeader,
    string Value) : Rule(Id, Name, Enabled, Redaction);
