using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Rewrites one worksheet part as a stream: the source part is read element by element and written to the output part with
/// the approved edits applied. Only one row of cells is in memory at a time. Besides the edits, every formula cell loses its
/// stored result (so no old value survives in it), and edited numeric and date cells become inline strings.
/// </summary>
internal sealed class WorksheetWriter
{
    private const int HeaderFooterSlotCount = 6;

    private readonly XlsxWorkbook _workbook;
    private readonly SheetEdits? _edits;
    private readonly SharedStringEdits _sharedStrings;
    private readonly int _sheetIndex;
    private readonly TablePlans _tables;
    private readonly XlsxSheetCleanup? _cleanup;
    private readonly RestoreWriteMode? _restore;
    private readonly IReadOnlyDictionary<string, (TablePlan Plan, int Column)>? _headerCells;
    private readonly Dictionary<string, (string Old, string New)> _changedCells = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FormulaLiteral> _literals = [];
    private readonly HashSet<string> _replacedLinkIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedLinkIds = new(StringComparer.Ordinal);
    private int _validationIndex;
    private int _hyperlinkIndex;
    private int _shownCount;
    private int _droppedResults;
    private int _restoredNumbers;

    /// <summary>Creates the writer of one sheet.</summary>
    /// <param name="workbook">The open source workbook (shared strings and styles come from it).</param>
    /// <param name="edits">The edits of the sheet, or null when it has none.</param>
    /// <param name="sharedStrings">Collects the effect of the cells on the shared string table.</param>
    /// <param name="sheetIndex">Zero-based index of the sheet.</param>
    /// <param name="tables">The planned column names of the tables of the workbook.</param>
    /// <param name="cleanup">The hidden-information rules to apply while writing, or null to copy the sheet as it is.</param>
    /// <param name="restore">Set when the workbook is one an AI returned: stored formula results are then kept (see <see cref="RestoreWriteMode"/>).</param>
    public WorksheetWriter(
        XlsxWorkbook workbook,
        int sheetIndex,
        SheetEdits? edits,
        SharedStringEdits sharedStrings,
        TablePlans tables,
        XlsxSheetCleanup? cleanup = null,
        RestoreWriteMode? restore = null)
    {
        _workbook = workbook;
        _edits = edits;
        _sharedStrings = sharedStrings;
        _sheetIndex = sheetIndex;
        _tables = tables;
        _cleanup = cleanup;
        _restore = restore;
        _headerCells = tables.HeaderCellsOf(sheetIndex);
    }

    /// <summary>The number of hidden rows and columns that <see cref="Rewrite"/> showed (always 0 without a cleanup that unhides).</summary>
    public int ShownCount => _shownCount;

    /// <summary>The number of formula cells whose stored result a restore dropped because it was stale (always 0 for an export, which drops them all).</summary>
    public int DroppedResultCount => _droppedResults;

    /// <summary>The number of cells a restore wrote back as a number or a date (formulas that depend on them need a calculation).</summary>
    public int RestoredNumberCount => _restoredNumbers;

