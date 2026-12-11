using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class ColumnDetectorTests
{
    private static Finding[] Detect(ColumnRule rule, TextSegment segment) => [.. new ColumnDetector(rule).Detect(segment)];

    [Fact]
    public void Detect_CellUnderMatchingHeader_ReturnsCustomFindingCoveringTheCell()
    {
        var rule = DetectionTestData.Column("Địa chỉ", id: "col-1");
        var segment = DetectionTestData.SheetSegment("Số 1 Lê Lợi, Hà Nội", context: "Địa chỉ");

        var finding = Assert.Single(Detect(rule, segment));

        Assert.Equal(FindingKind.Custom, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("col-1", finding.RuleId);
        Assert.Equal(0, finding.Start);
        Assert.Equal(segment.Text.Length, finding.Length);
        Assert.Equal(segment.Text, finding.Value);
        Assert.Equal(segment.Location, finding.Location);
    }

    [Fact]
    public void Detect_WordTableParagraphUnderMatchingHeader_ReturnsFinding()
    {
        var segment = new TextSegment(new DocxLocation("doc", DocxPart.Body, 0, 4, Cell: new DocxTableCell(0, 1, 2)), "Số 1 Lê Lợi", "Địa chỉ");

        var finding = Assert.Single(Detect(DetectionTestData.Column("Địa chỉ"), segment));

        Assert.Equal(segment.Text, finding.Value);
    }

    [Theory]
    [InlineData(DocxContent.Paragraph, false)]
    [InlineData(DocxContent.DeletedText, true)]
    [InlineData(DocxContent.FieldCode, true)]
    [InlineData(DocxContent.AltDescription, true)]
    public void Detect_WordTextOutsideATableCellValue_ReturnsNothing(DocxContent content, bool inCell)
    {
        var location = new DocxLocation("doc", DocxPart.Body, 0, 4, content, Cell: inCell ? new DocxTableCell(0, 1, 2) : null);

        Assert.Empty(Detect(DetectionTestData.Column("Địa chỉ"), new TextSegment(location, "value", "Địa chỉ")));
    }

    [Fact]
    public void Detect_FormulaLiteralUnderMatchingHeader_ReturnsFinding()
    {
        var segment = DetectionTestData.SheetSegment("Hà Nội", context: "Địa chỉ", part: XlsxPart.Formula);

        Assert.Single(Detect(DetectionTestData.Column("Địa chỉ"), segment));
    }

    [Theory]
    [InlineData("Tên", "Tên khách hàng", true)]
    [InlineData("Tên", "Họ và Tên", true)]
    [InlineData("Tên", "Tên", true)]
    [InlineData("Tên", "Tênh", false)]
    [InlineData("Tên", "Mã tên riêng", true)]
    [InlineData("Tên", "Ten", false)]
    [InlineData("Tên", "TÊN", true)]
    [InlineData("tên", "Họ Tên", true)]
    [InlineData("Địa chỉ", "Địa  chỉ liên hệ", true)]
    [InlineData("Địa chỉ", "Địa-chỉ", false)]
    [InlineData("SĐT", "Số SĐT (di động)", true)]
    public void Detect_HeaderMatching_IsWholeWordCaseInsensitiveAndDiacriticSensitive(string rule, string header, bool expected)
    {
        var segment = DetectionTestData.SheetSegment("value", context: header);

        Assert.Equal(expected, Detect(DetectionTestData.Column(rule), segment).Length == 1);
    }

    [Fact]
    public void Detect_DecomposedHeader_MatchesComposedRule()
    {
        string header = "Địa chỉ".Normalize(NormalizationForm.FormD);
        Assert.NotEqual("Địa chỉ", header);

        Assert.Single(Detect(DetectionTestData.Column("Địa chỉ"), DetectionTestData.SheetSegment("x", context: header)));
    }

    [Fact]
    public void Detect_DecomposedRule_MatchesComposedHeader()
    {
        string rule = "Địa chỉ".Normalize(NormalizationForm.FormD);

        Assert.Single(Detect(DetectionTestData.Column(rule), DetectionTestData.SheetSegment("x", context: "Địa chỉ")));
    }

    [Fact]
    public void Detect_SurroundingWhitespace_IsNotCovered()
    {
        var segment = DetectionTestData.SheetSegment("  Hà Nội \t", context: "Địa chỉ");

        var finding = Assert.Single(Detect(DetectionTestData.Column("Địa chỉ"), segment));

        Assert.Equal(2, finding.Start);
        Assert.Equal("Hà Nội".Length, finding.Length);
        Assert.Equal("Hà Nội", finding.Value);
    }

    [Fact]
    public void Detect_DecomposedCellText_MapsSpanBackToOriginalText()
    {
        string text = " " + "Đường Lê Lợi".Normalize(NormalizationForm.FormD) + "  ";
        var segment = DetectionTestData.SheetSegment(text, context: "Địa chỉ");

        var finding = Assert.Single(Detect(DetectionTestData.Column("Địa chỉ"), segment));

        Assert.Equal(1, finding.Start);
        Assert.Equal(text.Trim(), finding.Value);
        Assert.Equal(text.Trim().Length, finding.Length);
    }

    [Fact]
    public void Detect_NumericCell_IsCovered()
    {
        var segment = DetectionTestData.SheetSegment("912345678", context: "Điện thoại");

        Assert.Equal("912345678", Assert.Single(Detect(DetectionTestData.Column("Điện thoại"), segment)).Value);
    }

    [Fact]
    public void Detect_NoContext_ReturnsNothing()
    {
        Assert.Empty(Detect(DetectionTestData.Column("Tên"), DetectionTestData.SheetSegment("An")));
    }

    [Fact]
    public void Detect_ContextNotMatching_ReturnsNothing()
    {
        Assert.Empty(Detect(DetectionTestData.Column("Tên"), DetectionTestData.SheetSegment("An", context: "Email")));
    }

    [Theory]
    [InlineData(XlsxPart.Note)]
    [InlineData(XlsxPart.ThreadedComment)]
    [InlineData(XlsxPart.HeaderFooter)]
    [InlineData(XlsxPart.Hyperlink)]
    [InlineData(XlsxPart.DataValidation)]
    [InlineData(XlsxPart.Drawing)]
    [InlineData(XlsxPart.Chart)]
    [InlineData(XlsxPart.AltText)]
    [InlineData(XlsxPart.SmartArt)]
    public void Detect_PartOtherThanCellOrFormula_ReturnsNothing(XlsxPart part)
    {
        var segment = DetectionTestData.SheetSegment("An", context: "Tên", part: part);

        Assert.Empty(Detect(DetectionTestData.Column("Tên"), segment));
    }

    [Fact]
    public void Detect_LocationNotXlsx_ReturnsNothing()
    {
        Assert.Empty(Detect(DetectionTestData.Column("Tên"), DetectionTestData.Segment("An", context: "Tên")));
    }

    [Fact]
    public void Detect_BlankCell_ReturnsNothing()
    {
        Assert.Empty(Detect(DetectionTestData.Column("Tên"), DetectionTestData.SheetSegment(" \t ", context: "Tên")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Detect_BlankRuleHeader_ReturnsNothing(string header)
    {
        Assert.Empty(Detect(DetectionTestData.Column(header), DetectionTestData.SheetSegment("An", context: "Tên")));
    }

    [Fact]
    public void Detect_SameHeaderAskedTwice_UsesTheCacheWithTheSameAnswer()
    {
        var detector = new ColumnDetector(DetectionTestData.Column("Tên"));
        var segment = DetectionTestData.SheetSegment("An", context: "Họ tên");

        Assert.Single(detector.Detect(segment));
        Assert.Single(detector.Detect(segment));
    }

    [Fact]
    public void Detect_ManyDistinctHeaders_StillAnswersCorrectly()
    {
        var detector = new ColumnDetector(DetectionTestData.Column("Tên"));
        for (int i = 0; i < 5000; i++)
        {
            Assert.Empty(detector.Detect(DetectionTestData.SheetSegment("x", context: $"Cột {i}")));
        }

        Assert.Single(detector.Detect(DetectionTestData.SheetSegment("x", context: "Tên 5001")));
    }

    [Fact]
    public void Detect_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new ColumnDetector(null!));
        Assert.Throws<ArgumentNullException>(() => new ColumnDetector(DetectionTestData.Column("Tên")).Detect(null!));
    }
}
