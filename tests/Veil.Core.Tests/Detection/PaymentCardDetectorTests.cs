using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class PaymentCardDetectorTests
{
    private readonly PaymentCardDetector _detector = new(DetectionTestData.Rule(FindingKind.PaymentCard));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("4111111111111111")] // Visa 16
    [InlineData("4222222222222")] // Visa 13
    [InlineData("4111111111111111110")] // Visa 19
    [InlineData("5555555555554444")] // Mastercard 51-55
    [InlineData("2221000000000009")] // Mastercard 2221
    [InlineData("2720999999999996")] // Mastercard 2720
    [InlineData("378282246310005")] // Amex 37
    [InlineData("340000000000009")] // Amex 34
    [InlineData("3530111333300000")] // JCB 16
    [InlineData("3528000000000007")] // JCB lower bound
    [InlineData("3589999999999994")] // JCB upper bound
    [InlineData("3530111333300000001")] // JCB 19
    [InlineData("6200000000000005")] // UnionPay 16
    [InlineData("9704123456789015")] // Napas 16 with a valid checksum
    [InlineData("9704123456789012345")] // Napas 19 with a valid checksum
    public void Detect_ValidContiguousCard_ReturnsHighFinding(string number)
    {
        var finding = Assert.Single(Detect($"Thẻ {number}."));

        Assert.Equal(FindingKind.PaymentCard, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(4, finding.Start);
        Assert.Equal(number.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.PaymentCard", finding.RuleId);
    }

    [Theory]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("4111-1111-1111-1111")]
    [InlineData("3782 822463 10005")] // Amex 4-6-5
    [InlineData("3782-822463-10005")]
    [InlineData("4111 1111 1111 1111 110")] // Visa 19, 4-4-4-4-3
    [InlineData("5555 5555 5555 4444")]
    [InlineData("411 1111 1111 1111 1")] // Uneven groups are still one card
    public void Detect_GroupedCard_ReturnsTheWholeGroupedSpan(string number)
    {
        var finding = Assert.Single(Detect($"so: {number} het"));

        Assert.Equal(number, finding.Value);
        Assert.Equal(4, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_CardFollowedByCvvOrDate_IsTrimmedToTheCard()
    {
        var finding = Assert.Single(Detect("4111 1111 1111 1111 123"));

        Assert.Equal("4111 1111 1111 1111", finding.Value);
        Assert.Equal(19, finding.Length);
    }

    [Fact]
    public void Detect_NineSevenZeroFourFailingLuhn_NeedsKeyword()
    {
        Assert.Empty(Detect("9704123456789016"));
        Assert.Empty(Detect("Mã 9704123456789016"));

        var finding = Assert.Single(Detect("Số thẻ ATM: 9704123456789016"));
        Assert.Equal("9704123456789016", finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_NapasFailingLuhn_KeywordInColumnHeader_IsReported()
    {
        var finding = Assert.Single(Detect("9704123456789016", context: "Số thẻ"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("4111111111111112")] // Visa prefix, wrong checksum
    [InlineData("5555555555554445")] // Mastercard prefix, wrong checksum
    [InlineData("1234567890123452")] // Valid checksum, no known network
    [InlineData("411111111111116")] // Visa prefix, 15 digits is not a Visa length
    [InlineData("422222222222222224")] // Visa prefix, 18 digits
    [InlineData("2721999999999995")] // Just above the Mastercard 2-series
    [InlineData("3527000000000008")] // Just below the JCB range
    [InlineData("20240101123456")] // Order number
    [InlineData("1.234.567.890.123")] // Money
    public void Detect_NotACard_ReturnsNothing(string number)
    {
        Assert.Empty(Detect($"Số thẻ {number}"));
    }

    [Theory]
    [InlineData("4111 1111-1111 1111")] // Mixed separators
    [InlineData("4111  1111  1111  1111")] // Double spaces
    [InlineData("4111.1111.1111.1111")] // Dots are money, not card groups
    [InlineData("4111 1111 1111 111")] // 15 digits
    public void Detect_BadGrouping_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("a4111111111111111")]
    [InlineData("4111111111111111b")]
    [InlineData("41111111111111111111")] // 20 digits
    [InlineData("84111111111111111")] // 17 digits that contain a card
    public void Detect_AdjacentToLettersOrDigits_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("0912345678")] // Phone
    [InlineData("079201234567")] // CCCD
    [InlineData("+84 912 345 678")]
    [InlineData("1900 6868")]
    [InlineData("12:30:45")]
    public void Detect_OtherNumbers_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MultipleCards_ReturnsEachInOrder()
    {
        var findings = Detect("A 4111111111111111 và B 5555 5555 5555 4444.");

        Assert.Equal(["4111111111111111", "5555 5555 5555 4444"], findings.Select(finding => finding.Value));
        Assert.True(findings[0].Start < findings[1].Start);
    }

    [Fact]
    public void Detect_KeywordBeforeTheCard_IsRecordedAsEvidence()
    {
        var withKeyword = Assert.Single(Detect("Visa 4111111111111111"));
        var withoutKeyword = Assert.Single(Detect("4111111111111111"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, withKeyword.Evidence);
        Assert.Equal(FindingEvidence.Format, withoutKeyword.Evidence);
        Assert.Equal(Confidence.High, withoutKeyword.Confidence);
    }

    [Fact]
    public void Detect_KeywordInColumnHeader_IsRecordedAsEvidence()
    {
        var finding = Assert.Single(Detect("4111111111111111", context: "Số thẻ"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có số nào ở đây")]
    [InlineData("12 34")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PaymentCardDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new PaymentCardDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
