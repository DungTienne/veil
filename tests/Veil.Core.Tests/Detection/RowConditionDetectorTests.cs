using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class RowConditionDetectorTests
{
    private static readonly RowCell[] _internalRow =
    [
        new("Họ tên", "Nguyễn Văn An"),
        new("Phân loại", "Nội bộ"),
        new("Ghi chú", "ghi chú nào đó"),
    ];

    private static Finding[] Detect(RowConditionRule rule, TextSegment segment) => [.. new RowConditionDetector(rule).Detect(segment)];

    private static TextSegment Cell(string text, IReadOnlyList<RowCell>? row, string? context = "Họ tên", XlsxPart part = XlsxPart.Cell) =>
        DetectionTestData.SheetSegment(text, context, row, part);

    private static RowConditionRule Rule(string header = "Phân loại", string value = "Nội bộ", string id = "row-1") =>
        DetectionTestData.RowCondition(header, value, id: id);

    [Fact]
    public void Detect_WordTableParagraphOfAMatchingRow_ReturnsFinding()
    {
        var segment = new TextSegment(new DocxLocation("doc", DocxPart.Body, 0, 4, Cell: new DocxTableCell(0, 1, 0)), "Nguyễn Văn An", "Họ tên", _internalRow);
        var outside = segment with { Location = new DocxLocation("doc", DocxPart.Body, 0, 4, DocxContent.DeletedText, Cell: new DocxTableCell(0, 1, 0)) };

        Assert.Single(Detect(Rule(), segment));
        Assert.Empty(Detect(Rule(), outside));
    }

    [Fact]
    public void Detect_RowMatchesCondition_ReturnsFindingForEveryCellOfTheRow()
    {
        var rule = Rule();

        foreach (RowCell cell in _internalRow)
        {
            var finding = Assert.Single(Detect(rule, Cell(cell.Text, _internalRow, cell.Header)));

            Assert.Equal(FindingKind.Custom, finding.Kind);
            Assert.Equal(Confidence.High, finding.Confidence);
            Assert.Equal("row-1", finding.RuleId);
            Assert.Equal(0, finding.Start);
            Assert.Equal(cell.Text, finding.Value);
        }
    }

    [Fact]
    public void Detect_FormulaLiteralOfMatchingRow_ReturnsFinding()
    {
        var finding = Assert.Single(Detect(Rule(), Cell("literal", _internalRow, "Ghi chú", XlsxPart.Formula)));

        Assert.Equal("literal", finding.Value);
    }

    [Fact]
    public void Detect_ConditionCellOnTheLeftOrRight_StillSelectsTheRow()
    {
        RowCell[] conditionFirst = [new("Phân loại", "Nội bộ"), new("Họ tên", "An")];
        RowCell[] conditionLast = [new("Họ tên", "An"), new("Phân loại", "Nội bộ")];

        Assert.Single(Detect(Rule(), Cell("An", conditionFirst)));
        Assert.Single(Detect(Rule(), Cell("An", conditionLast)));
    }

    [Fact]
    public void Detect_ValueDiffers_ReturnsNothing()
    {
        RowCell[] row = [new("Họ tên", "An"), new("Phân loại", "Công khai")];

        Assert.Empty(Detect(Rule(), Cell("An", row)));
    }

    [Theory]
    [InlineData("Nội bộ", "Nội bộ", true)]
    [InlineData("Nội bộ", "  nội bộ  ", true)]
    [InlineData("Nội bộ", "NỘI BỘ", true)]
    [InlineData("Nội  bộ", "nội\tbộ", true)]
    [InlineData("Nội bộ", "Nội bộ", true)]
    [InlineData("Nội bộ", "Nội\n  bộ", true)]
    [InlineData("  Nội   bộ ", "Nội bộ", true)]
    [InlineData("Nội bộ", "Nội bộ.", false)]
    [InlineData("Nội bộ", "Nội bộ mật", false)]
    [InlineData("Nội bộ", "Noi bo", false)]
    [InlineData("Nội bộ", "Nộibộ", false)]
    [InlineData("Nội bộ", "", false)]
    [InlineData("A", "a", true)]
    [InlineData("10", "10", true)]
    [InlineData("10", "100", false)]
    public void Detect_ConditionValue_IsEqualAfterTrimCollapseAndIgnoringCase(string ruleValue, string cellText, bool expected)
    {
        RowCell[] row = [new("Họ tên", "An"), new("Phân loại", cellText)];

        Assert.Equal(expected, Detect(Rule(value: ruleValue), Cell("An", row)).Length == 1);
    }

    [Fact]
    public void Detect_DecomposedCellValue_EqualsComposedRuleValue()
    {
        RowCell[] row = [new("Họ tên", "An"), new("Phân loại", "Nội bộ".Normalize(NormalizationForm.FormD))];

        Assert.Single(Detect(Rule(), Cell("An", row)));
    }

    [Fact]
    public void Detect_DecomposedRuleValue_EqualsComposedCellValue()
    {
        var rule = Rule(value: "Nội bộ".Normalize(NormalizationForm.FormD));
        RowCell[] row = [new("Họ tên", "An"), new("Phân loại", "NỘI BỘ")];

        Assert.Single(Detect(rule, Cell("An", row)));
    }

    [Theory]
    [InlineData("Phân loại", "Phân loại", true)]
    [InlineData("Phân loại", "Phân loại hồ sơ", true)]
    [InlineData("phân loại", "PHÂN LOẠI", true)]
    [InlineData("Phân loại", "Phan loai", false)]
    [InlineData("Loại", "Phân loại", true)]
    [InlineData("Loại", "Phân  Loại", true)]
    [InlineData("Loại", "Loại hồ sơ", true)]
    [InlineData("Loại", "Loạit", false)]
    public void Detect_ColumnHeader_IsWholeWordCaseInsensitiveAndDiacriticSensitive(string ruleHeader, string header, bool expected)
    {
        RowCell[] row = [new("Họ tên", "An"), new(header, "Nội bộ")];

        Assert.Equal(expected, Detect(Rule(ruleHeader), Cell("An", row)).Length == 1);
    }

    [Fact]
    public void Detect_DecomposedHeader_MatchesComposedRuleHeader()
    {
        RowCell[] row = [new("Họ tên", "An"), new("Phân loại".Normalize(NormalizationForm.FormD), "Nội bộ")];

        Assert.Single(Detect(Rule(), Cell("An", row)));
    }

    [Fact]
    public void Detect_SeveralColumnsMatchTheHeader_AnyOfThemCanSelectTheRow()
    {
        RowCell[] row = [new("Loại 1", "Công khai"), new("Loại 2", "Nội bộ"), new("Họ tên", "An")];

        Assert.Single(Detect(Rule("Loại"), Cell("An", row)));
    }

    [Fact]
    public void Detect_ConditionOnlyInAnotherColumn_DoesNotSelectTheRow()
    {
        RowCell[] row = [new("Họ tên", "Nội bộ"), new("Phân loại", "Công khai")];

        Assert.Empty(Detect(Rule(), Cell("Nội bộ", row)));
    }

    [Fact]
    public void Detect_SurroundingWhitespaceOfTheCell_IsNotCovered()
    {
        var finding = Assert.Single(Detect(Rule(), Cell("  An  ", _internalRow)));

        Assert.Equal(2, finding.Start);
        Assert.Equal(2, finding.Length);
        Assert.Equal("An", finding.Value);
    }

    [Fact]
    public void Detect_DecomposedCellOfSelectedRow_MapsSpanBackToOriginalText()
    {
        string text = "Đường Lê Lợi".Normalize(NormalizationForm.FormD) + " ";

        var finding = Assert.Single(Detect(Rule(), Cell(text, _internalRow)));

        Assert.Equal(0, finding.Start);
        Assert.Equal(text.TrimEnd(), finding.Value);
    }

    [Fact]
    public void Detect_NoRow_ReturnsNothing()
    {
        Assert.Empty(Detect(Rule(), Cell("An", row: null)));
    }

    [Fact]
    public void Detect_EmptyRow_ReturnsNothing()
    {
        Assert.Empty(Detect(Rule(), Cell("An", row: [])));
    }

    [Theory]
    [InlineData(XlsxPart.Note)]
    [InlineData(XlsxPart.ThreadedComment)]
    [InlineData(XlsxPart.HeaderFooter)]
    [InlineData(XlsxPart.Hyperlink)]
    [InlineData(XlsxPart.DataValidation)]
    public void Detect_PartOtherThanCellOrFormula_ReturnsNothing(XlsxPart part)
    {
        Assert.Empty(Detect(Rule(), Cell("An", _internalRow, part: part)));
    }

    [Fact]
    public void Detect_LocationNotXlsx_ReturnsNothing()
    {
        var segment = new TextSegment(new TextLocation("doc", 0), "An", "Họ tên", _internalRow);

        Assert.Empty(Detect(Rule(), segment));
    }

    [Fact]
    public void Detect_BlankCellOfSelectedRow_ReturnsNothing()
    {
        Assert.Empty(Detect(Rule(), Cell(" ", _internalRow)));
    }

    [Theory]
    [InlineData("", "Nội bộ")]
    [InlineData("  ", "Nội bộ")]
    [InlineData("Phân loại", "")]
    [InlineData("Phân loại", "   ")]
    public void Detect_BlankRuleHeaderOrValue_ReturnsNothing(string header, string value)
    {
        RowCell[] row = [new("Phân loại", ""), new("", "Nội bộ"), new("Họ tên", "An")];

        Assert.Empty(Detect(Rule(header, value), Cell("An", row)));
    }

    [Fact]
    public void Detect_SegmentsOfOneRow_ShareTheVerdictAndTwoRowsAreEvaluatedSeparately()
    {
        var detector = new RowConditionDetector(Rule());
        RowCell[] publicRow = [new("Họ tên", "An"), new("Phân loại", "Công khai")];

        Assert.Single(detector.Detect(Cell("a", _internalRow)));
        Assert.Single(detector.Detect(Cell("b", _internalRow)));
        Assert.Empty(detector.Detect(Cell("c", publicRow)));
        Assert.Empty(detector.Detect(Cell("d", publicRow)));
        Assert.Single(detector.Detect(Cell("e", _internalRow)));
    }

    [Fact]
    public void Detect_ParallelCalls_AreConsistent()
    {
        var detector = new RowConditionDetector(Rule());
        RowCell[] publicRow = [new("Họ tên", "An"), new("Phân loại", "Công khai")];

        Parallel.For(0, 200, index =>
        {
            bool internalRow = index % 2 == 0;
            int count = detector.Detect(Cell("x", internalRow ? _internalRow : publicRow)).Count();
            Assert.Equal(internalRow ? 1 : 0, count);
        });
    }

    [Fact]
    public void Detect_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new RowConditionDetector(null!));
        Assert.Throws<ArgumentNullException>(() => new RowConditionDetector(Rule()).Detect(null!));
    }

    [Fact]
    public void RowCell_ToString_HidesTheText()
    {
        string printed = new RowCell("Họ tên", "Nguyễn Văn An").ToString();

        Assert.DoesNotContain("Nguyễn", printed, StringComparison.Ordinal);
        Assert.Contains("Họ tên", printed, StringComparison.Ordinal);
        Assert.Contains("***(13)", printed, StringComparison.Ordinal);
    }
}
