namespace Veil.Core.Model;

/// <summary>What a warning of the batch report is about.</summary>
public enum ReportWarningKind
{
    /// <summary>An enabled rule was skipped because it is invalid; the subject is the rule id and the rule error tells why.</summary>
    InvalidRule,

    /// <summary>A regular expression rule ran out of time, so its matches may be incomplete; the subject is the rule id.</summary>
    RuleTimedOut,

    /// <summary>A sheet has cell text but no header row, so rules by column or row did nothing there; the subject is the sheet name.</summary>
    SheetWithoutHeader,

    /// <summary>The .xls file could not be inspected, so what the .xlsx copy loses is unknown.</summary>
    XlsLostUnknown,

    /// <summary>The .xlsx copy keeps only the result of the formulas; the count is the number of cells with a formula.</summary>
    XlsLostFormulas,

    /// <summary>The .xlsx copy has no comments; the count is the number of comments.</summary>
    XlsLostComments,

    /// <summary>The .xlsx copy has no pictures, text boxes, shapes or charts; the count is the number of objects.</summary>
    XlsLostDrawingObjects,

    /// <summary>The .xlsx copy has no hyperlinks; the count is the number of links.</summary>
    XlsLostHyperlinks,

    /// <summary>The .xlsx copy has no data validation rules; the count is the number of rules.</summary>
    XlsLostDataValidations,

    /// <summary>The .xlsx copy has no user-defined names; the count is the number of names.</summary>
    XlsLostDefinedNames,

    /// <summary>The .xlsx copy has no chart sheets; the count is the number of chart sheets.</summary>
    XlsLostChartSheets,

    /// <summary>The .xlsx copy has no macros.</summary>
    XlsLostMacros,

    /// <summary>Tracked changes of a Word document were accepted; the count is the number of changes.</summary>
    DocxAcceptedRevisions,

    /// <summary>The charts of a Word document were emptied and are redrawn by Word.</summary>
    DocxChartsRedrawn,

    /// <summary>Workbooks embedded in charts of a Word document were removed; the count is the number of workbooks.</summary>
    DocxRemovedChartWorkbooks,

    /// <summary>The content of embedded objects of a Word document was removed; the count is the number of objects.</summary>
    DocxRemovedEmbeddedObjects,

    /// <summary>A pivot table was removed from a sheet and its cells kept as plain values; the subject is the sheet name.</summary>
    XlsxRemovedPivotTable,

    /// <summary>Pivot tables of the workbook were emptied and Excel refreshes them on open.</summary>
    XlsxPivotTablesRefreshed,

    /// <summary>The charts of the workbook were emptied and Excel redraws them on open.</summary>
    XlsxChartsRedrawn,

    /// <summary>Workbooks embedded in charts of an Excel workbook were removed; the count is the number of workbooks.</summary>
    XlsxRemovedChartWorkbooks,

    /// <summary>The values cached from linked workbooks were dropped; the links were kept.</summary>
    XlsxExternalLinksCleared,
}
