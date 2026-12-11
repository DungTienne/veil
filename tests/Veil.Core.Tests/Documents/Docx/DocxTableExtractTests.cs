using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Tables of a Word document: header detection, grid columns, merged cells, nested tables and the values of a row.</summary>
public sealed class DocxTableExtractTests : DocxExtractTestBase
{
    private static DocxTableCell? CellOf(TextSegment segment) => Location(segment).Cell;

    private static string TrackedDeletion(string text) =>
        $"<w:del w:id=\"9\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"><w:r><w:delText xml:space=\"preserve\">{text}</w:delText></w:r></w:del>";

    [Fact]
    public async Task ExtractAsync_FirstRowIsTheHeader_CellsBelowGetTheColumnHeaderAndTheRowValuesAsync()
    {
        var source = SaveBody(Table(TextRow("Họ tên", "Điện thoại"), TextRow("An", "0912345678"), TextRow("Bình", "0987654321")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Họ tên", "Điện thoại", "An", "0912345678", "Bình", "0987654321"], Texts(segments));
        Assert.Equal(
            [new(0, 0, 0), new(0, 0, 1), new(0, 1, 0), new(0, 1, 1), new(0, 2, 0), new(0, 2, 1)],
            segments.Select(CellOf).Select(cell => cell!.Value));
        Assert.Equal([null, null, "Họ tên", "Điện thoại", "Họ tên", "Điện thoại"], segments.Select(segment => segment.Context));

        // The header row has no values; the cells of a data row share one list of the header/value pairs of the row.
        Assert.All(segments.Take(2), segment => Assert.Null(segment.Row));
        Assert.Equal([new RowCell("Họ tên", "An"), new RowCell("Điện thoại", "0912345678")], segments[2].Row);
        Assert.Same(segments[2].Row, segments[3].Row);
        Assert.Equal([new RowCell("Họ tên", "Bình"), new RowCell("Điện thoại", "0987654321")], segments[4].Row);
        Assert.NotSame(segments[2].Row, segments[4].Row);
    }

    [Fact]
    public async Task ExtractAsync_RowsMarkedAsRepeatingHeader_TheLastOfTheLeadingGroupIsTheHeaderAsync()
    {
        string title = Row([CellText("Danh sách khách hàng", span: 2)], repeatHeader: true);
        string header = Row([CellText("Họ tên"), CellText("SĐT")], repeatHeader: true);
        var source = SaveBody(Table(title, header, TextRow("An", "0912345678")));

        var segments = await ExtractAsync(source);

        Assert.Equal([null, null, null, "Họ tên", "SĐT"], segments.Select(segment => segment.Context));
        Assert.Equal([null, null, null, 0, 1], segments.Select(segment => Location(segment).Cell!.Value).Select(cell => cell.Row == 2 ? cell.Column : (int?)null));
        Assert.Equal([new RowCell("Họ tên", "An"), new RowCell("SĐT", "0912345678")], segments[3].Row);
    }

    [Fact]
    public async Task ExtractAsync_MarkedRowAfterAnUnmarkedOne_IsDataNotHeaderAsync()
    {
        string marked = Row([CellText("late"), CellText("late 2")], repeatHeader: true);
        var source = SaveBody(Table(TextRow("Họ tên", "SĐT"), marked, TextRow("An", "0912345678")));

        var segments = await ExtractAsync(source);

        Assert.Equal([null, null, "Họ tên", "SĐT", "Họ tên", "SĐT"], segments.Select(segment => segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_GridSpanAndGridBefore_ColumnsFollowTheGridAsync()
    {
        var source = SaveBody(Table(
            Row([CellText("Liên hệ", span: 2), CellText("Ghi chú")]),
            Row([CellText("an.nguyen@example.com"), CellText("0912345678"), CellText("note")]),
            Row([CellText("wide value", span: 2), CellText("tail")]),
            Row([CellText("shifted")], gridBefore: 1)));

        var segments = await ExtractAsync(source);

        Assert.Equal(
            [(0, 0), (0, 2), (1, 0), (1, 1), (1, 2), (2, 0), (2, 2), (3, 1)],
            segments.Select(segment => (Location(segment).Cell!.Value.Row, Location(segment).Cell!.Value.Column)));

        // The merged header covers both its grid columns.
        Assert.Equal(
            [null, null, "Liên hệ", "Liên hệ", "Ghi chú", "Liên hệ", "Ghi chú", "Liên hệ"],
            segments.Select(segment => segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_VerticallyMergedCells_TheContinuationTakesTheTextOfTheFirstCellAsync()
    {
        var source = SaveBody(Table(
            TextRow("Phân loại", "Tên"),
            Row([CellText("Nội bộ", verticalMerge: "restart"), CellText("An")]),
            Row([Cell(Para(), verticalMerge: "continue"), CellText("Bình")]),
            Row([CellText("Công khai"), CellText("Châu")])));

        var segments = await ExtractAsync(source);

        // The empty continuation cell has no segment of its own.
        Assert.Equal(["Phân loại", "Tên", "Nội bộ", "An", "Bình", "Công khai", "Châu"], Texts(segments));
        Assert.Equal([new RowCell("Phân loại", "Nội bộ"), new RowCell("Tên", "Bình")], segments[4].Row);
        Assert.Equal([new RowCell("Phân loại", "Công khai"), new RowCell("Tên", "Châu")], segments[5].Row);
    }

    [Fact]
    public async Task ExtractAsync_NestedTable_IsATableOfItsOwnAndItsParagraphsAreNotCellTextOfTheOuterOneAsync()
    {
        string nested = Table(TextRow("inner head"), TextRow("inner value"));
        var source = SaveBody(
            Table(TextRow("outer head", "outer head 2"), Row([Cell(ParaText("outer value") + nested), CellText("x")])),
            Table(TextRow("second head"), TextRow("second value")));

        var segments = await ExtractAsync(source);

        Assert.Equal(
            ["outer head", "outer head 2", "outer value", "inner head", "inner value", "x", "second head", "second value"],
            Texts(segments));
        Assert.Equal(
            [new(0, 0, 0), new(0, 0, 1), new(0, 1, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 1), new(2, 0, 0), new(2, 1, 0)],
            segments.Select(CellOf).Select(cell => cell!.Value));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], segments.Select(segment => Location(segment).Paragraph));
        Assert.Equal([null, null, "outer head", null, "inner head", "outer head 2", null, "second head"], segments.Select(segment => segment.Context));
        Assert.Equal([new RowCell("outer head", "outer value"), new RowCell("outer head 2", "x")], segments[2].Row);
        Assert.Equal([new RowCell("inner head", "inner value")], segments[4].Row);
    }

    [Fact]
    public async Task ExtractAsync_CellWithSeveralParagraphs_TheRowValueJoinsThemWithLineFeedsAsync()
    {
        var source = SaveBody(Table(TextRow("Địa chỉ", "Tên"), Row([Cell(ParaText("Số 1") + ParaText("Lê Lợi")), CellText("An")])));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Địa chỉ", "Tên", "Số 1", "Lê Lợi", "An"], Texts(segments));
        Assert.All(segments.Skip(2), segment => Assert.Equal([new RowCell("Địa chỉ", "Số 1\nLê Lợi"), new RowCell("Tên", "An")], segment.Row));
        Assert.Equal(["Địa chỉ", "Địa chỉ", "Tên"], segments.Skip(2).Select(segment => segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_ColumnWithoutHeaderText_HasNoContextAndNoRowValueAsync()
    {
        var source = SaveBody(Table(Row([CellText("Tên"), Cell(Para())]), TextRow("An", "secret")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Tên", "An", "secret"], Texts(segments));
        Assert.Equal([null, "Tên", null], segments.Select(segment => segment.Context));
        Assert.Equal([new RowCell("Tên", "An")], segments[2].Row);
    }

    [Fact]
    public async Task ExtractAsync_RowsInsideContentControlsAndDeletedRows_AreReadAsync()
    {
        string deletedRow = Row(
            [Cell($"<w:p><w:pPr><w:rPr><w:del w:id=\"7\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"/></w:rPr></w:pPr>{TrackedDeletion("gone 0912345678")}</w:p>")],
            propertiesXml: "<w:del w:id=\"8\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"/>");
        var source = SaveBody(
            "<w:tbl><w:tblPr/><w:tblGrid/>" + TextRow("Head") + "<w:sdt><w:sdtContent>" + TextRow("wrapped") + "</w:sdtContent></w:sdt>" + deletedRow + TextRow("last") + "</w:tbl>");

        var segments = await ExtractAsync(source);

        Assert.Equal(["Head", "wrapped", "gone 0912345678", "last"], Texts(segments));
        Assert.Equal([DocxContent.Paragraph, DocxContent.Paragraph, DocxContent.DeletedText, DocxContent.Paragraph], segments.Select(segment => Location(segment).Content));

        // The deleted row keeps its place in the row count.
        Assert.Equal([0, 1, 2, 3], segments.Select(segment => CellOf(segment)!.Value.Row));
        Assert.Equal(["wrapped", "last"], Texts(Of(segments)).Skip(1));
    }

    [Fact]
    public async Task ExtractAsync_ParagraphsOfTableCells_AreNumberedWithTheStoryAsync()
    {
        var source = SaveBody(ParaText("before"), Table(TextRow("H"), TextRow("v")), ParaText("after"));

        var segments = await ExtractAsync(source);

        Assert.Equal(["before", "H", "v", "after"], Texts(segments));
        Assert.Equal([0, 1, 2, 3], segments.Select(segment => Location(segment).Paragraph));
        Assert.Equal([null, new(0, 0, 0), new(0, 1, 0), null], segments.Select(CellOf));
    }

    [Fact]
    public async Task ExtractAsync_TableInAHeaderPart_UsesTheSameRulesAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.FinalSection(builder.Header(Table(TextRow("Name", "Phone"), TextRow("An", "0912345678"))));

        var segments = await ExtractAsync(Save(builder));

        var header = Of(segments, DocxPart.Header);
        Assert.Equal(["Name", "Phone", "An", "0912345678"], Texts(header));
        Assert.Equal([null, null, "Name", "Phone"], header.Select(segment => segment.Context));
        Assert.Equal([new RowCell("Name", "An"), new RowCell("Phone", "0912345678")], header[2].Row);
    }
}
