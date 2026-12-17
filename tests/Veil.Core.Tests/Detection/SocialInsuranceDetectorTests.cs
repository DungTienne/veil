using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class SocialInsuranceDetectorTests
{
    private readonly SocialInsuranceDetector _detector = new(DetectionTestData.Rule(FindingKind.SocialInsurance));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("BHXH: ")]
    [InlineData("Mã số BHXH ")]
    [InlineData("Sổ bảo hiểm xã hội số ")]
    public void Detect_TenDigitsAfterKeyword_ReturnsHigh(string prefix)
    {
        var finding = Assert.Single(Detect($"{prefix}0123456789."));

        Assert.Equal(FindingKind.SocialInsurance, finding.Kind);
        Assert.Equal("0123456789", finding.Value);
        Assert.Equal(prefix.Length, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.SocialInsurance", finding.RuleId);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Fact]
    public void Detect_KeywordInColumnHeader_ReturnsHigh()
    {
        var finding = Assert.Single(Detect("0123456789", context: "Mã số BHXH"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("0123456789")]
    [InlineData("Mã đơn 1234567890")]
    public void Detect_TenDigitsWithoutKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
        Assert.Empty(Detect(text, context: "Số điện thoại"));
    }

    [Theory]
    [InlineData("BHXH 012345678")] // 9 digits
    [InlineData("BHXH 01234567890")] // 11 digits
    [InlineData("BHXH 123456789A")]
    [InlineData("BHXH A123456789")]
    [InlineData("BHXH 1.234.567.890")]
    public void Detect_KeywordButWrongShape_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MultipleNumbers_ReturnsEachInOrder()
    {
        var findings = Detect("BHXH 0123456789, vợ BHXH 9876543210");

        Assert.Equal(["0123456789", "9876543210"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("BHXH không có số")]
    [InlineData("12345")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new SocialInsuranceDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new SocialInsuranceDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
