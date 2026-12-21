using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Documents.Xlsx;
using Wp = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Puts approved edits back into the XML of a Word paragraph, using the pieces that <see cref="ParagraphText"/> recorded:
/// the text of a paragraph, the instruction of a field, the tooltip of a hyperlink and the alternative text of a drawing.
/// </summary>
internal static class ParagraphEditor
{
    /// <summary>
    /// Applies edits to a text that comes from several nodes. The replacement goes into the node that holds the first
    /// replaced character (its run keeps its format) and the rest of the range is cut from the later nodes. A special
    /// element (a tab, a line break) inside an edited range is removed; when it holds the first character, the replacement
    /// takes its place as text.
    /// </summary>
    /// <param name="text">The text the pieces make up.</param>
    /// <param name="pieces">The nodes of the text in order.</param>
    /// <param name="edits">Edits in text order, offsets counted over <paramref name="text"/>.</param>
    public static void ApplyToPieces(string text, IReadOnlyList<TextPiece> pieces, ResolvedEdit[] edits)
    {
        if (edits.Length == 0 || pieces.Count == 0)
        {
            return;
        }

        var current = new string[pieces.Count];
        for (int i = 0; i < current.Length; i++)
        {
            current[i] = text.Substring(pieces[i].Start, pieces[i].Length);
        }

        string[] updated = TextEdits.ApplyToRuns(current, edits);
        for (int i = 0; i < updated.Length; i++)
        {
            if (!string.Equals(updated[i], current[i], StringComparison.Ordinal))
            {
                SetPieceText(pieces[i].Element, updated[i]);
            }
        }
    }

    /// <summary>Sets the tooltip of a hyperlink.</summary>
    /// <param name="hyperlink">The <c>w:hyperlink</c> element.</param>
    /// <param name="tooltip">The new tooltip.</param>
    public static void SetTooltip(OpenXmlElement hyperlink, string tooltip)
    {
        if (hyperlink is Hyperlink typed)
        {
            typed.Tooltip = tooltip;
        }
        else
        {
            hyperlink.SetAttribute(new OpenXmlAttribute("w", "tooltip", ParagraphText.WordNamespace, tooltip));
        }
    }

    /// <summary>Sets the description or the title of a drawing object.</summary>
    /// <param name="docPr">The <c>wp:docPr</c> element.</param>
    /// <param name="isTitle">True for the title, false for the description.</param>
    /// <param name="value">The new text.</param>
    public static void SetAltText(OpenXmlElement docPr, bool isTitle, string value)
    {
        if (docPr is Wp.DocProperties typed)
        {
            if (isTitle)
            {
                typed.Title = value;
            }
            else
            {
                typed.Description = value;
            }
        }
        else
        {
            docPr.SetAttribute(new OpenXmlAttribute(isTitle ? "title" : "descr", string.Empty, value));
        }
    }

    private static void SetPieceText(OpenXmlElement element, string value)
    {
        switch (element)
        {
            case Text text:
                text.Text = value;
                text.Space = SpaceProcessingModeValues.Preserve;
                return;
            case FieldCode code:
                code.Text = value;
                code.Space = SpaceProcessingModeValues.Preserve;
                return;
            case DeletedText deleted:
                deleted.Text = value;
                deleted.Space = SpaceProcessingModeValues.Preserve;
                return;
            case DeletedFieldCode deletedCode:
                deletedCode.Text = value;
                deletedCode.Space = SpaceProcessingModeValues.Preserve;
                return;
            case SimpleField simple:
                simple.Instruction = value;
                return;
        }

        // Below an unknown element (w:smartTag) the nodes are unknown too and keep no text of their own, so a typed node
        // takes the place of the old one.
        switch (element.LocalName)
        {
            case "t":
                Replace(element, new Text(value) { Space = SpaceProcessingModeValues.Preserve });
                break;
            case "instrText":
                Replace(element, new FieldCode(value) { Space = SpaceProcessingModeValues.Preserve });
                break;
            case "delText":
                Replace(element, new DeletedText(value) { Space = SpaceProcessingModeValues.Preserve });
                break;
            case "delInstrText":
                Replace(element, new DeletedFieldCode(value) { Space = SpaceProcessingModeValues.Preserve });
                break;
            case "fldSimple":
                element.SetAttribute(new OpenXmlAttribute("w", "instr", ParagraphText.WordNamespace, value));
                break;
            default:
                // A tab or a break covered by an edit: gone, unless the replacement starts here.
                if (value.Length > 0)
                {
                    Replace(element, new Text(value) { Space = SpaceProcessingModeValues.Preserve });
                }
                else
                {
                    element.Remove();
                }

                break;
        }
    }

    private static void Replace(OpenXmlElement element, OpenXmlElement replacement)
    {
        element.InsertBeforeSelf(replacement);
        element.Remove();
    }
}
