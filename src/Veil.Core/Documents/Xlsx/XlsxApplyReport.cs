namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// What <see cref="XlsxHandler.ApplyWithReportAsync"/> found and did beyond the text edits, so the batch report can tell
/// the user that Excel will rebuild some content when the cleaned file is opened. It holds no document content.
/// </summary>
/// <param name="HasPivotTables">The workbook has pivot tables; their cached data was dropped and Excel refreshes them on open.</param>
/// <param name="HasCharts">The workbook has charts; their cached values were dropped and Excel redraws them on open.</param>
/// <param name="HasExternalLinks">The workbook links to other workbooks; the values cached from them were dropped and the links were kept.</param>
/// <param name="RemovedPivotTables">
/// Names of the sheets that lost a pivot table (one entry per table) because the table could not be emptied and still pass
/// validation. The cells that showed the table stay as plain values.
/// </param>
/// <param name="RemovedChartWorkbooks">Number of workbooks embedded in charts (a copy of the chart data) that were removed.</param>
public sealed record XlsxApplyReport(
    bool HasPivotTables,
    bool HasCharts,
    bool HasExternalLinks,
    IReadOnlyList<string> RemovedPivotTables,
    int RemovedChartWorkbooks);
