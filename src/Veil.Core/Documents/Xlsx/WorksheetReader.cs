using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Streams the text of one worksheet part: cells, formula literals, data validation lists, hyperlinks and header/footer
/// strings. One instance reads one sheet once. Notes, comments, drawings and charts live in other parts (see <see cref="PartTextReader"/>).
/// </summary>
internal sealed class WorksheetReader
{
    private const int HeaderFooterSlotCount = 6;

    private readonly XlsxWorkbook _workbook;
    private readonly XlsxSheetInfo _sheet;
    private readonly HeaderRowTracker _headerRow = new();
    private readonly List<PendingSegment> _pending = [];
    private readonly List<TextSegment> _ready = [];
    private readonly List<FormulaLiteral> _literals = [];
    private List<DeferredDisplay>? _displays;
    private string? _lastDateHeader;
    private bool _lastDateHeaderMatches;

    /// <summary>Creates a reader for a sheet of an open workbook.</summary>
    /// <param name="workbook">The open workbook (shared strings and styles are taken from it).</param>
    /// <param name="sheet">The sheet to read.</param>
    public WorksheetReader(XlsxWorkbook workbook, XlsxSheetInfo sheet)
    {
        _workbook = workbook;
        _sheet = sheet;
    }

    /// <summary>Streams the segments of the worksheet in file order.</summary>
    /// <param name="part">The worksheet part.</param>
    /// <param name="ct">Cancels the operation; checked once per row.</param>
    public IEnumerable<TextSegment> Read(WorksheetPart part, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);

        using OpenXmlReader reader = OpenXmlReader.Create(part);
        int rowNumber = 0;
        int nextColumn = 0;
        int validationIndex = 0;
        int hyperlinkIndex = 0;
        Dictionary<string, string>? externalTargets = null;

        // Cells below the header row are held until the end of their row, so each one can carry the other cells of the row.
        bool holdRow = false;

