using System.Globalization;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>How the text of a cell is stored in the file.</summary>
internal enum CellTextKind
{
    /// <summary>The cell holds no text that is scanned (empty, boolean, error, date, formula).</summary>
    None,

    /// <summary>An item of the shared string table, addressed by index.</summary>
    SharedString,

    /// <summary>An inline string (<c>is</c> element, plain or rich).</summary>
    InlineString,

    /// <summary>A string stored directly in the value element (<c>t="str"</c> on a cell without formula).</summary>
    ValueString,

    /// <summary>A number, scanned as the text stored in the file.</summary>
    Number,
}

/// <summary>Reads the scanned text of a non-formula cell. Shared by the reader and the writer so both see the same segments.</summary>
internal static class CellContent
{
    /// <summary>Gets the text of a cell and where it is stored.</summary>
    /// <param name="cell">The cell; formula cells have no text of their own and give <see cref="CellTextKind.None"/>.</param>
    /// <param name="sharedStrings">The shared string table of the workbook.</param>
    /// <param name="dateStyles">The date styles of the workbook (date cells are skipped).</param>
    /// <param name="text">The text, or an empty string when the kind is <see cref="CellTextKind.None"/>.</param>
    /// <param name="sharedIndex">The shared string index when the kind is <see cref="CellTextKind.SharedString"/>, otherwise -1.</param>
    public static CellTextKind TryRead(Cell cell, SharedStringReader sharedStrings, DateStyles dateStyles, out string text, out int sharedIndex)
    {
        text = string.Empty;
        sharedIndex = -1;
        if (cell.CellFormula is not null)
        {
            return CellTextKind.None;
        }

        CellValues? type = cell.DataType?.Value;
        if (type == CellValues.SharedString)
        {
            if (int.TryParse(cell.CellValue?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                && sharedStrings.TryGetText(index, out string shared))
            {
                text = shared;
                sharedIndex = index;
                return CellTextKind.SharedString;
            }

            return CellTextKind.None;
        }

        if (type == CellValues.InlineString)
        {
            if (cell.InlineString is { } inline)
            {
                text = RichText.Read(inline, out _);
                return CellTextKind.InlineString;
            }

            return CellTextKind.None;
        }

        if (type == CellValues.String)
        {
            if (cell.CellValue?.Text is { } value)
            {
                text = value;
                return CellTextKind.ValueString;
            }

            return CellTextKind.None;
        }

        if (type is null || type == CellValues.Number)
        {
            string? number = cell.CellValue?.Text;
            if (!string.IsNullOrEmpty(number) && !dateStyles.IsDate(cell.StyleIndex?.Value ?? 0))
            {
                text = number;
                return CellTextKind.Number;
            }
        }

        // Booleans, errors and ISO dates (and date-formatted numbers above) carry no personal data.
        return CellTextKind.None;
    }
}
