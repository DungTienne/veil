using System.Text;

namespace Veil.Core.Model;

/// <summary>A value cell of a spreadsheet row together with the header of its column.</summary>
/// <param name="Header">Text of the column header.</param>
/// <param name="Text">The cell value. Never printed by <see cref="ToString"/>.</param>
public sealed record RowCell(string Header, string Text)
{
    // Overrides the synthesized printing so that Text never leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Header = ").Append(Header)
            .Append(", Text = ***(").Append(Text?.Length ?? 0).Append(')');
        return true;
    }
}