    /// <summary>Streams the source worksheet into the output worksheet.</summary>
    /// <param name="source">The worksheet part of the source package.</param>
    /// <param name="output">The same part of the output package; its content is replaced.</param>
    /// <param name="ct">Cancels the operation; checked once per row.</param>
    public void Rewrite(WorksheetPart source, WorksheetPart output, CancellationToken ct)
    {
        Dictionary<string, string> sourceTargets = WorksheetReader.LoadExternalTargets(source);

        using (OpenXmlReader reader = OpenXmlReader.Create(source))
        using (OpenXmlWriter writer = OpenXmlWriter.Create(output))
        {
            writer.WriteStartDocument(true);
            int rowNumber = 0;
            int nextColumn = 0;
            while (reader.Read())
            {
                if (reader.IsEndElement)
                {
                    writer.WriteEndElement();
                    continue;
                }

                if (!reader.IsStartElement)
                {
                    continue;
                }

                Type elementType = reader.ElementType;
                if (reader.Depth == 0)
                {
                    writer.WriteStartElement(reader, reader.Attributes, reader.NamespaceDeclarations);
                }
                else if (elementType == typeof(Row))
                {
                    ct.ThrowIfCancellationRequested();
                    rowNumber = WorksheetReader.ReadRowNumber(reader, rowNumber + 1);
                    nextColumn = 0;
                    if (_cleanup is { Unhide: true } && _cleanup.MapAttributes("row", reader.Attributes, ref _shownCount) is { } rowAttributes)
                    {
                        writer.WriteStartElement(reader, rowAttributes, reader.NamespaceDeclarations);
                    }
                    else
                    {
                        writer.WriteStartElement(reader);
                    }
                }
                else if (elementType == typeof(Cell))
                {
                    var cell = (Cell)reader.LoadCurrentElement()!;
                    nextColumn = ProcessCell(cell, rowNumber, nextColumn);
                    writer.WriteElement(cell);
                }
                else if (elementType == typeof(DataValidation))
                {
                    var validation = (DataValidation)reader.LoadCurrentElement()!;
                    ProcessDataValidation(validation, _validationIndex++);
                    writer.WriteElement(validation);
                }
                else if (elementType == typeof(Hyperlink))
                {
                    var link = (Hyperlink)reader.LoadCurrentElement()!;
                    ProcessHyperlink(link, _hyperlinkIndex++, sourceTargets, output);
                    writer.WriteElement(link);
                }
                else if (elementType == typeof(HeaderFooter))
                {
                    var headerFooter = (HeaderFooter)reader.LoadCurrentElement()!;
                    ProcessHeaderFooter(headerFooter);
                    writer.WriteElement(headerFooter);
                }
                else if (reader.Depth == 1 && elementType != typeof(SheetData) && elementType != typeof(DataValidations) && elementType != typeof(Hyperlinks))
                {
                    // Everything else at the first level (merged cells, formatting, extensions) is copied whole and untouched,
                    // except what the cleanup of the sheet asks for (the columns, the page setup).
                    OpenXmlElement element = reader.LoadCurrentElement()!;
                    if (_cleanup is not null)
                    {
                        _shownCount += _cleanup.CleanLoaded(element);
                    }

                    writer.WriteElement(element);
                }
                else
                {
                    writer.WriteStartElement(reader);
                    string text = reader.GetText();
                    if (text.Length > 0)
                    {
                        writer.WriteString(text);
                    }
                }
            }
        }

        DeleteReplacedLinks(output);
    }

