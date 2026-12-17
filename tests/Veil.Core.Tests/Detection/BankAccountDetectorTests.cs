using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class BankAccountDetectorTests
{
    private readonly BankAccountDetector _detector = new(DetectionTestData.Rule(FindingKind.BankAccount));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("STK: ", "0011004123456")]
    [InlineData("Số tài khoản ", "123456")]
    [InlineData("Tài khoản: ", "1234567890123456789")]
    [InlineData("A/C ", "0011004123456")]
    [InlineData("Vietcombank ", "0011004123456")]
    [InlineData("STK ", "0011-0041-23456")]
    [InlineData("STK ", "0011.0041.23456")]
    [InlineData("STK ", "0011 0041 2345")]
    [InlineData("STK ", "1903-6789012")]
    public void Detect_NumberAfterKeyword_ReturnsHigh(string prefix, string number)
    {
        var finding = Assert.Single(Detect($"{prefix}{number}."));

        Assert.Equal(FindingKind.BankAccount, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(prefix.Length, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.BankAccount", finding.RuleId);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Số tài khoản")]
    [InlineData("STK")]
    [InlineData("Ngân hàng Techcombank")]
    public void Detect_KeywordInColumnHeader_ReturnsHigh(string header)
    {
        var finding = Assert.Single(Detect("0011004123456", context: header));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("0011004123456")]
    [InlineData("1.234.567")]
    [InlineData("Tổng tiền 1.234.567 đồng")]
    [InlineData("Mã đơn 20240101123456")]
    public void Detect_NumberWithoutKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
        Assert.Empty(Detect(text, context: "Số điện thoại"));
    }

    [Theory]
    [InlineData("STK 12345")] // 5 digits
    [InlineData("STK 12345678901234567890")] // 20 digits
    [InlineData("STK 0011 0041")] // Two groups with a space
    [InlineData("STK 0011.0041-23456")] // Mixed separators
    [InlineData("STK 0011  0041  2345")] // Double space
    [InlineData("STK 123456A")]
    [InlineData("STK A123456")]
    [InlineData("STK 1.2")]
    public void Detect_KeywordButWrongShape_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MoneyAfterAccountKeyword_IsReported()
    {
        // Known limit: a keyword in the window is enough, so grouped money right after one is taken for an account.
        var finding = Assert.Single(Detect("tài khoản 1.234.567 đồng"));

        Assert.Equal("1.234.567", finding.Value);
    }

    [Fact]
    public void Detect_KeywordOnlyWholeWords()
    {
        Assert.Empty(Detect("stkx 0011004123456"));
        Assert.Empty(Detect("Vibrato 0011004123456"));
    }

    [Fact]
    public void Detect_MultipleAccounts_ReturnsEachInOrder()
    {
        var findings = Detect("STK 0011004123456 tại Vietcombank và STK 1903 6789 0123 45");

        Assert.Equal(["0011004123456", "1903 6789 0123 45"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("STK không có số")]
    [InlineData("12345")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new BankAccountDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new BankAccountDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
