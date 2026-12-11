using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// What the edits do to the columns of one Excel table. Excel names each column after the text of its header cell, keeps
/// the names unique, and repairs the file when the two disagree.
/// </summary>
internal sealed class TablePlan
{
    /// <summary>The package URI of the table part.</summary>
    public required Uri PartUri { get; init; }

    /// <summary>The name formulas use for the table.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Zero-based index of the sheet that holds the table.</summary>
    public required int SheetIndex { get; init; }

    /// <summary>Zero-based first column of the range.</summary>
    public required int FirstColumn { get; init; }

    /// <summary>Zero-based last column of the range.</summary>
    public required int LastColumn { get; init; }

    /// <summary>One-based first row of the range (the header row when there is one).</summary>
    public required int FirstRow { get; init; }

    /// <summary>One-based last row of the range.</summary>
    public required int LastRow { get; init; }

    /// <summary>The column names in the file.</summary>
    public required string[] OldNames { get; init; }

    /// <summary>The column names after the edits, made unique.</summary>
    public required string[] NewNames { get; init; }

    /// <summary>Text to append to the edited header text of a column so that its name is unique, or null.</summary>
    public required string?[] Suffixes { get; init; }

    /// <summary>Old name to new name, for the columns that were renamed; null when none was.</summary>
    public Dictionary<string, string>? Renames { get; init; }
}

/// <summary>
/// Plans the renaming of table columns before any sheet is written, because a formula on any sheet may use the name of a
/// column of a table on another sheet. Edited header names are made unique the way Excel does (2, 3, ... appended to the
/// later ones) and the same text goes into the header cell and the column name.
/// </summary>
internal sealed class TablePlans
{
    private readonly List<TablePlan> _plans = [];
    private readonly Dictionary<string, Dictionary<string, string>> _renamesByTable = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Dictionary<string, (TablePlan Plan, int Column)>> _headerCells = [];

    /// <summary>True when at least one column is renamed (so formulas must be checked for its name).</summary>
    public bool HasRenames => _renamesByTable.Count > 0;

    /// <summary>Reads the tables of the source workbook and plans their column names after the edits.</summary>
    /// <param name="workbook">The open source workbook.</param>
    /// <param name="edits">The approved edits; header cells are looked up in them.</param>
    public static TablePlans Build(XlsxWorkbook workbook, EditIndex edits)
    {
        var plans = new TablePlans();
        foreach (XlsxSheetInfo sheet in workbook.Sheets)
        {
            if (sheet.Part is not WorksheetPart worksheet)
            {
                continue;
            }

            foreach (TableDefinitionPart tablePart in worksheet.TableDefinitionParts)
            {
                if (TryPlan(sheet.Index, tablePart, edits.ForSheet(sheet.Index)) is { } plan)
                {
                    plans.Add(plan, tablePart);
                }
            }
        }

        return plans;
    }

    /// <summary>The header cells of the tables of a sheet, by cell reference (case-insensitive), or null.</summary>
    /// <param name="sheetIndex">Zero-based sheet index.</param>
    public IReadOnlyDictionary<string, (TablePlan Plan, int Column)>? HeaderCellsOf(int sheetIndex) =>
        _headerCells.GetValueOrDefault(sheetIndex);

    /// <summary>Rewrites the structured references of a formula of a cell, for the columns that were renamed.</summary>
    /// <param name="formula">The formula text.</param>
    /// <param name="sheetIndex">Zero-based index of the sheet of the cell.</param>
    /// <param name="rowNumber">One-based row of the cell.</param>
    /// <param name="columnIndex">Zero-based column of the cell.</param>
    public string RewriteCellFormula(string formula, int sheetIndex, int rowNumber, int columnIndex)
    {
        if (!HasRenames)
        {
            return formula;
        }

        string? holder = null;
        foreach (TablePlan plan in _plans)
        {
            if (plan.SheetIndex == sheetIndex && rowNumber >= plan.FirstRow && rowNumber <= plan.LastRow
                && columnIndex >= plan.FirstColumn && columnIndex <= plan.LastColumn)
            {
                holder = plan.DisplayName;
                break;
            }
        }

        return StructuredReferences.Rewrite(formula, holder, RenamesOf);
    }

    /// <summary>Rewrites the structured references of a formula that is not in a table (a validation rule, a defined name).</summary>
    /// <param name="formula">The formula text.</param>
    public string RewriteFormula(string formula) =>
        HasRenames ? StructuredReferences.Rewrite(formula, defaultTable: null, RenamesOf) : formula;

    /// <summary>Gives the columns their new names in the output package and fixes the formulas that name them.</summary>
    /// <param name="outputWorkbook">The workbook part of the output package.</param>
    /// <param name="outputSheets">The sheets of the output package.</param>
    public void ApplyToOutput(WorkbookPart outputWorkbook, IReadOnlyList<XlsxSheetInfo> outputSheets)
    {
        if (!HasRenames)
        {
            return;
        }

        foreach (XlsxSheetInfo sheet in outputSheets)
        {
            if (sheet.Part is not WorksheetPart worksheet)
            {
                continue;
            }

            foreach (TableDefinitionPart tablePart in worksheet.TableDefinitionParts)
            {
                if (tablePart.Table is { } table)
                {
                    UpdateTable(table, _plans.Find(plan => plan.SheetIndex == sheet.Index && plan.PartUri == tablePart.Uri));
                }
            }
        }

        if (outputWorkbook.Workbook?.DefinedNames is { } names)
        {
            foreach (DefinedName name in names.Elements<DefinedName>())
            {
                if (name.Text is { Length: > 0 } text)
                {
                    name.Text = RewriteFormula(text);
                }
            }
        }
    }

