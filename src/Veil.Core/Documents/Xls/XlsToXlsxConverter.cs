using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents.Xlsx;
using Edr = ExcelDataReader;

namespace Veil.Core.Documents.Xls;

/// <summary>
/// Builds an .xlsx workbook, in memory, from the cells and layout that ExcelDataReader reads out of an .xls file, so the
/// reading and writing code of the xlsx handler can be used for .xls files too.
/// </summary>
/// <remarks>
/// Kept: sheet names and order, hidden and very hidden sheets, the active sheet, cell values (text, numbers, booleans,
/// dates and times, error codes), number formats, horizontal and vertical alignment and indent, merged cells, column widths,
/// hidden columns, row heights, hidden rows and header/footer text. A formula keeps only its result. Not kept: fonts, colours,
/// borders, wrap text (ExcelDataReader does not expose it), comments, drawings, hyperlinks, validation, names, charts, macros
/// and the document properties. The result for one input is always the same (same cells, same order), so locations found
/// while reading stay valid when the file is converted again to write it.
/// </remarks>
internal sealed class XlsToXlsxConverter
{
    private const string EncryptionInfoStream = "EncryptionInfo";
    private const string WorkbookStream = "Workbook";
    private const string BookStream = "Book";

    // ExcelDataReader reports this width for a column the file does not size, and 15 points for a row it does not size.
    private const double DefaultColumnWidth = 8.43;
    private const double DefaultRowHeight = 15;
    private const double Tolerance = 0.01;

    // The width Excel itself writes for a default column; used for a hidden column so that unhiding it gives a normal one.
    private const double HiddenColumnWidth = 9.140625;
    private const int FirstCustomFormatId = 164;
    private const int CancellationCheckInterval = 256;
    private const int CalendarBugSerial = 61;

    private readonly Dictionary<string, int> _stringIndexes = new(StringComparer.Ordinal);
    private readonly List<string> _strings = [];
    private int _stringCellCount;

    private readonly Dictionary<StyleKey, int> _styleIndexes = [];
    private readonly List<StyleKey> _styles = [];

    // ExcelDataReader format index -> id of the numFmt in the new workbook (built-in ids are kept as they are).
    private readonly Dictionary<int, int> _formatIds = [];
    private readonly Dictionary<string, int> _customFormatIds = new(StringComparer.Ordinal);
    private readonly List<string> _customFormats = [];

    static XlsToXlsxConverter()
    {
        // BIFF5 files and some BIFF8 ones store text in a Windows code page (for example 1258 for Vietnamese).
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private XlsToXlsxConverter()
    {
        var general = new StyleKey(0, Edr.HorizontalAlignment.General, Edr.VerticalAlignment.Bottom, 0);
        _styles.Add(general);
        _styleIndexes[general] = 0;
    }

    /// <summary>Converts an .xls workbook to an .xlsx package held in memory.</summary>
    /// <param name="xls">A readable, seekable stream with the .xls file; it is not closed and its position is not restored.</param>
    /// <param name="ct">Cancels the operation; checked every few hundred rows.</param>
    /// <returns>A stream at position 0 with the .xlsx package (the caller disposes it).</returns>
    /// <exception cref="DocumentReadException">
    /// The file needs a password (<see cref="FileErrorCode.PasswordProtected"/>), is another format
    /// (<see cref="FileErrorCode.UnsupportedFormat"/>) or is damaged (<see cref="FileErrorCode.Corrupted"/>).
    /// </exception>
    public static MemoryStream Convert(Stream xls, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(xls);

        ThrowIfNotBinaryWorkbook(xls);
        try
        {
            return new XlsToXlsxConverter().Run(xls, ct);
        }
        catch (Edr.Exceptions.InvalidPasswordException ex)
        {
            throw new DocumentReadException(FileErrorCode.PasswordProtected, "The file is encrypted and needs a password.", ex);
        }
        catch (Exception ex) when (IsDamage(ex))
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid workbook.", ex);
        }
    }

