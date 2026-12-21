namespace Veil.Core.Documents.Xlsx;

/// <summary>Collects the facts of one <c>Apply</c> run that go into the <see cref="XlsxApplyReport"/>.</summary>
internal sealed class XlsxApplyStats
{
    /// <summary>The workbook has pivot tables.</summary>
    public bool HasPivotTables { get; set; }

    /// <summary>The workbook has charts.</summary>
    public bool HasCharts { get; set; }

    /// <summary>The workbook links to other workbooks.</summary>
    public bool HasExternalLinks { get; set; }

    /// <summary>Sheet names of the pivot tables that were removed.</summary>
    public List<string> RemovedPivotTables { get; } = [];

    /// <summary>Number of embedded chart workbooks removed.</summary>
    public int RemovedChartWorkbooks { get; set; }

    /// <summary>Number of hidden rows and columns that the sheet cleanup showed while the sheets were written.</summary>
    public int ShownRowsAndColumns { get; set; }

    /// <summary>Number of formula cells whose stored result was dropped (an export drops every one, a restore only the stale ones).</summary>
    public int DroppedFormulaResults { get; set; }

    /// <summary>Number of cells a restore wrote back as a number or a date.</summary>
    public int RestoredNumbers { get; set; }

    /// <summary>Builds the public report.</summary>
    public XlsxApplyReport ToReport() => new(HasPivotTables, HasCharts, HasExternalLinks, [.. RemovedPivotTables], RemovedChartWorkbooks, ShownRowsAndColumns);
}
