using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class TaxCodeDetectorTests
{
    // Public tax codes with a valid check digit: FPT, Vinamilk and Viettel.
    private const string ValidCode = "0101248141";
    private const string ValidCodeVinamilk = "0300588569";
    private const string ValidCodeViettel = "0100109106";
    private const string InvalidCheckCode = "0101248142";

    private readonly TaxCodeDetector _detector = new(DetectionTestData.Rule(FindingKind.TaxCode));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData(ValidCode)]
    [InlineData(InvalidCheckCode)] // A keyword is enough even when the check digit is wrong
    [InlineData("079201234567")] // 12-digit personal code
    [InlineData("0101248141-001")]
    [InlineData("0101248142-001")]
    [InlineData("0101248141 - 001")]
    [InlineData("0101248141 -001")]
    [InlineData("0101248141- 999")]
    public void Detect_KeywordBefore_ReturnsHighFinding(string code)
    {
        var finding = Assert.Single(Detect($"MST: {code}."));

        Assert.Equal(FindingKind.TaxCode, finding.Kind);
        Assert.Equal(code, finding.Value);
        Assert.Equal(5, finding.Start);
        Assert.Equal(code.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.TaxCode", finding.RuleId);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Mã số thuế")]
    [InlineData("Mã số doanh nghiệp")]
    [InlineData("MST")]
    [InlineData("Tax code")]
    public void Detect_KeywordInColumnHeader_ReturnsHighFinding(string header)
    {
        var finding = Assert.Single(Detect(ValidCode, context: header));

        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData(ValidCode + "-001")]
    [InlineData(ValidCodeVinamilk + "-002")]
    [InlineData(ValidCodeViettel + " - 123")]
    public void Detect_BranchFormWithValidCheckDigitAndNoKeyword_ReturnsMedium(string code)
    {
        var finding = Assert.Single(Detect($"Chi nhánh {code} Hà Nội"));

        Assert.Equal(code, finding.Value);
        Assert.Equal(Confidence.Medium, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Theory]
    [InlineData(InvalidCheckCode + "-001")] // Wrong check digit
    [InlineData(ValidCode)] // Plain 10 digits without keyword
    [InlineData(ValidCodeVinamilk)]
    [InlineData("0912345678")] // Phone number
    [InlineData("079201234567")] // CCCD
    [InlineData("1234567890")]
    [InlineData(ValidCode + "-000")] // Branch 000 does not exist
    public void Detect_NoKeyword_ReturnsNothing(string code)
    {
        Assert.Empty(Detect($"Giá trị {code} ghi nhận"));
    }

    [Theory]
    [InlineData("MST 0101248141-0012")] // Branch has 4 digits
    [InlineData("MST 0101248141-12")] // Branch has 2 digits
    [InlineData("MST 01012481411")] // 11 digits
    [InlineData("MST 0101248141123")] // 13 digits
    [InlineData("MST 123456789")] // 9 digits
    [InlineData("MST A0101248141")]
    [InlineData("MST 0101248141B")]
    [InlineData("MST 1.234.567.890")] // Money
    public void Detect_KeywordButWrongShape_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_KeywordBefore_ZeroBranchIsStillRejected()
    {
        Assert.Empty(Detect("MST 0101248141-000"));
    }

    [Fact]
    public void Detect_PhoneNumberWithTaxKeyword_IsReported()
    {
        // The overlap with the phone detector is settled by the pipeline (keyword wins), not here.
        var finding = Assert.Single(Detect("MST: 0912345678"));

        Assert.Equal("0912345678", finding.Value);
    }

    [Fact]
    public void Detect_MultipleCodes_ReturnsEachInOrder()
    {
        var findings = Detect($"MST {ValidCode}, chi nhánh {ValidCodeVinamilk}-001 và MST 079201234567");

        Assert.Equal([ValidCode, ValidCodeVinamilk + "-001", "079201234567"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("MST không có")]
    [InlineData("12345")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new TaxCodeDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new TaxCodeDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
