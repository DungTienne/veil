using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;
using A = DocumentFormat.OpenXml.Drawing;

namespace Veil.Core.Documents.Xlsx;

/// <summary>Applies edits to the text elements of strings held in the XML tree: spreadsheet string items and DrawingML paragraphs.</summary>
internal static class StringItemEditor
{
    /// <summary>
    /// Edits a spreadsheet string item (<c>si</c>, <c>is</c> or note <c>text</c>): the plain <c>t</c> or the runs. Phonetic
    /// runs are removed because they would still spell the old text.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="edits">Edits in text order, offsets counted over the visible text (see <see cref="RichText"/>).</param>
    public static void Apply(OpenXmlCompositeElement item, ResolvedEdit[] edits)
    {
        var elements = new List<Text>();
        for (OpenXmlElement? child = item.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child is Text text)
            {
                elements.Add(text);
            }
            else if (child is Run { Text: { } runText })
            {
                elements.Add(runText);
            }
        }

        string[] current = new string[elements.Count];
        for (int i = 0; i < current.Length; i++)
        {
            current[i] = elements[i].Text ?? string.Empty;
        }

        string[] updated = TextEdits.ApplyToRuns(current, edits);
        for (int i = 0; i < updated.Length; i++)
        {
            elements[i].Text = updated[i];
            elements[i].Space = SpaceProcessingModeValues.Preserve;
        }

        item.RemoveAllChildren<PhoneticRun>();
        item.RemoveAllChildren<PhoneticProperties>();
    }

    /// <summary>Edits a DrawingML paragraph: the runs and fields that <see cref="PartTextReader.GetParagraphText"/> reads.</summary>
    /// <param name="paragraph">The <c>a:p</c> element.</param>
    /// <param name="edits">Edits in text order, offsets counted over the paragraph text.</param>
    public static void Apply(A.Paragraph paragraph, ResolvedEdit[] edits)
    {
        var elements = new List<A.Text>();
        for (OpenXmlElement? child = paragraph.FirstChild; child is not null; child = child.NextSibling())
        {
            A.Text? text = child switch
            {
                A.Run run => run.Text,
                A.Field field => field.Text,
                _ => null,
            };

            if (text is not null)
            {
                elements.Add(text);
            }
        }

        string[] current = new string[elements.Count];
        for (int i = 0; i < current.Length; i++)
        {
            current[i] = elements[i].Text ?? string.Empty;
        }

        string[] updated = TextEdits.ApplyToRuns(current, edits);
        for (int i = 0; i < updated.Length; i++)
        {
            elements[i].Text = updated[i];
        }
    }

    /// <summary>Replaces the whole text of a DrawingML paragraph (used to mirror an edit into a copy of the paragraph).</summary>
    /// <param name="paragraph">The <c>a:p</c> element.</param>
    /// <param name="replacement">The new text.</param>
    public static void Replace(A.Paragraph paragraph, string replacement)
    {
        string old = PartTextReader.GetParagraphText(paragraph);
        Apply(paragraph, [new ResolvedEdit(0, old.Length, replacement)]);
    }
}
