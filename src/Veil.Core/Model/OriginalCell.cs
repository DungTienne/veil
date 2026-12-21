using System.Text;

namespace Veil.Core.Model;

/// <summary>The kind of non-text value an Excel cell held before its text was replaced.</summary>
public enum OriginalCellKind
{
    /// <summary>A number (the cell was stored as <c>t="n"</c> or without a type and without a date format).</summary>
    Number,

    /// <summary>A calendar date (a number with a date format), stored as its serial number.</summary>
    Date,
}

/// <summary>
/// How an Excel cell stored its value when that value was a number or a date, so that a later restore can write the
/// same value back instead of text (plan 24). Only set when a finding covers the whole cell.
/// </summary>
/// <param name="Kind">Whether the cell held a number or a date.</param>
/// <param name="RawValue">
/// The value exactly as it was in the cell XML (<c>&lt;v&gt;</c>): the number, or the date serial including any time of day.
/// It is the sensitive value, so it is never printed by <see cref="ToString"/>.
/// </param>
public sealed record OriginalCell(OriginalCellKind Kind, string RawValue)
{
    // Overrides the synthesized printing so that RawValue never leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Kind = ").Append(Kind).Append(", RawValue = ***(").Append(RawValue?.Length ?? 0).Append(')');
        return true;
    }
}
