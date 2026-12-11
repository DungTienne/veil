#pragma warning disable OOXML0001 // The core properties API of the SDK is marked experimental; tests set them through it.

using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Tests.Documents.Xlsx;
using static Veil.Core.Tests.Metadata.MetadataDocxFixture;

namespace Veil.Core.Tests.Metadata;

/// <summary>
/// A workbook full of hidden information (all of it fake): core and extended properties, a preview picture, notes (with
/// the VML shapes of the sheet, one sheet with a form control too), threaded comments and their people, a revision log, the
/// path of the machine, printer settings, hidden sheets, rows and columns.
/// </summary>
internal static class MetadataXlsxFixture
{
    public const string AuthorDung = "Phạm Văn Dũng";
    public const string AbsolutePath = @"C:\Users\anguyen\Documents\Reports";
    public const string OldCellValue = "OLD-CELL-VALUE-FROM-LOG";
    public const string NoteText = "Ghi chú về khách hàng";

    private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string ThreadedNs = "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments";
    public const string ThreadedNoteAuthor = "tc={00000000-0000-0000-0000-000000000001}";
    private const string PersonAn = "{AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA}";
    private const string PersonDung = "{BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB}";

    /// <summary>Every name and path that must be gone when everything is removed.</summary>
    public static readonly string[] Names = [AuthorAn, AuthorBinh, AuthorCuong, AuthorDung, AuthorAnShouting, "an@example.com", "dung@example.com"];

