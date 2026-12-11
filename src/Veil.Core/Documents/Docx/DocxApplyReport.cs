namespace Veil.Core.Documents.Docx;

/// <summary>
/// What <see cref="DocxHandler.ApplyWithReportAsync"/> did beyond the text edits, so the batch report can tell the user
/// what changed in the file besides the redacted values. It holds no document content.
/// </summary>
/// <param name="AcceptedRevisions">
/// Number of tracked-change elements that were accepted: insertions unwrapped, deletions and format changes removed.
/// A document without tracked changes reports 0.
/// </param>
/// <param name="HasCharts">The document has charts; their cached values were dropped and Word redraws them from the chart data it keeps.</param>
/// <param name="RemovedChartWorkbooks">Number of workbooks embedded in charts (a copy of the chart data) that were removed.</param>
/// <param name="RemovedEmbeddedObjects">
/// Number of embedded OLE objects (an embedded Excel sheet or other file) whose content was removed. The preview picture of
/// each object stays, so the page still shows the object, but it cannot be opened any more.
/// </param>
public sealed record DocxApplyReport(int AcceptedRevisions, bool HasCharts, int RemovedChartWorkbooks, int RemovedEmbeddedObjects);
