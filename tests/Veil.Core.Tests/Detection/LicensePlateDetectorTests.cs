using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class LicensePlateDetectorTests
{
    private readonly LicensePlateDetector _detector = new(DetectionTestData.Rule(FindingKind.LicensePlate));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("30A-123.45")]
    [InlineData("30A-12345")]
    [InlineData("30A-1234")]
    [InlineData("59X1-123.45")]
    [InlineData("59-X1 123.45")]
    [InlineData("59-X1-123.45")]
    [InlineData("29LD-123.45")]
    [InlineData("29LD-12345")]
    [InlineData("29-LD 123.45")]
    [InlineData("30A 123.45")]
    [InlineData("30A 12345")]
    [InlineData("51F - 123.45")]
    [InlineData("51F - 12345")]
    [InlineData("99AB-12345")]
    [InlineData("11A-12345")]
    [InlineData("80NG-1234")]
    public void Detect_WrittenOutPlate_ReturnsHighWithoutKeyword(string plate)
    {
        var finding = Assert.Single(Detect($"xe {plate}, màu đỏ"));

        Assert.Equal(FindingKind.LicensePlate, finding.Kind);
        Assert.Equal(plate, finding.Value);
        Assert.Equal(3, finding.Start);
        Assert.Equal(plate.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
        Assert.Equal("builtin.LicensePlate", finding.RuleId);
    }

    [Theory]
    [InlineData("30A12345")]
    [InlineData("59X112345")]
    [InlineData("29LD12345")]
    [InlineData("30A123456")]
    public void Detect_CompactPlate_NeedsKeyword(string plate)
    {
        Assert.Empty(Detect($"mã {plate}"));

        var finding = Assert.Single(Detect($"Biển số {plate}"));
        Assert.Equal(plate, finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Biển số")]
    [InlineData("BKS")]
    [InlineData("Biển kiểm soát")]
    public void Detect_CompactPlateKeywordInColumnHeader_ReturnsHigh(string header)
    {
        var finding = Assert.Single(Detect("30A12345", context: header));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("12A 2024")] // A room or a year, not a plate
    [InlineData("30A 1234")]
    public void Detect_SpacedPlateWithFourPlainDigits_NeedsKeyword(string plate)
    {
        Assert.Empty(Detect($"phòng {plate}"));

        var finding = Assert.Single(Detect($"BKS {plate}"));
        Assert.Equal(plate, finding.Value);
    }

    [Fact]
    public void Detect_DashedPlateWithYearLikeNumber_IsReported()
    {
        Assert.Equal("30A-2024", Assert.Single(Detect("30A-2024")).Value);
    }

    [Theory]
    [InlineData("2024-12345")] // No letters
    [InlineData("10A-12345")] // 10 is not a province code
    [InlineData("00A-12345")]
    [InlineData("30a-12345")] // Lower case
    [InlineData("30A-123")] // Too few digits
    [InlineData("30A-123456")] // Too many digits
    [InlineData("30A-12.345")]
    [InlineData("30A-12345.6")] // Decimal number
    [InlineData("30ABC-12345")] // Three letters
    [InlineData("30A12-12345")] // Letter, two digits
    [InlineData("12-A 1234")] // A single letter after a dash needs a digit
    [InlineData("3A-12345")] // One digit province
    [InlineData("SKU30A-12345")] // Part of a longer code
    [InlineData("30A-12345B")]
    [InlineData("130A-12345")]
    public void Detect_NotAPlate_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("0912345678")] // Phone
    [InlineData("079201234567")] // CCCD
    [InlineData("30/12/2024")] // Date
    [InlineData("12-12-2024")]
    [InlineData("1.234.567.890")]
    [InlineData("DH2024-00123")]
    [InlineData("B1234567")] // Passport
    [InlineData("Biển số 30-12345")] // No series letters
    public void Detect_OtherValues_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_TrailingSentencePunctuation_IsNotPartOfThePlate()
    {
        Assert.Equal("30A-12345", Assert.Single(Detect("Xe 30A-12345.")).Value);
        Assert.Equal("30A-12345", Assert.Single(Detect("Xe 30A-12345, đã bán")).Value);
    }

    [Fact]
    public void Detect_MultiplePlates_ReturnsEachInTextOrder()
    {
        var findings = Detect("BKS 30A12345 và 51F-123.45; 29LD-12345");

        Assert.Equal(["30A12345", "51F-123.45", "29LD-12345"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có biển số")]
    [InlineData("30A-1")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new LicensePlateDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new LicensePlateDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
