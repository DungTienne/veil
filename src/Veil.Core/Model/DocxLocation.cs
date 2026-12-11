namespace Veil.Core.Model;

/// <summary>
/// Location of a piece of text inside a Word document (.docx). Holds data only; display text is built by the UI layer.
/// A story is one flow of paragraphs: the body, one header, one footer, one footnote, one endnote, one comment or the
/// glossary.
/// </summary>
/// <param name="DocumentId">Identifies the document the text belongs to.</param>
/// <param name="Part">The kind of story or part the text lives in.</param>
/// <param name="PartIndex">
/// Tells which story of the kind, zero-based unless noted:
/// <list type="bullet">
/// <item><description><see cref="DocxPart.Body"/> and <see cref="DocxPart.Glossary"/>: always 0.</description></item>
/// <item><description><see cref="DocxPart.Header"/> and <see cref="DocxPart.Footer"/>: <c>3 * section + type</c>, where section is the position of the <c>sectPr</c> that references the part first and type is 0 for the default part, 1 for the first-page part, 2 for the even-page part. A part that no section references gets <c>3 * sectionCount + k</c>, k counting those parts from 0 (headers and footers together).</description></item>
/// <item><description><see cref="DocxPart.Footnote"/> and <see cref="DocxPart.Endnote"/>: the <c>w:id</c> of the note. Separator notes are not read.</description></item>
/// <item><description><see cref="DocxPart.Comment"/>: position of the comment among the comments of the document, in file order.</description></item>
/// <item><description><see cref="DocxPart.Chart"/>, <see cref="DocxPart.SmartArt"/> and <see cref="DocxPart.CustomXml"/>: position of the chart part, SmartArt data part or custom XML part, counted over the parts of the document in the order the reader meets them (the main document, then headers, footers, notes, comments and the glossary).</description></item>
/// </list>
/// </param>
/// <param name="Paragraph">
/// For the stories (body, header, footer, footnote, endnote, comment, glossary): zero-based position of the <c>w:p</c>
/// among all paragraphs of the story, counted in the order they are read. That is document order, except that the
/// paragraphs of a text box follow the paragraph that holds the text box, before the paragraphs after it. Paragraphs of
/// table cells, nested tables and text boxes are counted; empty paragraphs are counted; the <c>mc:Fallback</c> branch of
/// a markup compatibility block is not (its text box repeats the <c>mc:Choice</c> branch). Rows and cells removed by tracked
/// changes are counted, but runs, text boxes and drawings inside tracked deletions are not.
/// For <see cref="DocxPart.Chart"/> and <see cref="DocxPart.SmartArt"/>: zero-based position of the <c>a:p</c> in the
/// part (a chart counts the paragraphs of the chart part, then those of its user shapes). For
/// <see cref="DocxPart.CustomXml"/>: zero-based position of the text node among the text nodes that are not blank.
/// </param>
/// <param name="Content">Which text of the paragraph the segment holds.</param>
/// <param name="Index">
/// Disambiguates several segments of the same paragraph, counted in the order they appear:
/// <list type="bullet">
/// <item><description><see cref="DocxContent.Paragraph"/> and <see cref="DocxContent.DeletedText"/>: 0.</description></item>
/// <item><description><see cref="DocxContent.FieldCode"/>: position of the field among the fields that start in the paragraph (simple fields and complex fields, nested ones counted in order of their start).</description></item>
/// <item><description><see cref="DocxContent.HyperlinkTarget"/> and <see cref="DocxContent.HyperlinkTooltip"/>: position of the <c>w:hyperlink</c> among the hyperlinks of the paragraph (all counted, with or without a scanned target).</description></item>
/// <item><description><see cref="DocxContent.AltDescription"/> and <see cref="DocxContent.AltTitle"/>: position of the drawing object (<c>wp:docPr</c>) among all drawing objects of the story, counted paragraph by paragraph in the order of <paramref name="Paragraph"/>. The segment carries the <paramref name="Paragraph"/> of the paragraph that holds the object.</description></item>
/// </list>
/// For <see cref="DocxPart.Chart"/>, <see cref="DocxPart.SmartArt"/> and <see cref="DocxPart.CustomXml"/> the index is 0.
/// </param>
/// <param name="Cell">
/// The table cell the paragraph sits in (the innermost one), or null for text outside a table. The paragraphs of a text
/// box have no cell even when the text box is anchored in a cell; the paragraphs of a table inside a text box do.
/// </param>
/// <param name="InTextBox">True when the paragraph is inside a text box (<c>w:txbxContent</c>).</param>
public sealed record DocxLocation(
    string DocumentId,
    DocxPart Part,
    int PartIndex,
    int Paragraph,
    DocxContent Content = DocxContent.Paragraph,
    int Index = 0,
    DocxTableCell? Cell = null,
    bool InTextBox = false) : Location(DocumentId);
