using System.Globalization;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>How the text of a cell is stored in the file.</summary>
internal enum CellTextKind
{
    /// <summary>The cell holds no text that is scanned (empty, boolean, error, ISO date, time, formula).</summary>
    None,

    /// <summary>An item of the shared string table, addressed by index.</summary>
    SharedString,

    /// <summary>An inline string (<c>is</c> element, plain or rich).</summary>
    InlineString,

    /// <summary>A string stored directly in the value element (<c>t="str"</c> on a cell without formula).</summary>
    ValueString,

    /// <summary>A number, scanned as the text stored in the file.</summary>
    Number,

    /// <summary>
    /// A date-formatted number that is a calendar date, read as <c>dd/MM/yyyy</c>. Only the columns that look like a birth
    /// date are scanned; every other caller treats it like <see cref="None"/>.
    /// </summary>
    Date,
}

/// <summary>Reads the scanned text of a non-formula cell. Shared by the reader and the writer so both see the same segments.</summary>
internal static class CellContent
{
    // Serials below 1 are times of day. The upper bound keeps every date inside DateTime.
    private const double MinSerial = 1;
    private const double MaxSerial = 2_900_000;
    private const int FakeLeapDaySerial = 60;

    /// <summary>Gets the text of a cell and where it is stored.</summary>
    /// <param name="cell">The cell; formula cells have no text of their own and give <see cref="CellTextKind.None"/>.</param>
    /// <param name="sharedStrings">The shared string table of the workbook.</param>
    /// <param name="dateStyles">The date styles and date system of the workbook.</param>
    /// <param name="text">
    /// The text, or an empty string when the kind is <see cref="CellTextKind.None"/> (or <see cref="CellTextKind.Date"/> while
    /// <paramref name="formatDates"/> is <see langword="false"/>).
    /// </param>
    /// <param name="sharedIndex">The shared string index when the kind is <see cref="CellTextKind.SharedString"/>, otherwise -1.</param>
    /// <param name="formatDates">
    /// When <see langword="false"/> a date cell is still recognised (<see cref="CellTextKind.Date"/>) but its text is not built;
    /// use <see cref="TryFormatDate"/> for the cells that are really needed.
    /// </param>
    public static CellTextKind TryRead(
        Cell cell, SharedStringReader sharedStrings, DateStyles dateStyles, out string text, out int sharedIndex, bool formatDates = true)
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
            if (string.IsNullOrEmpty(number))
            {
                return CellTextKind.None;
            }

            if (!dateStyles.IsDate(cell.StyleIndex?.Value ?? 0))
            {
                text = number;
                return CellTextKind.Number;
            }

            // A time of day or an impossible serial is not a calendar date and stays unscanned.
            if (TryGetDate(number, dateStyles.Date1904, out DateTime date))
            {
                if (formatDates)
                {
                    text = FormatDate(date);
                }

                return CellTextKind.Date;
            }
        }

        // Booleans, errors, ISO dates and times carry no personal data.
        return CellTextKind.None;
    }

    /// <summary>Builds the <c>dd/MM/yyyy</c> text of a date cell.</summary>
    /// <param name="cell">A cell that <see cref="TryRead"/> reported as <see cref="CellTextKind.Date"/>.</param>
    /// <param name="dateStyles">The date system of the workbook.</param>
    /// <param name="text">The date text.</param>
    /// <returns><see langword="false"/> when the cell holds no calendar date.</returns>
    public static bool TryFormatDate(Cell cell, DateStyles dateStyles, out string text)
    {
        if (cell.CellValue?.Text is { Length: > 0 } serial && TryGetDate(serial, dateStyles.Date1904, out DateTime date))
        {
            text = FormatDate(date);
            return true;
        }

        text = string.Empty;
        return false;
    }

    private static string FormatDate(DateTime date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    // The serial is days since the epoch of the date system; the fraction is the time of day and is dropped.
    private static bool TryGetDate(string serial, bool date1904, out DateTime date)
    {
        date = default;
        if (!double.TryParse(serial, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value) || value < MinSerial || value >= MaxSerial)
        {
            return false;
        }

        int days = (int)Math.Floor(value);
        if (date1904)
        {
            date = new DateTime(1904, 1, 1).AddDays(days);
            return true;
        }

        // Excel 1900 system: serial 1 is 1900-01-01, and serial 60 is the 1900-02-29 that never existed.
        if (days == FakeLeapDaySerial)
        {
            return false;
        }

        date = (days < FakeLeapDaySerial ? new DateTime(1899, 12, 31) : new DateTime(1899, 12, 30)).AddDays(days);
        return true;
    }
}
