using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class PassportDetectorTests
{
    private readonly PassportDetector _detector = new(DetectionTestData.Rule(FindingKind.Passport));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("B1234567")]
    [InlineData("C7654321")]
    [InlineData("N0000001")]
    public void Detect_VietnameseFormStartingWithBCN_ReturnsMedium(string number)
    {
        var finding = Assert.Single(Detect($"giấy tờ {number}."));

        Assert.Equal(FindingKind.Passport, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(8, finding.Start);
        Assert.Equal(8, finding.Length);
        Assert.Equal(Confidence.Medium, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
        Assert.Equal("builtin.Passport", finding.RuleId);
    }

    [Theory]
    [InlineData("A1234567")]
    [InlineData("P1234567")]
    [InlineData("Z1234567")]
    [InlineData("AB1234567")] // Two letters need a keyword
    [InlineData("B123456")] // Six digits need a keyword
    [InlineData("B12345678")] // Eight digits need a keyword
    [InlineData("HD2024001")] // Looks like an order number
    public void Detect_OtherFormsWithoutKeyword_ReturnsNothing(string number)
    {
        Assert.Empty(Detect($"mã {number} ok"));
    }

    [Theory]
    [InlineData("A1234567")]
    [InlineData("P1234567")]
    [InlineData("B1234567")]
    [InlineData("AB123456")] // 2 letters, 6 digits
    [InlineData("EC1234567")]
    [InlineData("XY12345678")]
    [InlineData("A123456789")] // 1 letter, 9 digits
    [InlineData("AB123456789")] // 2 letters, 9 digits
    [InlineData("B123456")] // 1 letter, 6 digits
    public void Detect_KeywordBefore_AcceptsForeignForms(string number)
    {
        var finding = Assert.Single(Detect($"Hộ chiếu số {number}"));

        Assert.Equal(number, finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Passport")]
    [InlineData("Số hộ chiếu")]
    [InlineData("Số HC")]
    public void Detect_KeywordInColumnHeader_ReturnsHigh(string header)
    {
        var finding = Assert.Single(Detect("X1234567", context: header));

        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("AB12345")] // 5 digits
    [InlineData("ABC1234567")] // 3 letters
    [InlineData("A1234567890")] // 10 digits
    [InlineData("b1234567")] // Lower case
    [InlineData("1234567")] // No letter
    [InlineData("079201234567")] // CCCD
    [InlineData("0912345678")] // Phone
    public void Detect_KeywordButWrongShape_ReturnsNothing(string number)
    {
        Assert.Empty(Detect($"Hộ chiếu {number}"));
    }

    [Theory]
    [InlineData("xB1234567")]
    [InlineData("B1234567x")]
    [InlineData("1B1234567")]
    [InlineData("B12345678901")]
    public void Detect_AdjacentToLettersOrDigits_ReturnsNothing(string text)
    {
        Assert.Empty(Detect($"Hộ chiếu {text}"));
    }

    [Fact]
    public void Detect_MultiplePassports_ReturnsEachInOrder()
    {
        var findings = Detect("B1234567 và N7654321, hộ chiếu P1111111");

        Assert.Equal(["B1234567", "N7654321"], findings.Take(2).Select(finding => finding.Value));
        Assert.Equal(3, findings.Length);
        Assert.Equal(Confidence.High, findings[2].Confidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có số")]
    [InlineData("B123")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PassportDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new PassportDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
