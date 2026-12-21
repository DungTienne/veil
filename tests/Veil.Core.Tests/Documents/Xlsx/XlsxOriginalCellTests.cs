using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>
/// Numeric and date cells carry how the file stored them (plan 24), so that a restore can write the value back as a number or a
/// date. Text cells and every other part carry nothing.
/// </summary>
public sealed class XlsxOriginalCellTests : XlsxApplyTestBase
{
    private static XlsxTestFileBuilder CreateWorkbook(bool date1904 = false)
    {
        var builder = new XlsxTestFileBuilder { Date1904 = date1904 };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Số điện thoại"), builder.Shared("C1", "Ngày sinh"), builder.Shared("D1", "Ghi chú"));
        data.AddRow(
            2,
            builder.Shared("A2", "An"),
            XlsxTestFileBuilder.Number("B2", "912345678"),
            XlsxTestFileBuilder.Number("C2", "36692.75", XlsxTestFileBuilder.StyleDateCustom),
            builder.Shared("D2", "0912345678"));
        data.AddRow(
            3,
            builder.Shared("A3", "Bình"),
            XlsxTestFileBuilder.StringValue("B3", "0987654321"),
            builder.Shared("C3", "15/06/2000"),
            XlsxTestFileBuilder.Inline("D3", "0933445566"));
        return builder;
    }

    private static TextSegment CellSegment(IEnumerable<TextSegment> segments, string reference) =>
        segments.Single(segment => Location(segment) is { Part: XlsxPart.Cell } location && location.CellReference == reference);

    [Fact]
    public async Task ExtractAsync_NumberCell_CarriesTheNumberAsStoredAsync()
    {
        var segments = await ExtractAsync(Save(CreateWorkbook()));

        Assert.Equal(new OriginalCell(OriginalCellKind.Number, "912345678"), CellSegment(segments, "B2").Cell);
    }

    [Fact]
    public async Task ExtractAsync_DateCellUnderABirthHeader_CarriesTheSerialWithItsTimeOfDayAsync()
    {
        var segments = await ExtractAsync(Save(CreateWorkbook()));

        TextSegment date = CellSegment(segments, "C2");
        Assert.Equal("15/06/2000", date.Text);
        Assert.Equal(new OriginalCell(OriginalCellKind.Date, "36692.75"), date.Cell);
    }

    [Fact]
    public async Task ExtractAsync_TextCellsOfEveryStorage_CarryNoCellAsync()
    {
        var segments = await ExtractAsync(Save(CreateWorkbook()));

        Assert.All(["A2", "D2", "B3", "C3", "D3"], reference => Assert.Null(CellSegment(segments, reference).Cell));
    }

    [Fact]
    public async Task ExtractAsync_DateInAWorkbook1904_CarriesTheRawSerialAsync()
    {
        var builder = new XlsxTestFileBuilder { Date1904 = true };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "DOB"));
        data.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", "31000", XlsxTestFileBuilder.StyleDateBuiltIn));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(new OriginalCell(OriginalCellKind.Date, "31000"), CellSegment(segments, "B2").Cell);
    }

    [Fact]
    public async Task Scan_FindingThatCoversTheWholeCell_CarriesTheCellAsync()
    {
        var segments = await ExtractAsync(Save(CreateWorkbook()));
        var scanner = new Scanner(DefaultProfile.Create("test"));

        Finding phone = Assert.Single(scanner.Scan(CellSegment(segments, "B2")).Findings);
        Finding birth = Assert.Single(scanner.Scan(CellSegment(segments, "C2")).Findings);

        Assert.Equal(new OriginalCell(OriginalCellKind.Number, "912345678"), phone.Cell);
        Assert.Equal(new OriginalCell(OriginalCellKind.Date, "36692.75"), birth.Cell);
    }

    [Fact]
    public void Scan_FindingInsideALongerNumberText_CarriesNoCell()
    {
        // Only part of a number is sensitive, so the cell cannot be written back as a number.
        var segment = new TextSegment(new XlsxLocation("doc", 0, "Data", XlsxPart.Cell, "B2"), "x 0912345678 y", "Số điện thoại")
        {
            Cell = new OriginalCell(OriginalCellKind.Number, "x 0912345678 y"),
        };
        var scanner = new Scanner(DefaultProfile.Create("test"));

        Finding finding = Assert.Single(scanner.Scan(segment).Findings);

        Assert.Null(finding.Cell);
    }

    [Fact]
    public void Finding_ToString_DoesNotPrintTheCell()
    {
        var finding = new Finding(new TextLocation("doc", 0), 0, 9, FindingKind.Phone, "912345678", Confidence.High, "r1")
        {
            Cell = new OriginalCell(OriginalCellKind.Number, "912345678"),
        };

        Assert.DoesNotContain("912345678", finding.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TextSegment_Equality_TakesTheCellIntoAccount()
    {
        var location = new TextLocation("doc", 0);
        var plain = new TextSegment(location, "1");
        var number = new TextSegment(location, "1") { Cell = new OriginalCell(OriginalCellKind.Number, "1") };

        Assert.NotEqual(plain, number);
        Assert.Equal(number, new TextSegment(location, "1") { Cell = new OriginalCell(OriginalCellKind.Number, "1") });
    }
}
