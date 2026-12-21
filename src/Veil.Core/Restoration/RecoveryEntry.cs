using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Restoration;

/// <summary>What a recovery key remembers about one pseudonym: the text it replaced and, for a number or date cell, the cell value.</summary>
/// <param name="Original">
/// The original text of the first finding that got the pseudonym (its first-seen spelling). It is the sensitive value, so it is
/// never printed by <see cref="ToString"/>.
/// </param>
/// <param name="Cell">
/// Set when that finding covered a whole Excel cell that held a number or a date: how the cell stored the value, so a restore
/// can write it back as the same type. Null for text.
/// </param>
public sealed record RecoveryEntry(string Original, OriginalCell? Cell = null)
{
    // Overrides the synthesized printing so that the values never leak through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Original = ***(").Append(Original?.Length ?? 0).Append(')');
        if (Cell is not null)
        {
            builder.Append(", Cell = ").Append(Cell.Kind);
        }

        return true;
    }
}
