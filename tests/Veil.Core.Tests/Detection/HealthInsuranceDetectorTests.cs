using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class HealthInsuranceDetectorTests
{
    private readonly HealthInsuranceDetector _detector = new(DetectionTestData.Rule(FindingKind.HealthInsurance));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("DN4012345678901")]
    [InlineData("HC1012345678901")]
    [InlineData("GD5987654321098")]
    [InlineData("DN 4 012345678901")]
    [InlineData("DN4 012345678901")]
    [InlineData("DN 4012345678901")]
    public void Detect_OldCardNumber_ReturnsHighWithoutKeyword(string number)
    {
        var finding = Assert.Single(Detect($"thẻ: {number}."));

        Assert.Equal(FindingKind.HealthInsurance, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(5, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.HealthInsurance", finding.RuleId);
    }

    [Fact]
    public void Detect_OldCardNumberWithKeyword_RecordsEvidence()
    {
        var finding = Assert.Single(Detect("BHYT DN4012345678901"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("dn4012345678901")] // Lower case
    [InlineData("DN0012345678901")] // Level 0
    [InlineData("DN6012345678901")] // Level 6
    [InlineData("DN401234567890")] // 11 digits
    [InlineData("DN40123456789012")] // 13 digits
    [InlineData("D4012345678901")] // One letter
    [InlineData("ADN4012345678901")] // Three letters
    [InlineData("DN  4012345678901")] // Double space
    public void Detect_BadOldCardNumber_ReturnsNothing(string number)
    {
        Assert.Empty(Detect(number));
    }

    [Fact]
    public void Detect_NewCardNumberWithKeyword_ReturnsHigh()
    {
        var finding = Assert.Single(Detect("Thẻ BHYT: 0123456789"));

        Assert.Equal("0123456789", finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Bảo hiểm y tế")]
    [InlineData("BHYT")]
    public void Detect_NewCardNumberKeywordInColumnHeader_ReturnsHigh(string header)
    {
        var finding = Assert.Single(Detect("0123456789", context: header));

        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Fact]
    public void Detect_ColumnHeaderWithoutKeywordWords_ReturnsNothing()
    {
        Assert.Empty(Detect("0123456789", context: "Số điện thoại"));
    }

    [Theory]
    [InlineData("0123456789")]
    [InlineData("0912345678")]
    [InlineData("Mã đơn 1234567890")]
    public void Detect_TenDigitsWithoutKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("BHYT 012345678")] // 9 digits
    [InlineData("BHYT 01234567890")] // 11 digits
    [InlineData("BHYT 079201234567")] // CCCD
    [InlineData("BHYT 123456789A")]
    [InlineData("BHYT A0123456789")]
    [InlineData("BHYT 1.234.567.890")]
    public void Detect_KeywordButWrongShape_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MultipleNumbers_ReturnsEachInOrder()
    {
        var findings = Detect("BHYT 0123456789; thẻ cũ DN4012345678901 và HC 1 987654321098");

        Assert.Equal(["0123456789", "DN4012345678901", "HC 1 987654321098"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có số")]
    [InlineData("12345")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new HealthInsuranceDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new HealthInsuranceDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
