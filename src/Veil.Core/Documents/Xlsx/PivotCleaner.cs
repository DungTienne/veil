using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Removes the copy of the source data that pivot tables keep (the cache records and the cached item lists) and asks Excel
/// to rebuild the cache when the file opens. If a pivot part then fails validation, the pivot table is removed instead.
/// </summary>
internal sealed class PivotCleaner
{
    private readonly XlsxApplyStats _stats;
    private readonly Func<OpenXmlPart, bool> _isValid;

    /// <summary>Creates the cleaner.</summary>
    /// <param name="stats">Receives what the report needs.</param>
    /// <param name="isValid">Tells whether a pivot part of the output package passes validation.</param>
    public PivotCleaner(XlsxApplyStats stats, Func<OpenXmlPart, bool> isValid)
    {
        _stats = stats;
        _isValid = isValid;
    }

    /// <summary>
    /// Creates the default validity check: a part is valid when validation reports nothing that the same part of the source
    /// did not already report, so a problem of the original file does not make the writer drop a pivot table.
    /// </summary>
    /// <param name="source">The workbook part of the source package.</param>
    public static Func<OpenXmlPart, bool> CreateValidator(WorkbookPart source)
    {
        var validator = new OpenXmlValidator(FileFormatVersions.Microsoft365);
        var baseline = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (OpenXmlPart part in EnumeratePivotParts(source))
        {
            baseline[part.Uri.OriginalString] = [.. validator.Validate(part).Select(Describe)];
        }

        return part =>
        {
            baseline.TryGetValue(part.Uri.OriginalString, out HashSet<string>? known);
            return validator.Validate(part).All(error => known?.Contains(Describe(error)) == true);
        };
    }

    /// <summary>Cleans the pivot caches and tables of the output package.</summary>
    /// <param name="workbookPart">The workbook part of the output package.</param>
    /// <param name="sheets">The sheets of the output package.</param>
    public void Clean(WorkbookPart workbookPart, IReadOnlyList<XlsxSheetInfo> sheets)
    {
        List<PivotTableCacheDefinitionPart> caches = [.. workbookPart.PivotTableCacheDefinitionParts];
        foreach (PivotTableCacheDefinitionPart cache in caches)
        {
            _stats.HasPivotTables = true;
            EmptyCache(cache);
        }

        var tables = new List<(string SheetName, WorksheetPart Sheet, PivotTablePart Table)>();
        foreach (XlsxSheetInfo sheet in sheets)
        {
            if (sheet.Part is WorksheetPart worksheet)
            {
                foreach (PivotTablePart table in worksheet.PivotTableParts)
                {
                    _stats.HasPivotTables = true;
                    ResetTable(table);
                    tables.Add((sheet.Name, worksheet, table));
                }
            }
        }

        var badCaches = new HashSet<PivotTableCacheDefinitionPart>();
        foreach (PivotTableCacheDefinitionPart cache in caches)
        {
            if (!_isValid(cache))
            {
                badCaches.Add(cache);
            }
        }

        var touchedCaches = new HashSet<PivotTableCacheDefinitionPart>(badCaches);
        var remaining = new HashSet<PivotTableCacheDefinitionPart>();
        foreach ((string sheetName, WorksheetPart sheet, PivotTablePart table) in tables)
        {
            PivotTableCacheDefinitionPart? cache = table.PivotTableCacheDefinitionPart;
            bool broken = (cache is not null && badCaches.Contains(cache)) || !_isValid(table);
            if (broken)
            {
                sheet.DeletePart(table);
                _stats.RemovedPivotTables.Add(sheetName);
                if (cache is not null)
                {
                    touchedCaches.Add(cache);
                }
            }
            else if (cache is not null)
            {
                remaining.Add(cache);
            }
        }

        foreach (PivotTableCacheDefinitionPart cache in touchedCaches)
        {
            if (!remaining.Contains(cache))
            {
                RemoveCache(workbookPart, cache);
            }
        }
    }