        while (reader.Read())
        {
            if (reader.IsEndElement)
            {
                if (reader.ElementType == typeof(Row))
                {
                    holdRow = false;
                    FlushPending(attachRow: true);
                    foreach (TextSegment segment in _ready)
                    {
                        yield return segment;
                    }

                    _ready.Clear();
                    _headerRow.EndRow();
                }

                continue;
            }

            if (!reader.IsStartElement)
            {
                continue;
            }

            Type elementType = reader.ElementType;
            if (elementType == typeof(Row))
            {
                ct.ThrowIfCancellationRequested();
                rowNumber = ReadRowNumber(reader, rowNumber + 1);
                nextColumn = 0;
                _headerRow.BeginRow(rowNumber);
                holdRow = _headerRow.Found && rowNumber > _headerRow.HeaderRow;
            }
            else if (elementType == typeof(Cell))
            {
                var cell = (Cell)reader.LoadCurrentElement()!;
                nextColumn = ReadCell(cell, rowNumber, nextColumn);
                if (!holdRow)
                {
                    FlushPending(attachRow: false);
                    foreach (TextSegment segment in _ready)
                    {
                        yield return segment;
                    }

                    _ready.Clear();
                }
            }
            else if (elementType == typeof(DataValidation))
            {
                var validation = (DataValidation)reader.LoadCurrentElement()!;
                TextSegment? segment = ReadDataValidation(validation, validationIndex++);
                if (segment is not null)
                {
                    yield return segment;
                }
            }
            else if (elementType == typeof(Hyperlink))
            {
                var link = (Hyperlink)reader.LoadCurrentElement()!;
                externalTargets ??= LoadExternalTargets(part);
                foreach (TextSegment segment in ReadHyperlink(link, hyperlinkIndex++, externalTargets))
                {
                    yield return segment;
                }
            }
            else if (elementType == typeof(HeaderFooter))
            {
                var headerFooter = (HeaderFooter)reader.LoadCurrentElement()!;
                for (int slot = 0; slot < HeaderFooterSlotCount; slot++)
                {
                    string? text = GetHeaderFooterText(headerFooter, slot);
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }

                    // One segment per section (left, center, right), made of its text without the codes.
                    string[] sections = HeaderFooterText.GetSectionTexts(text);
                    for (int section = 0; section < sections.Length; section++)
                    {
                        if (!string.IsNullOrWhiteSpace(sections[section]))
                        {
                            int index = (HeaderFooterText.SectionCount * slot) + section;
                            yield return new TextSegment(CreateLocation(XlsxPart.HeaderFooter, cellReference: null, index), sections[section]);
                        }
                    }
                }
            }
        }

        if (_displays is { } displays)
        {
            // The display text of a link usually repeats its cell; only a different text is a segment of its own.
            Dictionary<string, string> cellTexts = ReadCellTexts(part, displays, ct);
            foreach (DeferredDisplay display in displays)
            {
                if (!cellTexts.TryGetValue(display.CellReference, out string? cellText) || !string.Equals(cellText, display.Text, StringComparison.Ordinal))
                {
                    yield return new TextSegment(CreateLocation(XlsxPart.Hyperlink, display.Reference, display.Index), display.Text);
                }
            }
        }
    }

    /// <summary>Reads the text of one header/footer slot (0 odd header ... 5 first footer), or null when it is empty.</summary>
    /// <param name="headerFooter">The <c>headerFooter</c> element.</param>
    /// <param name="slot">The slot number, as documented on <see cref="XlsxLocation"/>.</param>
    internal static string? GetHeaderFooterText(HeaderFooter headerFooter, int slot) => slot switch
    {
        0 => headerFooter.OddHeader?.Text,
        1 => headerFooter.OddFooter?.Text,
        2 => headerFooter.EvenHeader?.Text,
        3 => headerFooter.EvenFooter?.Text,
        4 => headerFooter.FirstHeader?.Text,
        5 => headerFooter.FirstFooter?.Text,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    /// <summary>The external targets of the sheet that are scanned, by relationship id.</summary>
    /// <param name="part">The worksheet part.</param>
    internal static Dictionary<string, string> LoadExternalTargets(WorksheetPart part)
    {
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (HyperlinkRelationship relationship in part.HyperlinkRelationships)
        {
            string target = relationship.Uri.OriginalString;
            if (relationship.IsExternal && HyperlinkTargets.IsScanned(target))
            {
                targets[relationship.Id] = target;
            }
        }

        return targets;
    }

    /// <summary>The first cell of a hyperlink <c>ref</c>, which may be a range such as <c>A1:B2</c>.</summary>
    /// <param name="reference">The <c>ref</c> attribute.</param>
    internal static string FirstCell(string reference)
    {
        int colon = reference.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? reference : reference[..colon];
    }

    internal static int ReadRowNumber(OpenXmlReader reader, int fallback)
    {
        if (reader.HasAttributes)
        {
            foreach (OpenXmlAttribute attribute in reader.Attributes)
            {
                if (attribute.LocalName == "r" && int.TryParse(attribute.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int row) && row > 0)
                {
                    return row;
                }
            }
        }

        return fallback;
    }

    // Returns the column index that follows this cell, for cells that carry no reference.
    private int ReadCell(Cell cell, int rowNumber, int nextColumn)
    {
        string? reference = cell.CellReference?.Value;
        int column = nextColumn;
        int row = rowNumber;
        if (reference is not null && CellReferences.TryParse(reference, out int parsedColumn, out int parsedRow))
        {
            column = parsedColumn;
            row = parsedRow;
        }

        string? formula = cell.CellFormula?.Text;
        if (!string.IsNullOrEmpty(formula))
        {
            AddFormulaLiterals(formula, reference, row, column);

            // The stored result of a formula is dropped by the writer and is not personal data of its own.
            return column + 1;
        }

        // A shared or array formula member has no text of its own: the kind is None for every formula cell.
        CellTextKind kind = CellContent.TryRead(cell, _workbook.SharedStrings, _workbook.DateStyles, out string text, out _, formatDates: false);
        if (kind == CellTextKind.Date)
        {
            // A date is scanned only under a birth date header. It counts as neither text nor number for the header guess.
            return ReadDateCell(cell, reference, row, column);
        }

        if (kind == CellTextKind.None || string.IsNullOrWhiteSpace(text))
        {
            return column + 1;
        }

        if (kind == CellTextKind.Number)
        {
            _headerRow.ObserveNumeric();
        }
        else
        {
            _headerRow.ObserveText(column, text);
        }

        reference ??= CellReferences.Build(column, row);

        // A number is scanned as the text stored in the file, so the raw value is that text.
        OriginalCell? original = kind == CellTextKind.Number ? new OriginalCell(OriginalCellKind.Number, text) : null;
        _pending.Add(new PendingSegment(
            CreateLocation(XlsxPart.Cell, reference, index: 0),
            text,
            _headerRow.GetContext(row, column),
            original));
        return column + 1;
    }

    private int ReadDateCell(Cell cell, string? reference, int row, int column)
    {
        string? context = _headerRow.GetContext(row, column);
        if (context is not null && IsBirthDateHeader(context) && CellContent.TryFormatDate(cell, _workbook.DateStyles, out string text))
        {
            reference ??= CellReferences.Build(column, row);

            // The serial is read from the cell again: the segment text is the formatted date, which cannot be written back as it was.
            var original = new OriginalCell(OriginalCellKind.Date, cell.CellValue!.Text);
            _pending.Add(new PendingSegment(CreateLocation(XlsxPart.Cell, reference, index: 0), text, context, original));
        }

        return column + 1;
    }

    // The same header is asked for every date cell of its column, so the last answer is reused.
    private bool IsBirthDateHeader(string header)
    {
        if (!ReferenceEquals(header, _lastDateHeader))
        {
            _lastDateHeader = header;
            _lastDateHeaderMatches = DateOfBirthDetector.IsBirthDateHeader(header);
        }

        return _lastDateHeaderMatches;
    }

    // Moves the pending segments to _ready. With attachRow, the value cells that sit under a header become the Row
    // of every segment (one shared list per row); formula literals are left out of it.
    private void FlushPending(bool attachRow)
    {
        if (_pending.Count == 0)
        {
            return;
        }

        List<RowCell>? rowCells = null;
        if (attachRow)
        {
            foreach (PendingSegment pending in _pending)
            {
                if (pending.Location.Part == XlsxPart.Cell && pending.Context is not null)
                {
                    (rowCells ??= []).Add(new RowCell(pending.Context, pending.Text));
                }
            }
        }

        foreach (PendingSegment pending in _pending)
        {
            _ready.Add(new TextSegment(pending.Location, pending.Text, pending.Context, rowCells) { Cell = pending.Cell });
        }

        _pending.Clear();
    }

    private void AddFormulaLiterals(string formula, string? reference, int row, int column)
    {
        _literals.Clear();
        FormulaLiterals.FindInto(formula, _literals);
        if (_literals.Count == 0)
        {
            return;
        }

        reference ??= CellReferences.Build(column, row);
        string? context = _headerRow.GetContext(row, column);
        for (int ordinal = 0; ordinal < _literals.Count; ordinal++)
        {
            string text = _literals[ordinal].Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                _pending.Add(new PendingSegment(CreateLocation(XlsxPart.Formula, reference, ordinal), text, context));
            }
        }
    }

    private TextSegment? ReadDataValidation(DataValidation validation, int ordinal)
    {
        if (validation.Type?.Value != DataValidationValues.List
            || !FormulaLiterals.TryGetWholeLiteral(validation.Formula1?.Text, out FormulaLiteral literal)
            || string.IsNullOrWhiteSpace(literal.Text))
        {
            return null;
        }

        string? reference = validation.SequenceOfReferences?.InnerText;
        return new TextSegment(CreateLocation(XlsxPart.DataValidation, reference, ordinal), literal.Text);
    }

    private List<TextSegment> ReadHyperlink(Hyperlink link, int ordinal, Dictionary<string, string> externalTargets)
    {
        var segments = new List<TextSegment>(2);
        string? reference = link.Reference?.Value;
        int baseIndex = ordinal * 3;

        if (link.Id?.Value is { } relationshipId && externalTargets.TryGetValue(relationshipId, out string? target) && !string.IsNullOrWhiteSpace(target))
        {
            segments.Add(new TextSegment(CreateLocation(XlsxPart.Hyperlink, reference, baseIndex), target));
        }

        string? tooltip = link.Tooltip?.Value;
        if (!string.IsNullOrWhiteSpace(tooltip))
        {
            segments.Add(new TextSegment(CreateLocation(XlsxPart.Hyperlink, reference, baseIndex + 1), tooltip));
        }

        string? displayText = link.Display?.Value;
        if (!string.IsNullOrWhiteSpace(displayText) && reference is not null)
        {
            (_displays ??= []).Add(new DeferredDisplay(reference, FirstCell(reference), baseIndex + 2, displayText));
        }

        return segments;
    }

    // A second pass over the cells, only for sheets whose links carry a display text: collects the text of the linked cells.
    private Dictionary<string, string> ReadCellTexts(WorksheetPart part, List<DeferredDisplay> displays, CancellationToken ct)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DeferredDisplay display in displays)
        {
            wanted.Add(display.CellReference);
        }

        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using OpenXmlReader reader = OpenXmlReader.Create(part);
        while (reader.Read() && texts.Count < wanted.Count)
        {
            if (!reader.IsStartElement || reader.ElementType != typeof(Cell))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            var cell = (Cell)reader.LoadCurrentElement()!;
            if (cell.CellReference?.Value is { } reference && wanted.Contains(reference)
                && CellContent.TryRead(cell, _workbook.SharedStrings, _workbook.DateStyles, out string text, out _, formatDates: false) is not (CellTextKind.None or CellTextKind.Date))
            {
                texts[reference] = text;
            }
        }

        return texts;
    }

    private XlsxLocation CreateLocation(XlsxPart part, string? cellReference, int index) =>
        new(_workbook.DocumentId, _sheet.Index, _sheet.Name, part, cellReference, index);

    private readonly record struct PendingSegment(XlsxLocation Location, string Text, string? Context, OriginalCell? Cell = null);

    private readonly record struct DeferredDisplay(string Reference, string CellReference, int Index, string Text);
}
