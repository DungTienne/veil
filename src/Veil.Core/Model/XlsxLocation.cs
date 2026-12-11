namespace Veil.Core.Model;

/// <summary>Location of a piece of text inside an Excel workbook. Holds data only; display text is built by the UI layer.</summary>
/// <param name="DocumentId">Identifies the document the text belongs to.</param>
/// <param name="SheetIndex">Zero-based position of the sheet in the workbook sheet list (hidden sheets included).</param>
/// <param name="SheetName">Name of the sheet.</param>
/// <param name="Part">The kind of place the text lives in.</param>
/// <param name="CellReference">
/// A1-style reference of the cell for <see cref="XlsxPart.Cell"/>, <see cref="XlsxPart.Formula"/>,
/// <see cref="XlsxPart.Note"/> and <see cref="XlsxPart.ThreadedComment"/>; the <c>sqref</c> range of the rule for
/// <see cref="XlsxPart.DataValidation"/>; the <c>ref</c> of the link (a cell or a range) for
/// <see cref="XlsxPart.Hyperlink"/>; null for the other parts.
/// </param>
/// <param name="Index">
/// Disambiguates several segments of the same part and cell, counted in document order:
/// <list type="bullet">
/// <item><description><see cref="XlsxPart.Formula"/>: ordinal of the string literal in the formula, empty literals included.</description></item>
/// <item><description><see cref="XlsxPart.ThreadedComment"/>: ordinal of the comment in the sheet's threaded comment part.</description></item>
/// <item><description><see cref="XlsxPart.HeaderFooter"/>: <c>3 * slot + section</c>, where slot is 0 odd header, 1 odd footer, 2 even header, 3 even footer, 4 first header, 5 first footer, and section is 0 for the left, 1 for the center and 2 for the right part. The segment text is the text of that section without the format and field codes.</description></item>
/// <item><description><see cref="XlsxPart.Drawing"/> and <see cref="XlsxPart.Chart"/>: ordinal of the text paragraph among the drawing (or chart) paragraphs of the sheet.</description></item>
/// <item><description><see cref="XlsxPart.DataValidation"/>: ordinal of the rule in the sheet.</description></item>
/// <item><description><see cref="XlsxPart.Hyperlink"/>: <c>3 * ordinal + kind</c>, where ordinal is the position of the <c>hyperlink</c> element in the sheet (all of them counted) and kind is 0 for the external target (the URI as written in the file), 1 for the tooltip and 2 for the display text.</description></item>
/// <item><description><see cref="XlsxPart.AltText"/>: <c>2 * ordinal + kind</c>, where ordinal is the position of the object (<c>cNvPr</c>) among all objects of the sheet's drawing in document order and kind is 0 for the description (<c>descr</c>) and 1 for the title.</description></item>
/// <item><description><see cref="XlsxPart.SmartArt"/>: ordinal of the text paragraph among the paragraphs of the data parts of the SmartArt graphics of the sheet.</description></item>
/// <item><description>Other parts: 0.</description></item>
/// </list>
/// </param>
public sealed record XlsxLocation(
    string DocumentId,
    int SheetIndex,
    string SheetName,
    XlsxPart Part,
    string? CellReference,
    int Index = 0) : Location(DocumentId);
