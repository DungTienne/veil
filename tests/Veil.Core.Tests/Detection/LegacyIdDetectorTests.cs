using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class LegacyIdDetectorTests
{
    private readonly LegacyIdDetector _detector = new(DetectionTestData.Rule(FindingKind.LegacyId));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("123456789")]
    [InlineData("012345678")]
    [InlineData("987654321")]
    public void Detect_NineContiguousDigits_ReturnsMediumFinding(string number)
    {
        var finding = Assert.Single(Detect($"Số {number} ghi chú"));

        Assert.Equal(FindingKind.LegacyId, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(3, finding.Start);
        Assert.Equal(9, finding.Length);
        Assert.Equal(Confidence.Medium, finding.Confidence);
        Assert.Equal("builtin.LegacyId", finding.RuleId);
    }

    [Theory]
    [InlineData("Mã đơn DH20231215001")]
    [InlineData("Tổng 1.250.000.000")]
    [InlineData("Ngày 12/05/2023")]
    [InlineData("123 456 789")]
    [InlineData("123.456.789")]
    [InlineData("12345678")]
    [InlineData("1234567890")]
    [InlineData("12345678901")]
    [InlineData("123456789012")]
    [InlineData("a.b@example.com")]
    [InlineData("")]
    [InlineData("Không có số")]
    public void Detect_LookAlike_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("CMND: 123456789")]
    [InlineData("cmnd 123456789")]
    [InlineData("Chứng minh nhân dân: 123456789")]
    [InlineData("CHUNG MINH ND 123456789")]
    [InlineData("CMT 123456789")]
    [InlineData("Số CM 123456789")]
    [InlineData("CCCD 123456789")]
    [InlineData("Căn cước 123456789")]
    public void Detect_WithKeywordBefore_IsHigh(string text)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("Số CMND")]
    [InlineData("so chung minh")]
    [InlineData("CCCD/CMND")]
    public void Detect_WithKeywordInContext_IsHigh(string context)
    {
        var finding = Assert.Single(Detect("123456789", context));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_UnrelatedKeyword_IsMedium()
    {
        var finding = Assert.Single(Detect("SĐT 123456789"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Fact]
    public void Detect_BareMobileLookingCellWithoutKeyword_ReturnsNothing()
    {
        // The phone detector owns this cell; reporting it here too would double count it.
        Assert.Empty(Detect("912345678"));
        Assert.Empty(Detect("912345678", "SĐT"));
    }

    [Fact]
    public void Detect_BareMobileLookingCellWithKeyword_IsHigh()
    {
        var finding = Assert.Single(Detect("912345678", "CMND"));

        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal((0, 9), (finding.Start, finding.Length));
    }

    [Fact]
    public void Detect_MobileLookingNumberInsideSentence_IsMedium()
    {
        var finding = Assert.Single(Detect("Số 912345678 trong câu"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Fact]
    public void Detect_TwoNumbers_ReturnsBothWithPosition()
    {
        var findings = Detect("123456789 và 234567890");

        Assert.Equal(2, findings.Length);
        Assert.Equal((0, "123456789"), (findings[0].Start, findings[0].Value));
        Assert.Equal((13, "234567890"), (findings[1].Start, findings[1].Value));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LegacyIdDetector(null!));
    }

    [Fact]
    public void Constructor_RuleOfOtherKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new LegacyIdDetector(DetectionTestData.Rule(FindingKind.Phone)));
    }
}