    /// <summary>Writes the workbook. The sheets are Data (visible), Second (hidden) and Deep (very hidden).</summary>
    /// <param name="path">Where to write.</param>
    /// <param name="sensitiveCells">Extra cells for the Data sheet (shared strings), or none.</param>
    public static string Create(string path, params string[] sensitiveCells)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.ColumnsXml = "<cols><col min=\"7\" max=\"7\" width=\"0\" customWidth=\"1\" hidden=\"1\"/></cols>";
        data.AddRow(1, builder.Shared("A1", "Báo cáo khách hàng"));
        data.AddRow(2, builder.Shared("A2", "Tên"), builder.Shared("B2", "Điện thoại"));
        data.AddRow(3, [.. sensitiveCells.Select((text, i) => builder.Shared($"{(char)('A' + i)}3", text))]);
        data.AddHiddenRow(5, builder.Shared("A5", "Hàng ẩn"));
        data.AddHiddenRow(6, builder.Shared("A6", "Hàng ẩn khác"));
        XlsxTestFileBuilder.SheetSpec second = builder.AddSheet("Second", "hidden");
        second.ColumnsXml = "<cols><col min=\"1\" max=\"1\" width=\"8\" customWidth=\"1\"/></cols>";
        second.AddHiddenRow(1, builder.Shared("A1", "Sheet ẩn"));
        XlsxTestFileBuilder.SheetSpec deep = builder.AddSheet("Deep", "veryHidden");
        deep.AddRow(1, builder.Shared("A1", "Sheet rất ẩn"));
        builder.Save(path);
        Decorate(path);
        return path;
    }

    /// <summary>The XML of a part of the package, by entry name.</summary>
    public static string Entry(string path, string name)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void Decorate(string path)
    {
        using var document = SpreadsheetDocument.Open(path, true);
        WorkbookPart workbook = document.WorkbookPart!;
        var parts = workbook.Workbook!.Sheets!.Elements<Sheet>().ToDictionary(sheet => sheet.Name!.Value!, sheet => (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!));

        document.PackageProperties.Creator = AuthorAn;
        document.PackageProperties.LastModifiedBy = AuthorCuong;
        document.PackageProperties.Title = Title;
        document.PackageProperties.Keywords = Keywords;
        document.PackageProperties.Created = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        document.PackageProperties.Modified = new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        document.PackageProperties.Revision = "3";
        Feed(document.AddExtendedFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">"
            + $"<TotalTime>9</TotalTime><Application>Microsoft Excel</Application><Manager>{Manager}</Manager><Company>{Company}</Company><HyperlinkBase>{HyperlinkBase}</HyperlinkBase></Properties>");
        Feed(document.AddCustomFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + $"<property fmtid=\"{{D5CDD505-2E9C-101B-9397-08002B2CF9AE}}\" pid=\"2\" name=\"ProjectCode\"><vt:lpwstr>{CustomValue}</vt:lpwstr></property></Properties>");
        FeedBytes(document.AddThumbnailPart(ThumbnailPartType.Jpeg), Encoding.UTF8.GetBytes(ThumbnailMarker));

        // Notes of the Data sheet, with a form control in the same VML drawing; notes of the Second sheet alone in theirs.
        WorksheetPart dataPart = parts["Data"];
        WorksheetPart secondPart = parts["Second"];
        Feed(dataPart.AddNewPart<WorksheetCommentsPart>(), Notes([AuthorAn, AuthorBinh, ThreadedNoteAuthor], [(0, "A1", AuthorAn), (1, "B2", AuthorBinh), (2, "C3", ThreadedNoteAuthor)]));
        string dataVml = AddVml(dataPart, [("A1", 0), ("B2", 1), ("C3", 2)], withButton: true);
        Feed(secondPart.AddNewPart<WorksheetCommentsPart>(), Notes([AuthorCuong, AuthorAnShouting], [(0, "A1", AuthorCuong), (1, "A2", AuthorAnShouting)]));
        string secondVml = AddVml(secondPart, [("A1", 0), ("A2", 1)], withButton: false);

        // The picture of a header stays: it is the other legacy drawing of a sheet, and no note.
        VmlDrawingPart headerPicture = secondPart.AddNewPart<VmlDrawingPart>();
        Feed(headerPicture, "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"LH\" type=\"#_x0000_t75\"><v:imagedata o:title=\"logo\" xmlns:o=\"urn:schemas-microsoft-com:office:office\"/></v:shape></xml>");
        string headerPictureId = secondPart.GetIdOfPart(headerPicture);

        Feed(dataPart.AddNewPart<WorksheetThreadedCommentsPart>(),
            $"<ThreadedComments xmlns=\"{ThreadedNs}\">"
            + $"<threadedComment ref=\"C3\" dT=\"2024-01-01T10:00:00.00\" personId=\"{PersonAn}\" id=\"{{00000000-0000-0000-0000-000000000001}}\"><text>Threaded one</text></threadedComment>"
            + $"<threadedComment ref=\"C3\" dT=\"2024-01-02T10:00:00.00\" personId=\"{PersonDung}\" id=\"{{00000000-0000-0000-0000-000000000002}}\" parentId=\"{{00000000-0000-0000-0000-000000000001}}\"><text>Reply</text></threadedComment></ThreadedComments>");
        Feed(workbook.AddNewPart<WorkbookPersonPart>(),
            $"<personList xmlns=\"{ThreadedNs}\"><person displayName=\"{AuthorAn}\" id=\"{PersonAn}\" userId=\"an@example.com\" providerId=\"Windows Live\"/>"
            + $"<person displayName=\"{AuthorDung}\" id=\"{PersonDung}\" userId=\"dung@example.com\" providerId=\"AD\"/></personList>");

        // The log of a shared workbook: it keeps old values and the names of the users.
        WorkbookRevisionHeaderPart revisions = workbook.AddNewPart<WorkbookRevisionHeaderPart>();
        WorkbookRevisionLogPart log = revisions.AddNewPart<WorkbookRevisionLogPart>();
        string logId = revisions.GetIdOfPart(log);
        Feed(log, $"<revisions xmlns=\"{MainNs}\"><rcc rId=\"1\" sId=\"1\"><oc r=\"A1\" t=\"inlineStr\"><is><t>{OldCellValue}</t></is></oc><nc r=\"A1\"><v>1</v></nc></rcc></revisions>");
        Feed(revisions,
            $"<headers xmlns=\"{MainNs}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" guid=\"{{11111111-1111-1111-1111-111111111111}}\">"
            + $"<header guid=\"{{22222222-2222-2222-2222-222222222222}}\" dateTime=\"2024-01-01T00:00:00\" maxSheetId=\"3\" userName=\"{AuthorAn}\" r:id=\"{logId}\" minRId=\"1\" maxRId=\"1\"><sheetIdMap count=\"1\"><sheetId val=\"1\"/></sheetIdMap></header></headers>");
        Feed(workbook.AddNewPart<WorkbookUserDataPart>(),
            $"<users xmlns=\"{MainNs}\" count=\"1\"><userInfo guid=\"{{33333333-3333-3333-3333-333333333333}}\" name=\"{AuthorAn}\" id=\"0\" dateTime=\"2024-01-01T00:00:00\"/></users>");

        // Printer settings of the pages and the path of the machine in the workbook.
        foreach (WorksheetPart part in new[] { dataPart, secondPart })
        {
            SpreadsheetPrinterSettingsPart printer = part.AddNewPart<SpreadsheetPrinterSettingsPart>();
            FeedBytes(printer, Encoding.UTF8.GetBytes(PrinterName));
            string tail = $"<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/><pageSetup paperSize=\"9\" r:id=\"{part.GetIdOfPart(printer)}\"/>";
            if (part == dataPart)
            {
                tail += $"<legacyDrawing r:id=\"{dataVml}\"/>";
            }
            else
            {
                tail += $"<legacyDrawing r:id=\"{secondVml}\"/><legacyDrawingHF r:id=\"{headerPictureId}\"/>";
            }

            InsertBeforeEnd(part, "</worksheet>", tail);
        }

        InsertBeforeEnd(workbook, "<sheets>",
            $"<fileSharing userName=\"{AuthorAn}\"/>"
            + $"<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"x15\"><x15ac:absPath url=\"{AbsolutePath}\" xmlns:x15ac=\"http://schemas.microsoft.com/office/spreadsheetml/2010/11/ac\"/></mc:Choice></mc:AlternateContent>"
            + "<bookViews><workbookView activeTab=\"1\"/></bookViews>");
    }

    private static string AddVml(WorksheetPart sheet, (string Cell, int Row)[] notes, bool withButton)
    {
        VmlDrawingPart vml = sheet.AddNewPart<VmlDrawingPart>();
        var xml = new StringBuilder(
            "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:x=\"urn:schemas-microsoft-com:office:excel\">"
            + "<o:shapelayout v:ext=\"edit\"><o:idmap v:ext=\"edit\" data=\"1\"/></o:shapelayout>"
            + "<v:shapetype id=\"_x0000_t202\" coordsize=\"21600,21600\" o:spt=\"202\"><v:path gradientshapeok=\"t\" o:connecttype=\"rect\"/></v:shapetype>");
        for (int i = 0; i < notes.Length; i++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<v:shape id=\"_x0000_s{1025 + i}\" type=\"#_x0000_t202\"><v:textbox><div>{NoteText}</div></v:textbox><x:ClientData ObjectType=\"Note\"><x:Row>{notes[i].Row}</x:Row><x:Column>0</x:Column></x:ClientData></v:shape>");
        }

        if (withButton)
        {
            xml.Append("<v:shape id=\"_x0000_s2000\" type=\"#_x0000_t201\"><x:ClientData ObjectType=\"Button\"><x:Anchor>1, 0, 1, 0, 2, 0, 3, 0</x:Anchor></x:ClientData></v:shape>");
        }

        Feed(vml, xml.Append("</xml>").ToString());
        return sheet.GetIdOfPart(vml);
    }

    private static string Notes(string[] authors, (int AuthorId, string Cell, string Author)[] notes)
    {
        var xml = new StringBuilder($"<comments xmlns=\"{MainNs}\"><authors>");
        foreach (string author in authors)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<author>{author}</author>");
        }

        xml.Append("</authors><commentList>");
        foreach ((int authorId, string cell, string author) in notes)
        {
            // Excel starts a note with the name of the author in bold, then the text of the note in the next run.
            string label = author.StartsWith("tc=", StringComparison.Ordinal) ? "[Threaded comment]" : author + ":";
            xml.Append(CultureInfo.InvariantCulture, $"<comment ref=\"{cell}\" authorId=\"{authorId}\"><text><r><rPr><b/><sz val=\"9\"/></rPr><t>{label}</t></r><r><rPr><sz val=\"9\"/></rPr><t xml:space=\"preserve\">\n{NoteText}</t></r></text></comment>");
        }

        return xml.Append("</commentList></comments>").ToString();
    }

    private static void InsertBeforeEnd(OpenXmlPart part, string marker, string insert)
    {
        string xml;
        using (var reader = new StreamReader(part.GetStream(), Encoding.UTF8))
        {
            xml = reader.ReadToEnd();
        }

        FeedBytes(part, new UTF8Encoding(false).GetBytes(xml.Replace(marker, insert + marker, StringComparison.Ordinal)));
    }

    private static void Feed(OpenXmlPart part, string xml) =>
        FeedBytes(part, new UTF8Encoding(false).GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>{xml}"));

    private static void FeedBytes(OpenXmlPart part, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        part.FeedData(stream);
    }
}
