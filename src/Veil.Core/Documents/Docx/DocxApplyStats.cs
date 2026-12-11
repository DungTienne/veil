namespace Veil.Core.Documents.Docx;

/// <summary>Collects the facts of one <c>Apply</c> run that go into the <see cref="DocxApplyReport"/>.</summary>
internal sealed class DocxApplyStats
{
    /// <summary>Number of tracked-change elements accepted.</summary>
    public int AcceptedRevisions { get; set; }

    /// <summary>The document has charts.</summary>
    public bool HasCharts { get; set; }

    /// <summary>Number of embedded chart workbooks removed.</summary>
    public int RemovedChartWorkbooks { get; set; }

    /// <summary>Number of embedded OLE objects removed.</summary>
    public int RemovedEmbeddedObjects { get; set; }

    /// <summary>Builds the public report.</summary>
    public DocxApplyReport ToReport() => new(AcceptedRevisions, HasCharts, RemovedChartWorkbooks, RemovedEmbeddedObjects);
}