    private static IEnumerable<OpenXmlPart> EnumeratePivotParts(WorkbookPart workbookPart)
    {
        foreach (PivotTableCacheDefinitionPart cache in workbookPart.PivotTableCacheDefinitionParts)
        {
            yield return cache;
        }

        foreach (WorksheetPart worksheet in workbookPart.WorksheetParts)
        {
            foreach (PivotTablePart table in worksheet.PivotTableParts)
            {
                yield return table;
            }
        }
    }

    private static string Describe(ValidationErrorInfo error) =>
        string.Concat(error.Path?.XPath, "|", error.Id, "|", error.Description);

    private static void EmptyCache(PivotTableCacheDefinitionPart part)
    {
        // The records are a row-by-row copy of the source data.
        if (part.PivotTableCacheRecordsPart is { } records)
        {
            part.DeletePart(records);
        }

        PivotCacheDefinition definition = part.PivotCacheDefinition!;
        definition.Id = null;
        definition.RecordCount = null;
        definition.SaveData = false;
        definition.RefreshOnLoad = true;

        // The shared items list the distinct values of a field; the statistics hold the smallest and largest value.
        foreach (SharedItems items in definition.Descendants<SharedItems>())
        {
            items.RemoveAllChildren();
            items.Count = null;
            items.MinValue = null;
            items.MaxValue = null;
            items.MinDate = null;
            items.MaxDate = null;
        }

        // A grouped field repeats values in its group items and bounds in its range and discrete properties.
        foreach (FieldGroup group in definition.Descendants<FieldGroup>())
        {
            EmptyFieldGroup(group);
        }

        definition.Save();
    }

    private static void EmptyFieldGroup(FieldGroup group)
    {
        // The schema does not accept empty lists here, so each keeps one placeholder that holds no value.
        if (group.GetFirstChild<GroupItems>() is { } groupItems)
        {
            groupItems.RemoveAllChildren();
            groupItems.Append(new StringItem { Val = string.Empty });
            groupItems.Count = 1;
        }

        if (group.GetFirstChild<DiscreteProperties>() is { } discrete)
        {
            discrete.RemoveAllChildren();
            discrete.Append(new FieldItem { Val = 0 });
            discrete.Count = 1;
        }

        if (group.GetFirstChild<RangeProperties>() is { } range)
        {
            range.StartNumber = null;
            range.EndNum = null;
            range.StartDate = null;
            range.EndDate = null;
        }
    }

    // The item lists of a table point into the cache that was just emptied; Excel rebuilds them on refresh.
    private static void ResetTable(PivotTablePart part)
    {
        PivotTableDefinition definition = part.PivotTableDefinition!;
        if (definition.PivotFields is { } fields)
        {
            foreach (PivotField field in fields.Elements<PivotField>())
            {
                if (field.Items is not null)
                {
                    field.Items = new Items(new Item { ItemType = ItemValues.Default }) { Count = 1 };
                }
            }
        }

        definition.RowItems = null;
        definition.ColumnItems = null;
        if (definition.PageFields is { } pageFields)
        {
            foreach (PageField pageField in pageFields.Elements<PageField>())
            {
                pageField.Item = null;
            }
        }

        definition.Save();
    }

    private static void RemoveCache(WorkbookPart workbookPart, PivotTableCacheDefinitionPart cache)
    {
        string id = workbookPart.GetIdOfPart(cache);
        PivotCaches? caches = workbookPart.Workbook?.PivotCaches;
        if (caches is not null)
        {
            foreach (PivotCache entry in caches.Elements<PivotCache>().Where(entry => entry.Id?.Value == id).ToList())
            {
                entry.Remove();
            }

            if (!caches.HasChildren)
            {
                caches.Remove();
            }

            workbookPart.Workbook!.Save();
        }

        workbookPart.DeletePart(cache);
    }
}
