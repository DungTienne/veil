using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class DriverLicenseDetectorTests
{
    private readonly DriverLicenseDetector _detector = new(DetectionTestData.Rule(FindingKind.DriverLicense));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("079201234567")] // 12 digits
    [InlineData("A123456789")] // Old form with one letter
    [InlineData("AB12345678")] // Old form with two letters
    [InlineData("012345678")] // 9 digits
    [InlineData("123456")] // 6 digits
    public void Detect_NumberAfterKeyword_ReturnsHigh(string number)
    {
        var finding = Assert.Single(Detect($"GPLX: {number}."));

        Assert.Equal(FindingKind.DriverLicense, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(6, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.DriverLicense", finding.RuleId);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Giấy phép lái xe số ")]
    [InlineData("Bằng lái: ")]
    [InlineData("Driver license ")]
    public void Detect_OtherKeywords_ReturnHigh(string prefix)
    {
        Assert.Single(Detect($"{prefix}079201234567"));
    }

    [Fact]
    public void Detect_KeywordInColumnHeader_ReturnsHigh()
    {
        var finding = Assert.Single(Detect("079201234567", context: "Số GPLX"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("079201234567")]
    [InlineData("A123456789")]
    [InlineData("Mã đơn 123456789012")]
    public void Detect_WithoutKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
        Assert.Empty(Detect(text, context: "Số điện thoại"));
    }

    [Theory]
    [InlineData("GPLX 12345")] // 5 digits
    [InlineData("GPLX 1234567890123")] // 13 digits
    [InlineData("GPLX ABC123456789")] // Three letters
    [InlineData("GPLX a123456789")] // Lower case
    [InlineData("GPLX 0792-0123-4567")]
    [InlineData("GPLX 123456789012A")]
    public void Detect_KeywordButWrongShape_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("GPLX không có số")]
    [InlineData("123")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DriverLicenseDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new DriverLicenseDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
