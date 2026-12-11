using DocumentFormat.OpenXml.Packaging;

namespace Veil.Core.Documents.Xlsx;

/// <summary>One entry of the workbook sheet list.</summary>
/// <param name="Index">Zero-based position in the sheet list (the value of <c>XlsxLocation.SheetIndex</c>).</param>
/// <param name="Name">Name of the sheet.</param>
/// <param name="Part">
/// The part holding the sheet (a worksheet or a chart sheet), or null when the relationship points nowhere.
/// </param>
internal sealed record XlsxSheetInfo(int Index, string Name, OpenXmlPart? Part);
