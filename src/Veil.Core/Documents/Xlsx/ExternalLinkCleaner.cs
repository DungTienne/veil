using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Clears the values that a workbook caches from the workbooks it links to. The links themselves stay, so Excel can refresh
/// the values when the user chooses to update them.
/// </summary>
internal static class ExternalLinkCleaner
{
    /// <summary>Removes the cached cells of every external link of the output package.</summary>
    /// <param name="workbookPart">The workbook part of the output package.</param>
    /// <param name="stats">Receives the fact that the workbook has external links.</param>
    public static void Clean(WorkbookPart workbookPart, XlsxApplyStats stats)
    {
        foreach (ExternalWorkbookPart part in workbookPart.ExternalWorkbookParts)
        {
            stats.HasExternalLinks = true;
            if (part.ExternalLink is not { } link)
            {
                continue;
            }

            bool changed = false;
            foreach (ExternalSheetData sheetData in link.Descendants<ExternalSheetData>())
            {
                // The sheet entry (its id) stays; only the cached rows with their values go.
                if (sheetData.HasChildren)
                {
                    sheetData.RemoveAllChildren();
                    changed = true;
                }
            }

            if (changed)
            {
                link.Save();
            }
        }
    }
}
