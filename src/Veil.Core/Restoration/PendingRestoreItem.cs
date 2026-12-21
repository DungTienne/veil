using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Restoration;

/// <summary>A code the AI bent that waits for the user: restore it or leave it. It holds no original value.</summary>
/// <param name="Id">Names the item in <see cref="RestoreChoices.Only"/>.</param>
/// <param name="Location">Where the code stands in the file (a cell, a paragraph...), for display.</param>
/// <param name="InputStart">Offset of the code in the text of its segment.</param>
/// <param name="InputLength">Length of the code as written.</param>
/// <param name="MatchedText">The code as written, for example <c>SDT 001</c>.</param>
/// <param name="Pseudonym">The pseudonym it stands for, with brackets.</param>
/// <param name="Context">The text around the code, at most 40 characters on each side; it is text of the AI file.</param>
public sealed record PendingRestoreItem(
    FuzzyItemId Id,
    Location Location,
    int InputStart,
    int InputLength,
    string MatchedText,
    string Pseudonym,
    FindingContext Context)
{
    // Overrides the synthesized printing: the text around the code is document text.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("FileIndex = ").Append(Id.FileIndex)
            .Append(", InputStart = ").Append(InputStart)
            .Append(", Pseudonym = ").Append(Pseudonym);
        return true;
    }
}
