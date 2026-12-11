using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Reads the text of a spreadsheet string item (<c>si</c> in the shared string table, <c>is</c> of an inline string,
/// <c>text</c> of a note): a plain <c>t</c> element, or the concatenation of the <c>t</c> of every run.
/// </summary>
/// <remarks>Phonetic runs (<c>rPh</c>, furigana) are not part of the visible text and are ignored.</remarks>
internal static class RichText
{
    /// <summary>Returns the visible text of the item.</summary>
    /// <param name="item">A shared string item, inline string or note text.</param>
    /// <param name="hasRuns">True when the item is made of formatted runs (<c>r</c>) rather than a plain <c>t</c>.</param>
    public static string Read(OpenXmlElement item, out bool hasRuns)
    {
        hasRuns = false;
        string? first = null;
        StringBuilder? builder = null;

        for (OpenXmlElement? child = item.FirstChild; child is not null; child = child.NextSibling())
        {
            string? piece;
            if (child is Text text)
            {
                piece = text.Text;
            }
            else if (child is Run run)
            {
                hasRuns = true;
                piece = run.Text?.Text;
            }
            else
            {
                continue;
            }

            if (string.IsNullOrEmpty(piece))
            {
                continue;
            }

            if (first is null)
            {
                first = piece;
            }
            else
            {
                builder ??= new StringBuilder(first);
                builder.Append(piece);
            }
        }

        return builder?.ToString() ?? first ?? string.Empty;
    }
}