    private static TablePlan? TryPlan(int sheetIndex, TableDefinitionPart tablePart, SheetEdits? edits)
    {
        Table? table = tablePart.Table;
        string? range = table?.Reference?.Value;
        string? displayName = table?.DisplayName?.Value ?? table?.Name?.Value;
        if (table is null || range is null || displayName is null)
        {
            return null;
        }

        int colon = range.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0
            || !CellReferences.TryParse(range.AsSpan(0, colon), out int firstColumn, out int firstRow)
            || !CellReferences.TryParse(range.AsSpan(colon + 1), out int lastColumn, out int lastRow))
        {
            return null;
        }

        string[] oldNames = [.. table.TableColumns?.Elements<TableColumn>().Select(static column => column.Name?.Value ?? string.Empty) ?? []];
        if (oldNames.Length != lastColumn - firstColumn + 1)
        {
            return null;
        }

        string[] newNames = [.. oldNames];
        var suffixes = new string?[oldNames.Length];
        bool hasHeader = (table.HeaderRowCount?.Value ?? 1) > 0;
        if (hasHeader && edits is not null)
        {
            try
            {
                PlanNames(oldNames, newNames, suffixes, edits, firstColumn, firstRow);
            }
            catch (ArgumentException)
            {
                // The header text and the column name disagree about the text: the cell edit reports the real problem.
                newNames = [.. oldNames];
                suffixes = new string?[oldNames.Length];
            }
        }

        Dictionary<string, string>? renames = null;
        for (int i = 0; i < oldNames.Length; i++)
        {
            if (!string.Equals(oldNames[i], newNames[i], StringComparison.Ordinal))
            {
                (renames ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[oldNames[i]] = newNames[i];
            }
        }

        return new TablePlan
        {
            PartUri = tablePart.Uri,
            DisplayName = displayName,
            SheetIndex = sheetIndex,
            FirstColumn = firstColumn,
            LastColumn = lastColumn,
            FirstRow = firstRow,
            LastRow = lastRow,
            OldNames = oldNames,
            NewNames = newNames,
            Suffixes = suffixes,
            Renames = renames,
        };
    }

    private static void PlanNames(string[] oldNames, string[] newNames, string?[] suffixes, SheetEdits edits, int firstColumn, int headerRow)
    {
        var edited = new bool[oldNames.Length];
        var bases = new string[oldNames.Length];
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < oldNames.Length; i++)
        {
            string reference = CellReferences.Build(firstColumn + i, headerRow);
            if (edits.TryGet(XlsxPart.Cell, reference, 0, out EditGroup? group))
            {
                edited[i] = true;
                bases[i] = TextEdits.Apply(oldNames[i], group.Resolve(oldNames[i].Length));
            }
            else
            {
                bases[i] = oldNames[i];
                taken.Add(oldNames[i]);
            }
        }

        // Unedited names keep their place; an edited name that is taken gets 2, 3, ... (the later columns lose).
        for (int i = 0; i < oldNames.Length; i++)
        {
            if (!edited[i])
            {
                continue;
            }

            string candidate = bases[i].Length == 0 ? "Column" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : bases[i];
            string name = candidate;
            for (int number = 2; taken.Contains(name); number++)
            {
                name = candidate + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            taken.Add(name);
            newNames[i] = name;
            suffixes[i] = name.Length > bases[i].Length ? name[bases[i].Length..] : null;
        }
    }

    private void Add(TablePlan plan, TableDefinitionPart tablePart)
    {
        _plans.Add(plan);
        if (plan.Renames is { } renames)
        {
            _renamesByTable[plan.DisplayName] = renames;
        }

        if (!_headerCells.TryGetValue(plan.SheetIndex, out Dictionary<string, (TablePlan Plan, int Column)>? cells))
        {
            cells = new Dictionary<string, (TablePlan Plan, int Column)>(StringComparer.OrdinalIgnoreCase);
            _headerCells.Add(plan.SheetIndex, cells);
        }

        if ((tablePart.Table?.HeaderRowCount?.Value ?? 1) > 0)
        {
            for (int i = 0; i < plan.OldNames.Length; i++)
            {
                cells[CellReferences.Build(plan.FirstColumn + i, plan.FirstRow)] = (plan, i);
            }
        }
    }

    private IReadOnlyDictionary<string, string>? RenamesOf(string table) => _renamesByTable.GetValueOrDefault(table);

    private void UpdateTable(Table table, TablePlan? plan)
    {
        bool changed = false;
        List<TableColumn> columns = [.. table.TableColumns?.Elements<TableColumn>() ?? []];
        for (int i = 0; i < columns.Count; i++)
        {
            if (plan is not null && i < plan.NewNames.Length && !string.Equals(columns[i].Name?.Value, plan.NewNames[i], StringComparison.Ordinal))
            {
                columns[i].Name = plan.NewNames[i];
                changed = true;
            }

            if (columns[i].CalculatedColumnFormula is { Text: { Length: > 0 } formula } calculated)
            {
                string? holder = table.DisplayName?.Value ?? table.Name?.Value;
                string rewritten = StructuredReferences.Rewrite(formula, holder, RenamesOf);
                if (!string.Equals(formula, rewritten, StringComparison.Ordinal))
                {
                    calculated.Text = rewritten;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            table.Save();
        }
    }
}
