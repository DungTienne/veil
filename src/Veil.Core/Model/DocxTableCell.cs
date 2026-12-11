namespace Veil.Core.Model;

/// <summary>The cell of a Word table that a paragraph sits in. Holds data only; display text is built by the UI layer.</summary>
/// <param name="Table">
/// Zero-based ordinal of the table among all tables of the story (a table inside a cell counts too), in the order the
/// tables start in the document: an outer table comes before the tables nested in it.
/// </param>
/// <param name="Row">Zero-based row of the table, rows removed by tracked changes included.</param>
/// <param name="Column">
/// Zero-based column on the grid of the table: the sum of the <c>gridSpan</c> of the cells before it, after the
/// skipped grid columns of the row (<c>gridBefore</c>). A merged cell takes its first grid column.
/// </param>
public readonly record struct DocxTableCell(int Table, int Row, int Column);
