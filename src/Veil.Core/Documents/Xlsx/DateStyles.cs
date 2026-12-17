using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Tells which cell styles (<c>cellXfs</c> entries) show their number as a date or time. Such cells hold a serial
/// number that is not personal data, so they are skipped unless the column looks like a birth date (see <see cref="CellContent"/>).
/// </summary>
internal sealed class DateStyles
{
    private readonly bool[] _isDate;

    private DateStyles(bool[] isDate, bool date1904)
    {
        _isDate = isDate;
        Date1904 = date1904;
    }

    /// <summary>True when the workbook counts days from 1904-01-01 (<c>workbookPr date1904</c>) instead of 1900.</summary>
    public bool Date1904 { get; }

    /// <summary>Builds the table from the workbook styles; a workbook without styles has no date style.</summary>
    public static DateStyles Load(WorkbookPart workbookPart)
    {
        ArgumentNullException.ThrowIfNull(workbookPart);

        bool date1904 = workbookPart.Workbook?.WorkbookProperties?.Date1904?.Value ?? false;
        Stylesheet? stylesheet = workbookPart.WorkbookStylesPart?.Stylesheet;
        CellFormats? cellFormats = stylesheet?.CellFormats;
        if (stylesheet is null || cellFormats is null)
        {
            return new DateStyles([], date1904);
        }

        var customDateIds = new HashSet<uint>();
        if (stylesheet.NumberingFormats is { } numberingFormats)
        {
            foreach (NumberingFormat format in numberingFormats.Elements<NumberingFormat>())
            {
                if (format.NumberFormatId?.Value is { } id && IsDateFormatCode(format.FormatCode?.Value))
                {
                    customDateIds.Add(id);
                }
            }
        }

        var isDate = new List<bool>();
        foreach (CellFormat cellFormat in cellFormats.Elements<CellFormat>())
        {
            uint id = cellFormat.NumberFormatId?.Value ?? 0;
            isDate.Add(IsBuiltInDateFormat(id) || customDateIds.Contains(id));
        }

        return new DateStyles([.. isDate], date1904);
    }

    /// <summary>True when the style index shows its number as a date or time.</summary>
    /// <param name="styleIndex">The <c>s</c> attribute of the cell (0 when missing).</param>
    public bool IsDate(uint styleIndex) => styleIndex < (uint)_isDate.Length && _isDate[styleIndex];

    /// <summary>True for the built-in number format ids that are dates or times (including the East Asian and Thai variants).</summary>
    public static bool IsBuiltInDateFormat(uint formatId) =>
        formatId is (>= 14 and <= 22) or (>= 27 and <= 36) or (>= 45 and <= 47) or (>= 50 and <= 58) or (>= 71 and <= 81);

    /// <summary>True when a custom number format code contains a date or time token outside quotes, escapes and bracketed parts.</summary>
    /// <param name="formatCode">The format code, for example <c>dd/mm/yyyy</c>.</param>
    public static bool IsDateFormatCode(string? formatCode)
    {
        if (string.IsNullOrEmpty(formatCode))
        {
            return false;
        }

        bool inQuotes = false;
        for (int i = 0; i < formatCode.Length; i++)
        {
            char current = formatCode[i];
            if (inQuotes)
            {
                inQuotes = current != '"';
                continue;
            }

            switch (current)
            {
                case '"':
                    inQuotes = true;
                    break;
                case '\\' or '_' or '*':
                    // The next character is a literal or a padding character, not a token.
                    i++;
                    break;
                case '[':
                    int close = formatCode.IndexOf(']', i + 1);
                    if (close < 0)
                    {
                        return false;
                    }

                    // [h], [mm], [ss] are elapsed-time tokens; colours, conditions and locales ([$-409]) are not.
                    if (IsElapsedToken(formatCode.AsSpan(i + 1, close - i - 1)))
                    {
                        return true;
                    }

                    i = close;
                    break;
                case 'y' or 'Y' or 'd' or 'D' or 'h' or 'H' or 's' or 'S' or 'm' or 'M':
                    return true;
            }
        }

        return false;
    }

    private static bool IsElapsedToken(ReadOnlySpan<char> token)
    {
        if (token.IsEmpty || token.Length > 2)
        {
            return false;
        }

        char first = char.ToLowerInvariant(token[0]);
        if (first is not ('h' or 'm' or 's'))
        {
            return false;
        }

        return token.Length == 1 || char.ToLowerInvariant(token[1]) == first;
    }
}