    private static void SetHeaderFooterText(HeaderFooter headerFooter, int slot, string text)
    {
        switch (slot)
        {
            case 0:
                headerFooter.OddHeader!.Text = text;
                break;
            case 1:
                headerFooter.OddFooter!.Text = text;
                break;
            case 2:
                headerFooter.EvenHeader!.Text = text;
                break;
            case 3:
                headerFooter.EvenFooter!.Text = text;
                break;
            case 4:
                headerFooter.FirstHeader!.Text = text;
                break;
            case 5:
                headerFooter.FirstFooter!.Text = text;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(slot));
        }
    }

    private int ProcessCell(Cell cell, int rowNumber, int nextColumn)
    {
        string? reference = cell.CellReference?.Value;
        int column = nextColumn;
        int row = rowNumber;
        if (reference is not null && CellReferences.TryParse(reference, out int parsedColumn, out int parsedRow))
        {
            column = parsedColumn;
            row = parsedRow;
        }

        if (cell.CellFormula is { } formula)
        {
            ProcessFormula(cell, formula, reference ?? CellReferences.Build(column, row), row, column);
            return column + 1;
        }

        CellTextKind kind = CellContent.TryRead(cell, _workbook.SharedStrings, _workbook.DateStyles, out string text, out int sharedIndex, formatDates: false);
        bool edited = false;
        if (kind != CellTextKind.None && _edits is not null && (kind == CellTextKind.Date || !string.IsNullOrWhiteSpace(text)))
        {
            reference ??= CellReferences.Build(column, row);
            if (_edits.TryGet(XlsxPart.Cell, reference, 0, out EditGroup? group)
                && (kind != CellTextKind.Date || CellContent.TryFormatDate(cell, _workbook.DateStyles, out text)))
            {
                ResolvedEdit[] resolved = group.Resolve(text.Length);
                group.Consumed = true;
                ApplyCellEdit(cell, kind, text, sharedIndex, resolved, reference);
                edited = true;
            }
        }

        if (!edited && kind == CellTextKind.SharedString)
        {
            _sharedStrings.MarkReferenced(sharedIndex);
        }

        return column + 1;
    }

    private void ApplyCellEdit(Cell cell, CellTextKind kind, string text, int sharedIndex, ResolvedEdit[] resolved, string reference)
    {
        // A restore writes the number or the date back when one code was the whole cell. A header cell of a table is a name
        // (text), so it keeps the text.
        if (resolved is [{ Cell: { } original, Start: 0 } whole]
            && whole.End == text.Length
            && !(_headerCells?.ContainsKey(reference) ?? false)
            && TryWriteNumber(cell, kind, sharedIndex, original))
        {
            _changedCells[reference] = (text, whole.Replacement);
            _restoredNumbers++;
            return;
        }

        // A header cell of a table must read exactly like the column name, which is kept unique (2, 3, ... appended).
        if (_headerCells is not null
            && _headerCells.TryGetValue(reference, out (TablePlan Plan, int Column) header)
            && header.Plan.Suffixes[header.Column] is { } suffix)
        {
            resolved = [.. resolved, new ResolvedEdit(text.Length, text.Length, suffix)];
        }

        string newText = TextEdits.Apply(text, resolved);
        switch (kind)
        {
            case CellTextKind.SharedString:
                // A new item for this cell; the old one may still serve other cells and is emptied later if it does not.
                cell.CellValue!.Text = _sharedStrings.Request(sharedIndex, resolved).ToString(CultureInfo.InvariantCulture);
                break;
            case CellTextKind.InlineString:
                StringItemEditor.Apply(cell.InlineString!, resolved);
                break;
            case CellTextKind.ValueString:
                cell.CellValue!.Text = newText;
                break;
            case CellTextKind.Number:
            case CellTextKind.Date:
                // Text no longer fits a numeric cell (a phone number replaced by a label); the style stays.
                cell.CellValue!.Remove();
                cell.DataType = CellValues.InlineString;
                cell.InlineString = new InlineString(new Text(newText) { Space = SpaceProcessingModeValues.Preserve });
                break;
            default:
                throw new InvalidOperationException("The cell holds no text.");
        }

        _changedCells[reference] = (text, newText);
    }

    // Turns the cell back into a number (a date is a number with a date style). The style attribute stays as the file has it, so
    // the formatting the AI gave the cell is kept. Returns false, leaving the cell alone, when the stored value is not a number, or
    // when it is a date and the AI gave the cell a format that is not a date format: a serial number would show as a plain number,
    // so the date stays the text of the edit (dd/MM/yyyy) instead (plan 24, decision 14).
    private bool TryWriteNumber(Cell cell, CellTextKind kind, int sharedIndex, OriginalCell original)
    {
        if (original.Kind == OriginalCellKind.Date && !_workbook.DateStyles.IsDate(cell.StyleIndex?.Value ?? 0))
        {
            return false;
        }

        if (!double.TryParse(original.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
        {
            return false;
        }

        if (kind == CellTextKind.SharedString)
        {
            // The cell no longer points at the item; it is emptied when no other cell does.
            _sharedStrings.MarkReplaced(sharedIndex);
        }

        cell.InlineString?.Remove();
        cell.DataType = null;
        if (cell.CellValue is { } value)
        {
            value.Text = original.RawValue;
        }
        else
        {
            cell.CellValue = new CellValue(original.RawValue);
        }

        return true;
    }

    private void ProcessFormula(Cell cell, CellFormula formula, string reference, int row, int column)
    {
        string? text = formula.Text;
        bool literalEdited = false;
        if (_edits is not null && !string.IsNullOrEmpty(text))
        {
            _literals.Clear();
            FormulaLiterals.FindInto(text, _literals);
            List<(FormulaLiteral Literal, string NewText)>? changes = null;
            for (int ordinal = 0; ordinal < _literals.Count; ordinal++)
            {
                FormulaLiteral literal = _literals[ordinal];
                if (!string.IsNullOrWhiteSpace(literal.Text) && _edits.TryGet(XlsxPart.Formula, reference, ordinal, out EditGroup? group))
                {
                    ResolvedEdit[] resolved = group.Resolve(literal.Text.Length);
                    group.Consumed = true;
                    (changes ??= []).Add((literal, TextEdits.Apply(literal.Text, resolved)));
                }
            }

            if (changes is not null)
            {
                formula.Text = FormulaLiterals.Splice(text, changes);
                literalEdited = true;
            }
        }

        // A formula may name a table column that was renamed.
        if (_tables.HasRenames && formula.Text is { Length: > 0 } current)
        {
            string rewritten = _tables.RewriteCellFormula(current, _sheetIndex, row, column);
            if (!string.Equals(current, rewritten, StringComparison.Ordinal))
            {
                formula.Text = rewritten;
            }
        }

        // A restore keeps the stored result, unless it is stale: the formula had a code in a literal that was put back, or the
        // stored text holds a code. Only that cell is dropped; the writer then asks Excel to calculate it when the file opens.
        if (_restore is not null && !literalEdited && !StoredResultHoldsCode(cell))
        {
            return;
        }

        // The stored result is a copy of data (it may hold the old value of an edited literal or cell).
        // Excel recalculates it when the workbook opens (fullCalcOnLoad).
        cell.CellValue?.Remove();
        cell.DataType = null;
        _droppedResults++;
    }

    private bool StoredResultHoldsCode(Cell cell)
    {
        if (_restore?.HoldsCode is not { } holdsCode)
        {
            return false;
        }

        // Only a text result (t="str", or inline) can hold a code.
        CellValues? type = cell.DataType?.Value;
        string? stored = type == CellValues.InlineString ? cell.InlineString?.InnerText : type == CellValues.String ? cell.CellValue?.Text : null;
        return !string.IsNullOrEmpty(stored) && holdsCode(stored);
    }

    private void ProcessDataValidation(DataValidation validation, int ordinal)
    {
        if (_tables.HasRenames)
        {
            RewriteStructuredReferences(validation.Formula1);
            RewriteStructuredReferences(validation.Formula2);
        }

        if (_edits is null
            || validation.Type?.Value != DataValidationValues.List
            || !FormulaLiterals.TryGetWholeLiteral(validation.Formula1?.Text, out FormulaLiteral literal)
            || string.IsNullOrWhiteSpace(literal.Text))
        {
            return;
        }

        string? sqref = validation.SequenceOfReferences?.InnerText;
        if (_edits.TryGet(XlsxPart.DataValidation, sqref, ordinal, out EditGroup? group))
        {
            ResolvedEdit[] resolved = group.Resolve(literal.Text.Length);
            group.Consumed = true;
            validation.Formula1!.Text = FormulaLiterals.Splice(validation.Formula1.Text, [(literal, TextEdits.Apply(literal.Text, resolved))]);
        }
    }

    private void RewriteStructuredReferences(OpenXmlLeafTextElement? formula)
    {
        if (formula?.Text is { Length: > 0 } current)
        {
            formula.Text = _tables.RewriteFormula(current);
        }
    }

    private void ProcessHeaderFooter(HeaderFooter headerFooter)
    {
        if (_edits is null)
        {
            return;
        }

        for (int slot = 0; slot < HeaderFooterSlotCount; slot++)
        {
            string? text = WorksheetReader.GetHeaderFooterText(headerFooter, slot);
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            // The edits of the three sections of the slot are applied to the string together, so its codes stay in place.
            string[] sections = HeaderFooterText.GetSectionTexts(text);
            ResolvedEdit[]?[]? resolved = null;
            for (int section = 0; section < sections.Length; section++)
            {
                int index = (HeaderFooterText.SectionCount * slot) + section;
                if (!string.IsNullOrWhiteSpace(sections[section]) && _edits.TryGet(XlsxPart.HeaderFooter, null, index, out EditGroup? group))
                {
                    resolved ??= new ResolvedEdit[HeaderFooterText.SectionCount][];
                    resolved[section] = group.Resolve(sections[section].Length);
                    group.Consumed = true;
                }
            }

            if (resolved is not null)
            {
                SetHeaderFooterText(headerFooter, slot, HeaderFooterText.ApplyEdits(text, resolved));
            }
        }
    }

    private void ProcessHyperlink(Hyperlink link, int ordinal, Dictionary<string, string> sourceTargets, WorksheetPart output)
    {
        string? reference = link.Reference?.Value;
        int baseIndex = ordinal * 3;

        if (_edits is not null)
        {
            if (link.Id?.Value is { } relationshipId
                && sourceTargets.TryGetValue(relationshipId, out string? target)
                && !string.IsNullOrWhiteSpace(target)
                && _edits.TryGet(XlsxPart.Hyperlink, reference, baseIndex, out EditGroup? targetGroup))
            {
                ResolvedEdit[] resolved = targetGroup.Resolve(target.Length);
                targetGroup.Consumed = true;

                // A relationship cannot be edited in place: make a new one for this link, and drop the old one later
                // unless another link still uses it.
                HyperlinkRelationship created = output.AddHyperlinkRelationship(HyperlinkTargets.ToUri(TextEdits.Apply(target, resolved)), isExternal: true);
                _replacedLinkIds.Add(relationshipId);
                link.Id = created.Id;
            }

            string? tooltip = link.Tooltip?.Value;
            if (!string.IsNullOrWhiteSpace(tooltip) && _edits.TryGet(XlsxPart.Hyperlink, reference, baseIndex + 1, out EditGroup? tooltipGroup))
            {
                tooltipGroup.Consumed = true;
                link.Tooltip = TextEdits.Apply(tooltip, tooltipGroup.Resolve(tooltip.Length));
            }

            string? display = link.Display?.Value;
            if (!string.IsNullOrWhiteSpace(display))
            {
                if (_edits.TryGet(XlsxPart.Hyperlink, reference, baseIndex + 2, out EditGroup? displayGroup))
                {
                    displayGroup.Consumed = true;
                    link.Display = TextEdits.Apply(display, displayGroup.Resolve(display.Length));
                }
                else if (reference is not null
                    && _changedCells.TryGetValue(WorksheetReader.FirstCell(reference), out (string Old, string New) changed)
                    && string.Equals(changed.Old, display, StringComparison.Ordinal))
                {
                    // The display text repeated a cell that was edited: it follows the cell.
                    link.Display = changed.New;
                }
            }
        }

        if (link.Id?.Value is { } usedId)
        {
            _usedLinkIds.Add(usedId);
        }
    }

    private void DeleteReplacedLinks(WorksheetPart output)
    {
        foreach (string id in _replacedLinkIds)
        {
            if (!_usedLinkIds.Contains(id))
            {
                output.DeleteReferenceRelationship(id);
            }
        }
    }
}
