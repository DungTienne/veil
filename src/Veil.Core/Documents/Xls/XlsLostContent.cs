namespace Veil.Core.Documents.Xls;

/// <summary>
/// What an .xls workbook holds that does not come over to the .xlsx copy, counted by scanning the records of the binary
/// file. The copy keeps cell values, sheet layout and header/footer text; everything counted here is dropped.
/// </summary>
/// <param name="IsKnown">False when the file could not be scanned (a damaged or unusual file): the counts are then zero and unreliable.</param>
/// <param name="Formulas">Cells with a formula; the copy keeps their result as a plain value.</param>
/// <param name="Comments">Comments (notes) attached to cells.</param>
/// <param name="DrawingObjects">Pictures, text boxes, shapes and embedded charts, comment boxes excluded.</param>
/// <param name="Hyperlinks">Hyperlinks (web addresses, mail addresses, links to files and to places in the workbook).</param>
/// <param name="DataValidations">Data validation rules (drop-down lists, limits).</param>
/// <param name="DefinedNames">Names given by the user to cell ranges or formulas; built-in names such as print areas are not counted.</param>
/// <param name="ChartSheets">Sheets that hold only a chart.</param>
/// <param name="HasMacros">The workbook has a VBA project or a macro sheet.</param>
public sealed record XlsLostContent(
    bool IsKnown,
    int Formulas,
    int Comments,
    int DrawingObjects,
    int Hyperlinks,
    int DataValidations,
    int DefinedNames,
    int ChartSheets,
    bool HasMacros)
{
    /// <summary>The result for a file that could not be scanned: nothing is known, so nothing is claimed.</summary>
    public static XlsLostContent Unknown { get; } = new(
        IsKnown: false,
        Formulas: 0,
        Comments: 0,
        DrawingObjects: 0,
        Hyperlinks: 0,
        DataValidations: 0,
        DefinedNames: 0,
        ChartSheets: 0,
        HasMacros: false);

    /// <summary>True when the scan found at least one thing that the copy loses. False for an unknown result.</summary>
    public bool HasAny =>
        Formulas > 0 || Comments > 0 || DrawingObjects > 0 || Hyperlinks > 0 || DataValidations > 0
        || DefinedNames > 0 || ChartSheets > 0 || HasMacros;
}
