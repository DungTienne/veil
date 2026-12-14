using System.Text;

namespace Veil.Core.Model;

/// <summary>
/// The text right around a finding, cut from the segment it was found in. It is kept in memory only, to show the user
/// where a value stands; the value itself is not part of it. Line breaks and tabs are already replaced by one space.
/// </summary>
/// <param name="Before">Text just before the value, without leading or trailing whitespace; may be empty.</param>
/// <param name="After">Text just after the value, without leading or trailing whitespace; may be empty.</param>
/// <param name="CutBefore">True when the segment has more text before <paramref name="Before"/>.</param>
/// <param name="CutAfter">True when the segment has more text after <paramref name="After"/>.</param>
public sealed record FindingContext(string Before, string After, bool CutBefore = false, bool CutAfter = false)
{
    // Overrides the synthesized printing so that the surrounding text never leaks through logs or debugger output.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Before = ***(").Append(Before?.Length ?? 0).Append(')')
            .Append(", After = ***(").Append(After?.Length ?? 0).Append(')')
            .Append(", CutBefore = ").Append(CutBefore)
            .Append(", CutAfter = ").Append(CutAfter);
        return true;
    }
}
