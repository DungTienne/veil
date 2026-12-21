using System.IO.Compression;
using System.Security.Cryptography;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class XlsxHandlerExtractTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-xlsx-" + Guid.NewGuid().ToString("N"))).FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        // Files can be read-only or open (tests of the source guarantees): clear the attributes first.
        foreach (string file in Directory.EnumerateFiles(_folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    private static async Task<List<TextSegment>> ToListAsync(IAsyncEnumerable<TextSegment> segments)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in segments)
        {
            list.Add(segment);
        }

        return list;
    }

    private DocumentSource Save(XlsxTestFileBuilder builder, string name = "book.xlsx") =>
        DocumentSource.FromFile(builder.Save(Path.Combine(_folder, name)));

    private DocumentSource WriteBytes(byte[] bytes, string name = "broken.xlsx")
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return DocumentSource.FromFile(path);
    }

    private static Task<List<TextSegment>> ExtractAsync(DocumentSource source) =>
        ToListAsync(new XlsxHandler().ExtractAsync(source, Token));

    private static XlsxLocation Location(TextSegment segment) => Assert.IsType<XlsxLocation>(segment.Location);

    private static List<TextSegment> OfPart(List<TextSegment> segments, XlsxPart part) =>
        segments.Where(segment => Location(segment).Part == part).ToList();

    private static XlsxTestFileBuilder SingleSheet(out XlsxTestFileBuilder.SheetSpec sheet, string name = "Data")
    {
        var builder = new XlsxTestFileBuilder();
        sheet = builder.AddSheet(name);
        return builder;
    }

    [Fact]
    public void Type_IsXlsx()
    {
        Assert.Equal(DocumentType.Xlsx, new XlsxHandler().Type);
    }

    [Fact]
    public async Task ExtractAsync_SharedInlineRichAndPhoneticText_ReturnsVisibleTextAsync()
    {
        var builder = SingleSheet(out var sheet, "Customers");
        sheet.AddRow(
            1,
            builder.Shared("A1", "Nguyen Van A"),
            XlsxTestFileBuilder.Inline("B1", "a@example.com"),
            builder.SharedRich("C1", "tran.b@", "example.com"),
            XlsxTestFileBuilder.InlineRich("D1", "0912", "345678"),
            builder.SharedWithPhonetic("E1", "Tanaka", "phonetic-only"),
            builder.Shared("F1", "Nguyen Van A"));
        var source = Save(builder);

        var segments = await ExtractAsync(source);

        Assert.Equal(
            ["Nguyen Van A", "a@example.com", "tran.b@example.com", "0912345678", "Tanaka", "Nguyen Van A"],
            segments.Select(segment => segment.Text));
        Assert.Equal(
            ["A1", "B1", "C1", "D1", "E1", "F1"],
            segments.Select(segment => Location(segment).CellReference));
        Assert.All(segments, segment =>
        {
            XlsxLocation location = Location(segment);
            Assert.Equal(source.DocumentId, location.DocumentId);
            Assert.Equal(0, location.SheetIndex);
            Assert.Equal("Customers", location.SheetName);
            Assert.Equal(XlsxPart.Cell, location.Part);
            Assert.Equal(0, location.Index);
            Assert.Null(segment.Context);
        });
    }

    [Fact]
    public async Task ExtractAsync_NumericCells_ReturnsRawStoredNumberAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(
            1,
            XlsxTestFileBuilder.Number("A1", "912345678"),
            XlsxTestFileBuilder.Number("B1", "1500", XlsxTestFileBuilder.StyleCurrency),
            XlsxTestFileBuilder.Number("C1", "1.5E+3", XlsxTestFileBuilder.StyleScientific),
            XlsxTestFileBuilder.Number("D1", string.Empty));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["912345678", "1500", "1.5E+3"], segments.Select(segment => segment.Text));
    }

    [Fact]
    public async Task ExtractAsync_DateBooleanAndErrorCells_AreSkippedAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(
            1,
            XlsxTestFileBuilder.Number("A1", "45000", XlsxTestFileBuilder.StyleDateBuiltIn),
            XlsxTestFileBuilder.Number("B1", "45001", XlsxTestFileBuilder.StyleDateCustom),
            XlsxTestFileBuilder.Number("C1", "45002", XlsxTestFileBuilder.StyleDateLocale),
            XlsxTestFileBuilder.Number("D1", "0.5", XlsxTestFileBuilder.StyleElapsed),
            XlsxTestFileBuilder.IsoDate("E1", "2024-01-01T00:00:00"),
            XlsxTestFileBuilder.Boolean("F1", value: true),
            XlsxTestFileBuilder.ErrorCell("G1"),
            XlsxTestFileBuilder.Number("H1", "777"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["777"], segments.Select(segment => segment.Text));
    }

    [Fact]
    public async Task ExtractAsync_FormulaCells_ReturnsUnescapedStringLiteralsOnlyAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(
            1,
            XlsxTestFileBuilder.Formula("A1", "CONCATENATE(\"Mr \"\"A\"\" \",\"\",\"tail\",B1)", "stored result 0912345678"),
            XlsxTestFileBuilder.Formula("B1", "A1*2", "1824691356", cachedIsText: false),
            XlsxTestFileBuilder.Formula("C1", "'My \"Sheet\"'!A1&\"after\"", "stored"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["Mr \"A\" ", "tail", "after"], segments.Select(segment => segment.Text));
        Assert.All(segments, segment => Assert.Equal(XlsxPart.Formula, Location(segment).Part));
        Assert.Equal([("A1", 0), ("A1", 2), ("C1", 0)], segments.Select(segment => (Location(segment).CellReference, Location(segment).Index)));
    }

    [Fact]
    public async Task ExtractAsync_SharedFormulaMemberWithoutText_ReturnsNothingAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.Rows.Add("<row r=\"1\"><c r=\"A1\" t=\"str\"><f t=\"shared\" ref=\"A1:A2\" si=\"0\">\"x\"&amp;\"y\"</f><v>xy</v></c></row>");
        sheet.Rows.Add("<row r=\"2\"><c r=\"A2\" t=\"str\"><f t=\"shared\" si=\"0\"/><v>xy</v></c></row>");

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["x", "y"], segments.Select(segment => segment.Text));
    }

    [Fact]
    public async Task ExtractAsync_Notes_ReturnsNoteTextWithCellReferenceAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.Notes.Add(("B3", "Note: call 0912345678"));
        sheet.Notes.Add(("C4", "  "));

        var notes = OfPart(await ExtractAsync(Save(builder)), XlsxPart.Note);

        TextSegment note = Assert.Single(notes);
        Assert.Equal("Note: call 0912345678", note.Text);
        Assert.Equal("B3", Location(note).CellReference);
        Assert.Null(note.Context);
    }

    [Fact]
    public async Task ExtractAsync_ThreadedComments_ReturnsEveryCommentWithOrdinalAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.ThreadedComments.Add(("C3", "Threaded: write to a.nguyen@example.com"));
        sheet.ThreadedComments.Add(("C3", "Reply text"));

        var comments = OfPart(await ExtractAsync(Save(builder)), XlsxPart.ThreadedComment);

        Assert.Equal(["Threaded: write to a.nguyen@example.com", "Reply text"], comments.Select(segment => segment.Text));
        Assert.Equal([("C3", 0), ("C3", 1)], comments.Select(segment => (Location(segment).CellReference, Location(segment).Index)));
    }

    [Fact]
    public async Task ExtractAsync_HeaderFooter_ReturnsEachNonEmptySectionWithoutCodesAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.HeaderFooterXml = "<oddHeader>&amp;LPhone 0912345678&amp;CPage &amp;P</oddHeader><evenFooter>Even footer text</evenFooter><firstHeader>First header text</firstHeader><firstFooter> </firstFooter>";

        var segments = OfPart(await ExtractAsync(Save(builder)), XlsxPart.HeaderFooter);

        // Index is 3 * slot + section: slot 0 left and center, slot 3 (even footer) center, slot 4 (first header) center.
        Assert.Equal(
            [("Phone 0912345678", 0), ("Page  ", 1), ("Even footer text", 10), ("First header text", 13)],
            segments.Select(segment => (segment.Text, Location(segment).Index)));
        Assert.All(segments, segment => Assert.Null(Location(segment).CellReference));
    }

    [Fact]
    public async Task ExtractAsync_DrawingText_ReturnsParagraphsAndSkipsAlternateContentFallbackAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.DrawingParagraphs.AddRange(["Text box line 1", "Text box ||line 2"]);
        sheet.AlternateContentParagraph = "Alternate content text";

        var drawings = OfPart(await ExtractAsync(Save(builder)), XlsxPart.Drawing);

        Assert.Equal(
            [("Text box line 1", 0), ("Text box line 2", 1), ("Alternate content text", 2)],
            drawings.Select(segment => (segment.Text, Location(segment).Index)));
    }

    [Fact]
    public async Task ExtractAsync_Chart_ReturnsTitlesButNotCachedValuesAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.Chart = new XlsxTestFileBuilder.ChartSpec("Chart title text", "Axis title text", "Chart text box");

        var segments = await ExtractAsync(Save(builder));

        var charts = OfPart(segments, XlsxPart.Chart);
        Assert.Equal(
            [("Chart title text", 0), ("Axis title text", 1), ("Chart text box", 2)],
            charts.Select(segment => (segment.Text, Location(segment).Index)));
        Assert.DoesNotContain(segments, segment => segment.Text == "Nguyen Van A");
    }

    [Fact]
    public async Task ExtractAsync_DataValidation_ReturnsListLiteralsOnlyAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.DataValidations.Add("<dataValidation type=\"list\" sqref=\"A3:A10\"><formula1>\"Alpha,Beta,Gamma\"</formula1></dataValidation>");
        sheet.DataValidations.Add("<dataValidation type=\"list\" sqref=\"B1\"><formula1>$K$1:$K$3</formula1></dataValidation>");
        sheet.DataValidations.Add("<dataValidation type=\"whole\" operator=\"between\" sqref=\"C1\"><formula1>1</formula1><formula2>9</formula2></dataValidation>");
        sheet.DataValidations.Add("<dataValidation type=\"list\" sqref=\"D1 D5\"><formula1>\"Say \"\"hi\"\",x\"</formula1></dataValidation>");
        sheet.DataValidations.Add("<dataValidation type=\"list\" sqref=\"E1\"><formula1>\"a\"&amp;\"b\"</formula1></dataValidation>");

        var rules = OfPart(await ExtractAsync(Save(builder)), XlsxPart.DataValidation);

        Assert.Equal(
            [("Alpha,Beta,Gamma", "A3:A10", 0), ("Say \"hi\",x", "D1 D5", 3)],
            rules.Select(segment => (segment.Text, Location(segment).CellReference, Location(segment).Index)));
    }

    [Fact]
    public async Task ExtractAsync_HiddenSheetRowAndColumn_AreIncludedAsync()
    {
        var builder = XlsxTestFileBuilder.CreateFullSample();

        var segments = await ExtractAsync(Save(builder));

        Assert.Contains(segments, segment => segment.Text == "Hidden row person" && Location(segment).CellReference == "A5");
        Assert.Contains(segments, segment => segment.Text == "Hidden column text" && Location(segment).CellReference == "G3");
        Assert.Contains(segments, segment => segment.Text == "Hidden sheet text" && Location(segment).SheetIndex == 2 && Location(segment).SheetName == "Secret");
    }

    [Fact]
    public async Task ExtractAsync_FullSample_ReturnsEveryKindOfPartAsync()
    {
        var segments = await ExtractAsync(Save(XlsxTestFileBuilder.CreateFullSample()));

        var counts = segments.GroupBy(segment => Location(segment).Part).ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(1, counts[XlsxPart.Formula]);
        Assert.Equal(1, counts[XlsxPart.Note]);
        Assert.Equal(2, counts[XlsxPart.ThreadedComment]);
        Assert.Equal(4, counts[XlsxPart.HeaderFooter]);
        Assert.Equal(3, counts[XlsxPart.Drawing]);
        Assert.Equal(3, counts[XlsxPart.Chart]);
        Assert.Equal(1, counts[XlsxPart.DataValidation]);
        Assert.True(counts[XlsxPart.Cell] >= 10);
    }

    [Fact]
    public void Save_FullSample_ContainsPivotTableChartAndCalcChainForTheWriterTests()
    {
        string path = XlsxTestFileBuilder.CreateFullSample().Save(Path.Combine(_folder, "sample.xlsx"));

        using var document = SpreadsheetDocument.Open(path, false);
        WorkbookPart workbook = document.WorkbookPart!;
        Assert.NotNull(workbook.CalculationChainPart);
        Assert.Single(workbook.PivotTableCacheDefinitionParts);
        Assert.Single(workbook.WorksheetParts.SelectMany(sheet => sheet.PivotTableParts));
        Assert.Single(workbook.WorksheetParts.Select(sheet => sheet.DrawingsPart).OfType<DrawingsPart>().SelectMany(drawings => drawings.ChartParts));
        Assert.Single(workbook.WorksheetParts.SelectMany(sheet => sheet.WorksheetThreadedCommentsParts));
    }

    [Fact]
    public async Task ExtractAsync_TitleRowAboveHeader_UsesHeaderTextAsContextBelowItAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Customer report"));
        sheet.AddRow(2, builder.Shared("A2", "Name"), builder.Shared("B2", "Phone"), builder.Shared("C2", "Email"));
        sheet.AddRow(
            3,
            builder.Shared("A3", "Nguyen Van A"),
            XlsxTestFileBuilder.Number("B3", "912345678"),
            XlsxTestFileBuilder.Inline("C3", "a@example.com"),
            XlsxTestFileBuilder.Inline("D3", "no header here"),
            XlsxTestFileBuilder.Formula("E3", "\"lit\"", "lit"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [
                ("Customer report", (string?)null), ("Name", null), ("Phone", null), ("Email", null),
                ("Nguyen Van A", "Name"), ("912345678", "Phone"), ("a@example.com", "Email"), ("no header here", null), ("lit", null),
            ],
            segments.Select(segment => (segment.Text, segment.Context)));
    }

    [Fact]
    public async Task ExtractAsync_FormulaLiteralBelowHeader_GetsColumnHeaderAsContextAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Remark"));
        sheet.AddRow(2, XlsxTestFileBuilder.Inline("A2", "x"), XlsxTestFileBuilder.Formula("B2", "\"literal\"", "literal"));
        sheet.Notes.Add(("B2", "note text"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal("Remark", segments.Single(segment => segment.Text == "literal").Context);
        Assert.Null(segments.Single(segment => segment.Text == "note text").Context);
    }

    [Fact]
    public async Task ExtractAsync_RowsWithOneTextOrNumbersBeforeHeader_SkipsThemWhenLookingForHeaderAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Title only"));
        sheet.AddRow(2, builder.Shared("A2", "Total"), XlsxTestFileBuilder.Number("B2", "5"));
        sheet.AddRow(4, builder.Shared("A4", "Name"), builder.Shared("C4", "Phone"));
        sheet.AddRow(5, builder.Shared("A5", "value A"), builder.Shared("B5", "value B"), builder.Shared("C5", "value C"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal("Name", segments.Single(segment => segment.Text == "value A").Context);
        Assert.Null(segments.Single(segment => segment.Text == "value B").Context);
        Assert.Equal("Phone", segments.Single(segment => segment.Text == "value C").Context);
        Assert.Null(segments.Single(segment => segment.Text == "Total").Context);
    }

    [Fact]
    public async Task ExtractAsync_RowBelowHeader_CarriesTheValueCellsOfItsRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Customer report"));
        sheet.AddRow(2, builder.Shared("A2", "Name"), builder.Shared("B2", "Type"), builder.Shared("C2", "Remark"), builder.Shared("D2", "Phone"));
        sheet.AddRow(
            3,
            builder.Shared("A3", "Nguyen Van A"),
            builder.Shared("B3", "Internal"),
            XlsxTestFileBuilder.Formula("C3", "\"literal\"", "literal"),
            XlsxTestFileBuilder.Number("D3", "912345678"),
            XlsxTestFileBuilder.Inline("E3", "no header"));
        sheet.AddRow(4, builder.Shared("A4", "Tran Thi B"), builder.Shared("B4", "Public"));

        var segments = await ExtractAsync(Save(builder));

        RowCell[] expectedRow3 = [new("Name", "Nguyen Van A"), new("Type", "Internal"), new("Phone", "912345678")];
        foreach (string text in new[] { "Nguyen Van A", "Internal", "literal", "912345678", "no header" })
        {
            Assert.Equal(expectedRow3, segments.Single(segment => segment.Text == text).Row);
        }

        // One list is shared by all the segments of the row.
        Assert.Same(
            segments.Single(segment => segment.Text == "Nguyen Van A").Row,
            segments.Single(segment => segment.Text == "literal").Row);
        RowCell[] expectedRow4 = [new("Name", "Tran Thi B"), new("Type", "Public")];
        Assert.Equal(expectedRow4, segments.Single(segment => segment.Text == "Tran Thi B").Row);
        Assert.Equal(expectedRow4, segments.Single(segment => segment.Text == "Public").Row);
    }

    [Fact]
    public async Task ExtractAsync_HeaderRowAndRowsAboveIt_HaveNoRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Customer report"));
        sheet.AddRow(2, builder.Shared("A2", "Name"), builder.Shared("B2", "Type"));
        sheet.AddRow(3, builder.Shared("A3", "value A"), builder.Shared("B3", "value B"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Null(segments.Single(segment => segment.Text == "Customer report").Row);
        Assert.Null(segments.Single(segment => segment.Text == "Name").Row);
        Assert.Null(segments.Single(segment => segment.Text == "Type").Row);
        Assert.NotNull(segments.Single(segment => segment.Text == "value A").Row);
    }

    [Fact]
    public async Task ExtractAsync_SheetWithoutHeader_HasNoRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), XlsxTestFileBuilder.Number("B1", "1"));
        sheet.AddRow(2, builder.Shared("A2", "value"), builder.Shared("B2", "value 2"));

        var segments = await ExtractAsync(Save(builder));

        Assert.NotEmpty(segments);
        Assert.All(segments, segment => Assert.Null(segment.Row));
    }

    [Fact]
    public async Task ExtractAsync_RowWithOnlyUnheaderedOrFormulaCells_HasNoRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Remark"));
        sheet.AddRow(2, XlsxTestFileBuilder.Formula("B2", "\"literal\"", "literal"), XlsxTestFileBuilder.Inline("C2", "no header"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Null(segments.Single(segment => segment.Text == "literal").Row);
        Assert.Null(segments.Single(segment => segment.Text == "no header").Row);
    }

    [Fact]
    public async Task ExtractAsync_RowCellsAndNotesAndHeaderFooter_NotesHaveNoRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Type"));
        sheet.AddRow(2, builder.Shared("A2", "An"), builder.Shared("B2", "Internal"));
        sheet.Notes.Add(("A2", "note text"));
        sheet.HeaderFooterXml = "<oddHeader>Header text</oddHeader>";

        var segments = await ExtractAsync(Save(builder));

        Assert.Null(segments.Single(segment => segment.Text == "note text").Row);
        Assert.Null(segments.Single(segment => segment.Text == "Header text").Row);
        Assert.NotNull(segments.Single(segment => segment.Text == "An").Row);
    }

    [Fact]
    public async Task ExtractAsync_SegmentsBelowHeader_KeepFileOrderAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Type"));
        sheet.AddRow(2, builder.Shared("A2", "a2"), XlsxTestFileBuilder.Formula("B2", "\"f2\"", "f2"), builder.Shared("C2", "c2"));
        sheet.AddRow(3, builder.Shared("A3", "a3"), builder.Shared("B3", "b3"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["Name", "Type", "a2", "f2", "c2", "a3", "b3"], segments.Select(segment => segment.Text));
    }

    [Fact]
    public async Task ExtractAsync_NoHeaderInFirstTenRows_ReturnsNoContextAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Name"), XlsxTestFileBuilder.Number("B1", "1"));
        sheet.AddRow(11, builder.Shared("A11", "Late header"), builder.Shared("B11", "Other"));
        sheet.AddRow(12, builder.Shared("A12", "value"), builder.Shared("B12", "value 2"));

        var segments = await ExtractAsync(Save(builder));

        Assert.All(segments, segment => Assert.Null(segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_CellsWithoutReference_AreNumberedFromRowAndPositionAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.Rows.Add("<row r=\"3\"><c t=\"inlineStr\"><is><t>first</t></is></c><c t=\"inlineStr\"><is><t>second</t></is></c></row>");

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["A3", "B3"], segments.Select(segment => Location(segment).CellReference));
    }

    [Fact]
    public async Task ExtractAsync_ChartSheet_ReturnsChartTextWithSheetIndexAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        builder.AddChartSheet("Chart1", new XlsxTestFileBuilder.ChartSpec("Sheet chart title", "Sheet axis title"));
        var source = Save(builder);

        var charts = OfPart(await ExtractAsync(source), XlsxPart.Chart);

        Assert.Equal(2, new XlsxHandler().GetSheetCount(source));
        Assert.Equal(["Sheet chart title", "Sheet axis title"], charts.Select(segment => segment.Text));
        Assert.All(charts, segment => Assert.Equal(("Chart1", 1), (Location(segment).SheetName, Location(segment).SheetIndex)));
    }
    [Fact]
    public void GetSheetCount_FullSample_CountsHiddenSheets()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        Assert.Equal(3, new XlsxHandler().GetSheetCount(source));
    }

    [Fact]
    public void GetSheetNames_FullSample_ListsEverySheetInWorkbookOrderHiddenOnesIncluded()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        Assert.Equal(["Data", "Pivot", "Secret"], new XlsxHandler().GetSheetNames(source));
    }

    [Fact]
    public void GetSheetNames_ChartSheetAndNamesWithSpecialCharacters_AreListedAtTheirSheetIndex()
    {
        var builder = SingleSheet(out var sheet, "Khách & hàng");
        sheet.AddRow(1, builder.Shared("A1", "x"));
        builder.AddChartSheet("Biểu đồ", new XlsxTestFileBuilder.ChartSpec("Title", "Axis"));
        var source = Save(builder);
        var handler = new XlsxHandler();

        IReadOnlyList<string> names = handler.GetSheetNames(source);

        Assert.Equal(["Khách & hàng", "Biểu đồ"], names);
        Assert.Equal(handler.GetSheetCount(source), names.Count);
    }

    [Fact]
    public void GetSheetNames_TextSource_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new XlsxHandler().GetSheetNames(DocumentSource.FromText("hello")));
    }

    [Fact]
    public void GetSheetNames_DamagedFile_ThrowsDocumentReadExceptionCorrupted()
    {
        var source = WriteBytes("not a workbook"u8.ToArray());

        var failure = Assert.Throws<DocumentReadException>(() => new XlsxHandler().GetSheetNames(source));

        Assert.Equal(FileErrorCode.Corrupted, failure.Code);
    }

    [Fact]
    public async Task ExtractSheetAsync_EachSheet_TogetherEqualsExtractAsync()
    {
        var handler = new XlsxHandler();
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        var all = await ToListAsync(handler.ExtractAsync(source, Token));
        var perSheet = new List<TextSegment>();
        for (int index = 0; index < handler.GetSheetCount(source); index++)
        {
            var sheetSegments = await ToListAsync(handler.ExtractSheetAsync(source, index, Token));
            Assert.All(sheetSegments, segment => Assert.Equal(index, Location(segment).SheetIndex));
            Assert.NotEmpty(sheetSegments);
            perSheet.AddRange(sheetSegments);
        }

        Assert.Equal(all, perSheet);
    }

    [Fact]
    public async Task SheetReader_EachSheetInParallel_TogetherEqualsExtractAsync()
    {
        var handler = new XlsxHandler();
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        var all = await ToListAsync(handler.ExtractAsync(source, Token));
        XlsxSheetReader reader = handler.CreateSheetReader(source);
        Assert.Equal(handler.GetSheetCount(source), reader.SheetCount);
        var perSheet = await Task.WhenAll(Enumerable.Range(0, reader.SheetCount)
            .Select(index => Task.Run(() => ToListAsync(reader.ExtractSheetAsync(index, Token)), Token)));

        Assert.Equal(all, perSheet.SelectMany(segments => segments));
    }

    [Fact]
    public async Task SheetReader_IndexOutOfRange_ThrowsLikeTheHandlerAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        XlsxSheetReader reader = new XlsxHandler().CreateSheetReader(source);

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ExtractSheetAsync(-1, Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ToListAsync(reader.ExtractSheetAsync(reader.SheetCount, Token)));
    }

    [Fact]
    public void CreateSheetReader_TextSource_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new XlsxHandler().CreateSheetReader(DocumentSource.FromText("hello")));
    }

    [Fact]
    public async Task ExtractSheetAsync_IndexPastLastSheet_ThrowsWhileEnumeratingAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ToListAsync(new XlsxHandler().ExtractSheetAsync(source, 3, Token)));
    }

    [Fact]
    public void ExtractSheetAsync_NegativeIndex_ThrowsAtTheCall()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        Assert.Throws<ArgumentOutOfRangeException>(() => new XlsxHandler().ExtractSheetAsync(source, -1, Token));
    }

    [Fact]
    public void ExtractAsync_TextSource_ThrowsArgumentExceptionAtTheCall()
    {
        var handler = new XlsxHandler();

        Assert.Throws<ArgumentException>(() => handler.ExtractAsync(DocumentSource.FromText("hello"), Token));
        Assert.Throws<ArgumentException>(() => handler.GetSheetCount(DocumentSource.FromText("hello")));
        Assert.Throws<ArgumentException>(() => handler.ExtractSheetAsync(DocumentSource.FromText("hello"), 0, Token));
    }

    [Fact]
    public void ExtractAsync_OtherFileType_ThrowsArgumentExceptionAtTheCall()
    {
        var source = DocumentSource.FromFile(Path.Combine(_folder, "letter.docx"));

        Assert.Throws<ArgumentException>(() => new XlsxHandler().ExtractAsync(source, Token));
    }

    [Fact]
    public void ExtractAsync_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new XlsxHandler().ExtractAsync(null!, Token));
    }

    [Fact]
    public async Task ExtractAsync_EncryptedFile_ThrowsPasswordProtectedAsync()
    {
        // Office wraps an encrypted workbook in an OLE compound file with an EncryptionInfo stream.
        var source = WriteBytes(CompoundFileTestBuilder.Create("EncryptionInfo", "EncryptedPackage"));

        var extract = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));
        var count = Assert.Throws<DocumentReadException>(() => new XlsxHandler().GetSheetCount(source));

        Assert.Equal(FileErrorCode.PasswordProtected, extract.Code);
        Assert.Equal(FileErrorCode.PasswordProtected, count.Code);
    }

    [Fact]
    public async Task ExtractAsync_OtherCompoundFile_ThrowsUnsupportedFormatAsync()
    {
        // A binary .xls renamed to .xlsx is a compound file too, but it has no EncryptionInfo stream.
        var source = WriteBytes(CompoundFileTestBuilder.Create("Workbook", "SummaryInformation"));

        var extract = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));
        var count = Assert.Throws<DocumentReadException>(() => new XlsxHandler().GetSheetCount(source));

        Assert.Equal(FileErrorCode.UnsupportedFormat, extract.Code);
        Assert.Equal(FileErrorCode.UnsupportedFormat, count.Code);
    }

    [Fact]
    public async Task ExtractAsync_DamagedCompoundFile_ThrowsUnsupportedFormatAsync()
    {
        byte[] bytes = CompoundFileTestBuilder.Create("EncryptionInfo");
        var truncated = WriteBytes(bytes[..600], "truncated.xlsx");
        var garbage = WriteBytes([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[512]], "garbage.xlsx");

        var first = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(truncated));
        var second = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(garbage));

        Assert.Equal(FileErrorCode.UnsupportedFormat, first.Code);
        Assert.Equal(FileErrorCode.UnsupportedFormat, second.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is plain text, not a zip package")]
    [InlineData("P")]
    public async Task ExtractAsync_NotAZipPackage_ThrowsCorruptedAsync(string content)
    {
        var source = WriteBytes(System.Text.Encoding.UTF8.GetBytes(content));

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("plain text", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_TruncatedPackage_ThrowsCorruptedAsync()
    {
        string path = XlsxTestFileBuilder.CreateFullSample().Save(Path.Combine(_folder, "whole.xlsx"));
        byte[] bytes = File.ReadAllBytes(path);
        var source = WriteBytes(bytes[..(bytes.Length / 2)]);

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_ZipWithoutWorkbook_ThrowsCorruptedAsync()
    {
        string path = Path.Combine(_folder, "other.xlsx");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("hello.txt").Open());
            writer.Write("Secret text that must not leak");
        }

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(DocumentSource.FromFile(path)));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("Secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_DamagedSheetXml_ThrowsCorruptedWithoutContentAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.RawXml = "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Secret value</t></is></c><c r=\"B1\"";
        var source = Save(builder);

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("Secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_FileOpenForWritingElsewhere_ThrowsLockedAsync()
    {
        var source = Save(SingleSheetWithText());
        using var holder = new FileStream(source.FilePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Locked, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_ReadOnlyFile_IsReadAndLeftUnchangedAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        File.SetAttributes(source.FilePath!, FileAttributes.ReadOnly);
        string hashBefore = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source.FilePath!)));

        var segments = await ExtractAsync(source);

        Assert.NotEmpty(segments);
        Assert.Equal(hashBefore, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source.FilePath!))));
    }

    [Fact]
    public async Task ExtractAsync_AlreadyCancelledToken_ThrowsOperationCanceledAsync()
    {
        var source = Save(SingleSheetWithText());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ToListAsync(new XlsxHandler().ExtractAsync(source, cts.Token)));
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileStreamingRows_StopsAsync()
    {
        var builder = SingleSheet(out var sheet);
        for (int row = 1; row <= 200; row++)
        {
            sheet.AddRow(row, XlsxTestFileBuilder.Inline($"A{row}", "value " + row));
        }

        var source = Save(builder);
        using var cts = new CancellationTokenSource();
        int read = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TextSegment segment in new XlsxHandler().ExtractAsync(source, cts.Token))
            {
                Assert.NotNull(segment);
                read++;
                if (read == 5)
                {
                    await cts.CancelAsync();
                }
            }
        });

        Assert.Equal(5, read);
    }

    [Fact]
    public async Task ExtractAsync_Hyperlinks_ReturnsTargetTooltipAndDifferingDisplayAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(
            1,
            builder.Shared("A1", "Nguyen Van A"),
            XlsxTestFileBuilder.Inline("B1", "a@example.com"),
            XlsxTestFileBuilder.Inline("C1", "phone"),
            XlsxTestFileBuilder.Formula("D1", "\"x\"", "x"));
        sheet.Hyperlinks.Add(new XlsxTestFileBuilder.HyperlinkSpec("A1", Location: "Data!B1", Tooltip: "Go to a@example.com"));
        sheet.Hyperlinks.Add(new XlsxTestFileBuilder.HyperlinkSpec("B1", Target: "mailto:a@example.com", Display: "a@example.com"));
        sheet.Hyperlinks.Add(new XlsxTestFileBuilder.HyperlinkSpec("C1", Target: "tel:+84912345678", Display: "Call now"));
        sheet.Hyperlinks.Add(new XlsxTestFileBuilder.HyperlinkSpec("D1", Target: "ftp://example.com/file", Display: "ftp"));
        sheet.Hyperlinks.Add(new XlsxTestFileBuilder.HyperlinkSpec("E1:F2", Target: "https://example.com/x", Display: "range display"));

        var segments = OfPart(await ExtractAsync(Save(builder)), XlsxPart.Hyperlink);

        // Targets and tooltips come in file order; display texts that differ from their cell come last.
        Assert.Equal(
            [
                ("A1", 1, "Go to a@example.com"), ("B1", 3, "mailto:a@example.com"), ("C1", 6, "tel:+84912345678"),
                ("E1:F2", 12, "https://example.com/x"), ("C1", 8, "Call now"), ("D1", 11, "ftp"), ("E1:F2", 14, "range display"),
            ],
            segments.Select(segment => (Location(segment).CellReference!, Location(segment).Index, segment.Text)));
    }

    [Fact]
    public async Task ExtractAsync_AltText_ReturnsDescriptionAndTitleAndSkipsFallbackAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.AlternateContentParagraph = "shape text";
        sheet.AlternateContentAltText = "Alt in choice";
        sheet.AltTextShapes.Add(("Desc 0912345678", "Title one"));
        sheet.AltTextShapes.Add((null, "Only title"));
        sheet.AltTextShapes.Add(("Only desc", null));

        var segments = OfPart(await ExtractAsync(Save(builder)), XlsxPart.AltText);

        // The Choice shape is object 0 (its Fallback copy is skipped), the others are 1 to 3.
        Assert.Equal(
            [(0, "Alt in choice"), (2, "Desc 0912345678"), (3, "Title one"), (5, "Only title"), (6, "Only desc")],
            segments.Select(segment => (Location(segment).Index, segment.Text)));
        Assert.All(segments, segment => Assert.Null(Location(segment).CellReference));
    }

    [Fact]
    public async Task ExtractAsync_SmartArt_ReturnsDataParagraphsNotThePersistedDrawingAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.SmartArtParagraphs.AddRange(["Node one", "Node two"]);

        var segments = OfPart(await ExtractAsync(Save(builder)), XlsxPart.SmartArt);

        // Paragraph 0 is the empty one of the document point.
        Assert.Equal([(1, "Node one"), (2, "Node two")], segments.Select(segment => (Location(segment).Index, segment.Text)));
    }

    private static XlsxTestFileBuilder SingleSheetWithText()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "some text"));
        return builder;
    }
}
