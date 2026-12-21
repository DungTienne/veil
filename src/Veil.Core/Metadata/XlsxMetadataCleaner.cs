using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;

namespace Veil.Core.Metadata;

/// <summary>
/// Removes the hidden information that only a workbook has: the revision log of a shared workbook (it keeps the old values
/// of cells), notes and threaded comments, the names in them, the path the workbook was saved at, the references of the
/// pages to printer settings, and, when asked, shows hidden sheets, rows and columns. The package-level items are done by
/// <see cref="PackagePropertiesCleaner"/>. A .xls export is a .xlsx package, so it comes here too.
/// </summary>
internal static class XlsxMetadataCleaner
{
    private const string RevisionsFolder = "/xl/revisions/";
    private const string AbsolutePathName = "absPath";

    /// <summary>Cleans an open workbook.</summary>
    /// <param name="document">A workbook opened for writing, without auto-save.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="tally">Collects the counts.</param>
    /// <param name="shownByWriter">
    /// Null when the worksheets are as the writer left them. A number when the writer already dropped the printer links and
    /// showed the hidden rows and columns of every worksheet while it wrote them (<see cref="XlsxSheetCleanup"/>): this many
    /// were shown, and a worksheet is then not written again, unless the notes of it were removed (its <c>legacyDrawing</c> may
    /// have to go). Chart sheets, and parts that no sheet entry lists, are always written again.
    /// </param>
    /// <param name="ct">Cancels the operation.</param>
    public static void Clean(SpreadsheetDocument document, MetadataOptions options, MetadataTally tally, int? shownByWriter, CancellationToken ct)
    {
        WorkbookPart workbook = document.WorkbookPart
            ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");

        // The log keeps the old values of cells, which the redaction did not touch: it goes even when the switch is off.
        RemoveRevisions(document, tally);
        if (!options.Enabled)
        {
            return;
        }

        // The numbers of the aliases follow the order of first appearance: the notes in the order of the sheets, then the people list.
        var aliases = new AuthorAliases();
        (List<OpenXmlPart> sheets, int listed) = ListSheets(workbook);
        for (int position = 0; position < sheets.Count; position++)
        {
            OpenXmlPart sheet = sheets[position];
            ct.ThrowIfCancellationRequested();
            HashSet<string> removedDrawings = sheet is WorksheetPart worksheet
                ? XlsxCommentsCleaner.CleanSheet(worksheet, options, aliases, tally)
                : [];

            // The writer applied the rules while it wrote a worksheet of the workbook. What it could not know is the drawing of
            // the notes that were just removed: that sheet is written again (the rules are idempotent, nothing is counted twice).
            if (shownByWriter is not null && sheet is WorksheetPart && removedDrawings.Count == 0 && position < listed)
            {
                continue;
            }

            var filter = new XlsxSheetFilter(options.UnhideSheets, removedDrawings);
            StreamingPartRewriter.Rewrite(sheet, filter, ct);
            tally.Add(MetadataCategory.HiddenSheets, filter.ShownCount);
        }

        tally.Add(MetadataCategory.HiddenSheets, shownByWriter ?? 0);

        XlsxCommentsCleaner.CleanPeople(workbook, options, aliases, tally);
        CleanWorkbookXml(workbook, options, tally);
        PackagePropertiesCleaner.RemovePrinterSettings(document, tally);
    }

    // The sheets in the order of the workbook, then any part that no sheet entry points at. The first Listed parts are the
    // ones the entries point at; the writer wrote those, and only those.
    private static (List<OpenXmlPart> Parts, int Listed) ListSheets(WorkbookPart workbook)
    {
        var parts = new List<OpenXmlPart>();
        var seen = new HashSet<Uri>();
        foreach (Sheet sheet in workbook.Workbook?.Sheets?.Elements<Sheet>() ?? [])
        {
            if (sheet.Id?.Value is { } id && workbook.TryGetPartById(id, out OpenXmlPart? part) && part is WorksheetPart or ChartsheetPart && seen.Add(part.Uri))
            {
                parts.Add(part);
            }
        }

        int listed = parts.Count;
        parts.AddRange(workbook.WorksheetParts.Where(part => seen.Add(part.Uri)));
        parts.AddRange(workbook.ChartsheetParts.Where(part => seen.Add(part.Uri)));
        return (parts, listed);
    }

    private static void RemoveRevisions(SpreadsheetDocument document, MetadataTally tally)
    {
        if (document.WorkbookPart is not { } workbook)
        {
            return;
        }

        int parts = document.GetAllParts().Count(part => part.Uri.OriginalString.StartsWith(RevisionsFolder, StringComparison.OrdinalIgnoreCase));
        if (parts == 0)
        {
            return;
        }

        // The headers part holds the logs as child parts, so removing its relationship removes them with it.
        foreach (IdPartPair pair in workbook.Parts.ToList())
        {
            if (pair.OpenXmlPart.Uri.OriginalString.StartsWith(RevisionsFolder, StringComparison.OrdinalIgnoreCase))
            {
                workbook.DeletePart(pair.RelationshipId);
            }
        }

        tally.Add(MetadataCategory.RevisionLog, parts);
    }

    private static void CleanWorkbookXml(WorkbookPart workbookPart, MetadataOptions options, MetadataTally tally)
    {
        if (workbookPart.RootElement is not Workbook workbook)
        {
            return;
        }

        bool changed = false;

        // Excel stores where the file was saved, as the path of the author's machine.
        foreach (OpenXmlElement path in workbook.Descendants().Where(element => element.LocalName == AbsolutePathName).ToList())
        {
            OpenXmlElement? choice = path.Parent;
            path.Remove();
            if (choice is { HasChildren: false })
            {
                OpenXmlElement? alternate = choice.Parent;
                choice.Remove();
                if (alternate is { HasChildren: false })
                {
                    alternate.Remove();
                }
            }

            tally.Add(MetadataCategory.Paths);
            changed = true;
        }

        if (options.Authors && workbook.GetFirstChild<FileSharing>() is { } sharing && sharing.UserName is not null)
        {
            if (!string.IsNullOrWhiteSpace(sharing.UserName.Value))
            {
                tally.Add(MetadataCategory.Authors);
            }

            sharing.UserName = null;
            changed = true;
        }

        if (options.UnhideSheets)
        {
            // A visible sheet always exists afterwards, so the active tab stays valid.
            foreach (Sheet sheet in workbook.Sheets?.Elements<Sheet>() ?? [])
            {
                if (sheet.State is not null && sheet.State.Value != SheetStateValues.Visible)
                {
                    sheet.State = null;
                    tally.Add(MetadataCategory.HiddenSheets);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            workbook.Save();
        }
    }
}