    /// <summary>
    /// Makes text safe for an XML text node the way Excel does: a character that XML cannot hold becomes <c>_xHHHH_</c>, and a
    /// text that already contains such a sequence gets its underscore written as <c>_x005F_</c> so it is not read as one.
    /// </summary>
    /// <param name="text">The text of a cell or of a header/footer.</param>
    internal static string EncodeXmlText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int first = IndexOfSpecial(text);
        if (first < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 16);
        builder.Append(text, 0, first);
        for (int i = first; i < text.Length; i++)
        {
            char current = text[i];
            if (current == '_' && IsEscapeSequence(text, i))
            {
                builder.Append("_x005F_");
            }
            else if (char.IsHighSurrogate(current) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(current).Append(text[++i]);
            }
            else if (IsXmlChar(current))
            {
                builder.Append(current);
            }
            else
            {
                builder.Append("_x").Append(((int)current).ToString("X4", CultureInfo.InvariantCulture)).Append('_');
            }
        }

        return builder.ToString();
    }

    private static bool IsDamage(Exception exception) =>
        exception is Edr.Exceptions.ExcelReaderException or IOException or InvalidDataException or FormatException
            or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException or KeyNotFoundException
            or InvalidCastException or NullReferenceException or NotSupportedException;

    // Tells a workbook of another format (an xlsx or a Word file with the extension changed) from a damaged .xls before the
    // reader runs: its error messages would be the same for both.
    private static void ThrowIfNotBinaryWorkbook(Stream stream)
    {
        Span<byte> signature = stackalloc byte[8];
        stream.Position = 0;
        int read = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
        stream.Position = 0;

        // "PK" starts every zip local header (PK\x03\x04) and an empty zip (PK\x05\x06).
        if (read >= 2 && signature[0] == (byte)'P' && signature[1] == (byte)'K')
        {
            throw new DocumentReadException(FileErrorCode.UnsupportedFormat, "The file is not an .xls workbook.");
        }

        if (read != signature.Length || !signature.SequenceEqual(CompoundFile.Signature))
        {
            return;
        }

        // An encrypted .xlsx is a compound file with an EncryptionInfo stream.
        if (CompoundFile.HasStream(stream, EncryptionInfoStream))
        {
            throw new DocumentReadException(FileErrorCode.PasswordProtected, "The file is encrypted and needs a password.");
        }

        // Another compound file (a Word document, for instance) has no workbook stream. A damaged directory also shows
        // no stream, so only a directory that can be read at all counts as proof of another format.
        bool hasWorkbook = CompoundFile.HasStream(stream, WorkbookStream) || CompoundFile.HasStream(stream, BookStream);
        if (!hasWorkbook && CompoundFile.HasAnyStream(stream))
        {
            throw new DocumentReadException(FileErrorCode.UnsupportedFormat, "The file is not an .xls workbook.");
        }
    }

    private MemoryStream Run(Stream xls, CancellationToken ct)
    {
        xls.Position = 0;
        using Edr.IExcelDataReader reader = Edr.ExcelReaderFactory.CreateBinaryReader(xls, new Edr.ExcelReaderConfiguration { LeaveOpen = true });

        List<SheetPlan> sheets = PlanSheets(reader);
        reader.Reset();

        var output = new MemoryStream();
        try
        {
            using (var document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook))
            {
                WorkbookPart workbookPart = document.AddWorkbookPart();
                var sheetElements = new List<Sheet>(sheets.Count);
                bool hasResults = reader.ResultsCount > 0;
                for (int i = 0; i < sheets.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    WorksheetPart worksheetPart = workbookPart.AddNewPart<WorksheetPart>("rId" + (i + 1).ToString(CultureInfo.InvariantCulture));
                    if (hasResults)
                    {
                        WriteSheet(reader, worksheetPart, sheets[i].IsActive, ct);
                        if (i + 1 < sheets.Count)
                        {
                            reader.NextResult();
                        }
                    }
                    else
                    {
                        WriteEmptySheet(worksheetPart, sheets[i].IsActive);
                    }

                    sheetElements.Add(new Sheet
                    {
                        Name = sheets[i].Name,
                        SheetId = (uint)(i + 1),
                        Id = workbookPart.GetIdOfPart(worksheetPart),
                        State = sheets[i].State,
                    });
                }

                int activeTab = Math.Max(0, sheets.FindIndex(static sheet => sheet.IsActive));
                workbookPart.Workbook = new Workbook(
                    new BookViews(new WorkbookView { ActiveTab = (uint)activeTab }),
                    new Sheets(sheetElements));
                workbookPart.Workbook.Save();

                WriteStyles(workbookPart, "rId" + (sheets.Count + 1).ToString(CultureInfo.InvariantCulture));
                WriteSharedStrings(workbookPart, "rId" + (sheets.Count + 2).ToString(CultureInfo.InvariantCulture));
            }

            output.Position = 0;
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    // The visible state and the active sheet are needed before the first sheet is written (the active one carries a
    // selected tab), so the sheets are listed in a first pass over the names only.
    private static List<SheetPlan> PlanSheets(Edr.IExcelDataReader reader)
    {
        var sheets = new List<SheetPlan>();
        if (reader.ResultsCount > 0)
        {
            do
            {
                SheetStateValues? state = reader.VisibleState?.ToUpperInvariant() switch
                {
                    "HIDDEN" => SheetStateValues.Hidden,
                    "VERYHIDDEN" => SheetStateValues.VeryHidden,
                    _ => null,
                };
                sheets.Add(new SheetPlan(reader.Name, state, reader.IsActiveSheet));
            }
            while (reader.NextResult());
        }
        else
        {
            // A workbook has at least one sheet; a file with only chart sheets gives an empty one.
            sheets.Add(new SheetPlan("Sheet1", null, false));
        }

        // The active sheet must be a visible one, and at least one sheet must be visible, or Excel asks to repair the file.
        int active = sheets.FindIndex(static sheet => sheet.IsActive && sheet.State is null);
        if (active < 0)
        {
            active = sheets.FindIndex(static sheet => sheet.State is null);
        }

        if (active < 0)
        {
            active = 0;
        }

        for (int i = 0; i < sheets.Count; i++)
        {
            SheetPlan sheet = sheets[i];
            sheets[i] = sheet with { IsActive = i == active, State = i == active ? null : sheet.State };
        }

        return sheets;
    }

    private static void WriteEmptySheet(WorksheetPart part, bool isActive)
    {
        using OpenXmlWriter writer = OpenXmlWriter.Create(part);
        writer.WriteStartElement(new Worksheet());
        WriteSheetViews(writer, isActive);
        writer.WriteStartElement(new SheetData());
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteSheetViews(OpenXmlWriter writer, bool isActive)
    {
        if (isActive)
        {
            writer.WriteElement(new SheetViews(new SheetView { TabSelected = true, WorkbookViewId = 0U }));
        }
    }

    private void WriteSheet(Edr.IExcelDataReader reader, WorksheetPart part, bool isActive, CancellationToken ct)
    {
        int columnCount = reader.FieldCount;
        using OpenXmlWriter writer = OpenXmlWriter.Create(part);
        writer.WriteStartElement(new Worksheet());
        WriteSheetViews(writer, isActive);
        WriteColumns(reader, writer, columnCount);

        writer.WriteStartElement(new SheetData());
        var cells = new List<Cell>();
        int rowIndex = 0;
        while (reader.Read())
        {
            if (rowIndex % CancellationCheckInterval == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            WriteRow(reader, writer, cells, rowIndex, columnCount);
            rowIndex++;
        }

        writer.WriteEndElement();

        WriteMergeCells(reader, writer);
        WriteHeaderFooter(reader, writer);
        writer.WriteEndElement();
    }

    private static void WriteColumns(Edr.IExcelDataReader reader, OpenXmlWriter writer, int columnCount)
    {
        List<Column>? columns = null;
        int index = 0;
        while (index < columnCount)
        {
            double width = reader.GetColumnWidth(index);
            bool hidden = width < Tolerance;
            if (!hidden && Math.Abs(width - DefaultColumnWidth) < Tolerance)
            {
                index++;
                continue;
            }

            // Neighbours with the same width share one element.
            int end = index + 1;
            while (end < columnCount && SameWidth(width, reader.GetColumnWidth(end)))
            {
                end++;
            }

            var column = new Column
            {
                Min = (uint)(index + 1),
                Max = (uint)end,
                Width = hidden ? HiddenColumnWidth : width,
                CustomWidth = true,
            };
            if (hidden)
            {
                column.Hidden = true;
            }

            (columns ??= []).Add(column);
            index = end;
        }

        if (columns is not null)
        {
            writer.WriteElement(new Columns(columns));
        }
    }

    private static bool SameWidth(double first, double second) =>
        Math.Abs(first - second) < Tolerance || (first < Tolerance && second < Tolerance);

    private void WriteRow(Edr.IExcelDataReader reader, OpenXmlWriter writer, List<Cell> cells, int rowIndex, int columnCount)
    {
        uint rowNumber = (uint)(rowIndex + 1);
        cells.Clear();
        for (int column = 0; column < columnCount; column++)
        {
            Cell? cell = CreateCell(reader, column, rowNumber);
            if (cell is not null)
            {
                cells.Add(cell);
            }
        }

        double height = reader.RowHeight;
        bool hidden = height < Tolerance;
        bool customHeight = !hidden && Math.Abs(height - DefaultRowHeight) >= Tolerance;
        if (cells.Count == 0 && !hidden && !customHeight)
        {
            return;
        }

        var row = new Row { RowIndex = rowNumber };
        if (customHeight)
        {
            row.Height = height;
            row.CustomHeight = true;
        }

        if (hidden)
        {
            row.Hidden = true;
        }

        writer.WriteStartElement(row);
        foreach (Cell cell in cells)
        {
            writer.WriteElement(cell);
        }

        writer.WriteEndElement();
    }

    // Returns null for a cell with no value. Formulas are not stored: the reader gives the result as a plain value.
    private Cell? CreateCell(Edr.IExcelDataReader reader, int column, uint rowNumber)
    {
        Edr.CellError? error = reader.GetCellError(column);
        object? value = error is null ? reader.GetValue(column) : null;
        string? content;
        CellValues? type;
        switch (value)
        {
            case null when error is not null:
                content = ErrorText(error.Value);
                type = CellValues.Error;
                break;
            case null:
                return null;
            case string text:
                if (text.Length == 0)
                {
                    return null;
                }

                content = AddString(text).ToString(CultureInfo.InvariantCulture);
                type = CellValues.SharedString;
                break;
            case bool flag:
                content = flag ? "1" : "0";
                type = CellValues.Boolean;
                break;
            default:
                content = NumberText(value);
                if (content is null)
                {
                    return null;
                }

                type = null;
                break;
        }

        var cell = new Cell
        {
            CellReference = CellReferences.Build(column, (int)rowNumber),
            CellValue = new CellValue(content),
        };
        int style = GetStyleIndex(reader, column);
        if (style > 0)
        {
            cell.StyleIndex = (uint)style;
        }

        if (type is { } dataType)
        {
            cell.DataType = dataType;
        }

        return cell;
    }

    private static string ErrorText(Edr.CellError error) => error switch
    {
        Edr.CellError.NULL => "#NULL!",
        Edr.CellError.DIV0 => "#DIV/0!",
        Edr.CellError.VALUE => "#VALUE!",
        Edr.CellError.REF => "#REF!",
        Edr.CellError.NAME => "#NAME?",
        Edr.CellError.NUM => "#NUM!",
        _ => "#N/A",
    };

    // Dates and times are written as the serial number Excel stores; the number format makes them show as dates.
    private static string? NumberText(object value)
    {
        double number;
        switch (value)
        {
            case double plain:
                number = plain;
                break;
            case DateTime date:
                number = ToSerial(date);
                break;
            case TimeSpan time:
                number = time.TotalDays;
                break;
            case IConvertible convertible:
                number = convertible.ToDouble(CultureInfo.InvariantCulture);
                break;
            default:
                return null;
        }

        // "R" gives the shortest text that reads back as the same double.
        return double.IsFinite(number) ? number.ToString("R", CultureInfo.InvariantCulture) : null;
    }

    // ExcelDataReader maps serial numbers below 61 one day later (Excel counts a 29 February 1900 that never existed), and
    // times without a date to 31 December 1899. This undoes that so a serial number reads back the same.
    private static double ToSerial(DateTime date)
    {
        double serial = date.ToOADate();
        return serial < CalendarBugSerial ? serial - 1 : serial;
    }

    private int AddString(string text)
    {
        _stringCellCount++;
        if (!_stringIndexes.TryGetValue(text, out int index))
        {
            index = _strings.Count;
            _stringIndexes[text] = index;
            _strings.Add(text);
        }

        return index;
    }

    private int GetStyleIndex(Edr.IExcelDataReader reader, int column)
    {
        Edr.CellStyle? style = reader.GetCellStyle(column);
        var key = new StyleKey(
            GetFormatId(reader, column),
            style?.HorizontalAlignment ?? Edr.HorizontalAlignment.General,
            style?.VerticalAlignment ?? Edr.VerticalAlignment.Bottom,
            style?.IndentLevel ?? 0);
        if (!_styleIndexes.TryGetValue(key, out int index))
        {
            index = _styles.Count;
            _styles.Add(key);
            _styleIndexes[key] = index;
        }

        return index;
    }

    private int GetFormatId(Edr.IExcelDataReader reader, int column)
    {
        int formatIndex = reader.GetNumberFormatIndex(column);
        if (formatIndex <= 0)
        {
            return 0;
        }

        if (_formatIds.TryGetValue(formatIndex, out int known))
        {
            return known;
        }

        int id;
        if (IsBuiltInFormat(formatIndex))
        {
            id = formatIndex;
        }
        else
        {
            // Formats the file defines itself (and the locale-dependent ids that are not the same in every Excel) travel as text.
            string? format = reader.GetNumberFormatString(column, CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(format) || string.Equals(format, "General", StringComparison.OrdinalIgnoreCase))
            {
                id = 0;
            }
            else if (!_customFormatIds.TryGetValue(format, out id))
            {
                id = FirstCustomFormatId + _customFormats.Count;
                _customFormatIds[format] = id;
                _customFormats.Add(format);
            }
        }

        _formatIds[formatIndex] = id;
        return id;
    }

    // The ids that mean the same in every Excel (ECMA-376 18.8.30): not the currency (5-8) and locale-bound ones.
    private static bool IsBuiltInFormat(int id) => id is (>= 1 and <= 4) or (>= 9 and <= 22) or (>= 37 and <= 40) or (>= 45 and <= 49);

    private static void WriteMergeCells(Edr.IExcelDataReader reader, OpenXmlWriter writer)
    {
        Edr.CellRange[]? ranges = reader.MergeCells;
        if (ranges is null || ranges.Length == 0)
        {
            return;
        }

        var merges = new List<MergeCell>(ranges.Length);
        foreach (Edr.CellRange range in ranges)
        {
            bool valid = range.FromColumn >= 0 && range.FromRow >= 0 && range.ToColumn >= range.FromColumn && range.ToRow >= range.FromRow
                && (range.ToColumn > range.FromColumn || range.ToRow > range.FromRow);
            if (valid)
            {
                string first = CellReferences.Build(range.FromColumn, range.FromRow + 1);
                string last = CellReferences.Build(range.ToColumn, range.ToRow + 1);
                merges.Add(new MergeCell { Reference = first + ":" + last });
            }
        }

        if (merges.Count > 0)
        {
            writer.WriteElement(new MergeCells(merges) { Count = (uint)merges.Count });
        }
    }

    private static void WriteHeaderFooter(Edr.IExcelDataReader reader, OpenXmlWriter writer)
    {
        Edr.HeaderFooter? source = reader.HeaderFooter;
        if (source is null)
        {
            return;
        }

        var element = new HeaderFooter();
        bool any = false;
        any |= TryAdd(element, source.OddHeader, static text => new OddHeader(text));
        any |= TryAdd(element, source.OddFooter, static text => new OddFooter(text));
        any |= TryAdd(element, source.EvenHeader, static text => new EvenHeader(text));
        any |= TryAdd(element, source.EvenFooter, static text => new EvenFooter(text));
        any |= TryAdd(element, source.FirstHeader, static text => new FirstHeader(text));
        any |= TryAdd(element, source.FirstFooter, static text => new FirstFooter(text));
        if (!any)
        {
            return;
        }

        if (source.HasDifferentOddEven)
        {
            element.DifferentOddEven = true;
        }

        if (source.HasDifferentFirst)
        {
            element.DifferentFirst = true;
        }

        writer.WriteElement(element);
    }

    private static bool TryAdd(HeaderFooter parent, string? text, Func<string, OpenXmlElement> create)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        parent.Append(create(EncodeXmlText(text)));
        return true;
    }

    private void WriteStyles(WorkbookPart workbookPart, string relationshipId)
    {
        var stylesPart = workbookPart.AddNewPart<WorkbookStylesPart>(relationshipId);
        var formats = new CellFormats { Count = (uint)_styles.Count };
        foreach (StyleKey key in _styles)
        {
            var format = new CellFormat { NumberFormatId = (uint)key.FormatId, FontId = 0U, FillId = 0U, BorderId = 0U, FormatId = 0U };
            if (key.FormatId != 0)
            {
                format.ApplyNumberFormat = true;
            }

            Alignment? alignment = CreateAlignment(key);
            if (alignment is not null)
            {
                format.ApplyAlignment = true;
                format.Append(alignment);
            }

            formats.Append(format);
        }

        var stylesheet = new Stylesheet();
        if (_customFormats.Count > 0)
        {
            var numberingFormats = new NumberingFormats { Count = (uint)_customFormats.Count };
            for (int i = 0; i < _customFormats.Count; i++)
            {
                numberingFormats.Append(new NumberingFormat { NumberFormatId = (uint)(FirstCustomFormatId + i), FormatCode = _customFormats[i] });
            }

            stylesheet.Append(numberingFormats);
        }

        stylesheet.Append(
            new Fonts(new Font(new FontSize { Val = 11D }, new FontName { Val = "Calibri" })) { Count = 1U },
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }))
            { Count = 2U },
            new Borders(new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder())) { Count = 1U },
            new CellStyleFormats(new CellFormat { NumberFormatId = 0U, FontId = 0U, FillId = 0U, BorderId = 0U }) { Count = 1U },
            formats,
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0U, BuiltinId = 0U }) { Count = 1U });
        stylesPart.Stylesheet = stylesheet;
        stylesheet.Save();
    }

    private static Alignment? CreateAlignment(StyleKey key)
    {
        HorizontalAlignmentValues? horizontal = key.Horizontal switch
        {
            Edr.HorizontalAlignment.Left => HorizontalAlignmentValues.Left,
            Edr.HorizontalAlignment.Center or Edr.HorizontalAlignment.Centered => HorizontalAlignmentValues.Center,
            Edr.HorizontalAlignment.Right => HorizontalAlignmentValues.Right,
            Edr.HorizontalAlignment.Filled => HorizontalAlignmentValues.Fill,
            Edr.HorizontalAlignment.Justified => HorizontalAlignmentValues.Justify,
            Edr.HorizontalAlignment.CenteredAcrossSelection => HorizontalAlignmentValues.CenterContinuous,
            Edr.HorizontalAlignment.Distributed => HorizontalAlignmentValues.Distributed,
            _ => null,
        };
        VerticalAlignmentValues? vertical = key.Vertical switch
        {
            Edr.VerticalAlignment.Top => VerticalAlignmentValues.Top,
            Edr.VerticalAlignment.Center => VerticalAlignmentValues.Center,
            Edr.VerticalAlignment.Justify => VerticalAlignmentValues.Justify,
            Edr.VerticalAlignment.Distributed => VerticalAlignmentValues.Distributed,
            _ => null,
        };
        if (horizontal is null && vertical is null && key.Indent <= 0)
        {
            return null;
        }

        var alignment = new Alignment();
        if (horizontal is { } horizontalValue)
        {
            alignment.Horizontal = horizontalValue;
        }

        if (vertical is { } verticalValue)
        {
            alignment.Vertical = verticalValue;
        }

        if (key.Indent > 0)
        {
            alignment.Indent = (uint)key.Indent;
        }

        return alignment;
    }

    private void WriteSharedStrings(WorkbookPart workbookPart, string relationshipId)
    {
        var part = workbookPart.AddNewPart<SharedStringTablePart>(relationshipId);
        using OpenXmlWriter writer = OpenXmlWriter.Create(part);
        writer.WriteStartElement(new SharedStringTable { Count = (uint)_stringCellCount, UniqueCount = (uint)_strings.Count });
        foreach (string text in _strings)
        {
            writer.WriteElement(new SharedStringItem(new Text(EncodeXmlText(text)) { Space = SpaceProcessingModeValues.Preserve }));
        }

        writer.WriteEndElement();
    }

    private static int IndexOfSpecial(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char current = text[i];
            if (char.IsHighSurrogate(current) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (current == '_' ? IsEscapeSequence(text, i) : !IsXmlChar(current))
            {
                return i;
            }
        }

        return -1;
    }

    // Surrogates are not XML characters on their own: a pair is kept whole by the callers, a lone one is encoded.
    private static bool IsXmlChar(char ch) =>
        ch is '\t' or '\n' or '\r' or (>= ' ' and <= '\uD7FF') or (>= '\uE000' and <= '\uFFFD');

    private static bool IsEscapeSequence(string text, int start)
    {
        // _xHHHH_
        if (start + 7 > text.Length || text[start + 1] is not ('x' or 'X') || text[start + 6] != '_')
        {
            return false;
        }

        for (int i = start + 2; i < start + 6; i++)
        {
            if (!char.IsAsciiHexDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct SheetPlan(string Name, SheetStateValues? State, bool IsActive);

    private readonly record struct StyleKey(int FormatId, Edr.HorizontalAlignment Horizontal, Edr.VerticalAlignment Vertical, int Indent);
}
