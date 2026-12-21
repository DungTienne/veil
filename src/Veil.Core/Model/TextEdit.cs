using System.Text;

namespace Veil.Core.Model;

/// <summary>An approved replacement that a document handler applies to the output document.</summary>
/// <param name="Location">Where the segment to edit lives.</param>
/// <param name="Start">Zero-based start offset within the segment text.</param>
/// <param name="Length">Number of characters to replace.</param>
/// <param name="Replacement">The replacement text. For an export it is already free of sensitive data; for a restore it is the original value.</param>
public sealed record TextEdit(Location Location, int Start, int Length, string Replacement)
{
    /// <summary>
    /// Restore only (plan 24): how an Excel cell stored its value before a code replaced it. The xlsx writer writes the value
    /// back as a number or a date, keeping the style of the cell, when this edit replaces the whole text of a
    /// <see cref="XlsxPart.Cell"/> and is the only edit of that cell; in every other case (and in every other handler) the
    /// <see cref="Replacement"/> text is written. Null for all exports.
    /// </summary>
    public OriginalCell? RestoredCell { get; init; }

    // Overrides the synthesized printing: the replacement of a restore is an original value, so it never reaches a log.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Location = ").Append(Location)
            .Append(", Start = ").Append(Start)
            .Append(", Length = ").Append(Length)
            .Append(", Replacement = ***(").Append(Replacement?.Length ?? 0).Append(')');
        if (RestoredCell is not null)
        {
            builder.Append(", RestoredCell = ").Append(RestoredCell.Kind);
        }

        return true;
    }
}
