using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class CitizenIdDetectorTests
{
    // Fixed "now" so birth years in the future are rejected the same way on every run.
    private static readonly DetectionTestData.FixedTimeProvider _clock =
        new(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero));

    private readonly CitizenIdDetector _detector = new(DetectionTestData.Rule(FindingKind.CitizenId), _clock);

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("079095123456")] // Province 079, born 1995, 4th digit 0
    [InlineData("001185000001")] // Province 001, born 1985, 4th digit 1
    [InlineData("096199999999")] // Highest province code
    [InlineData("001201000001")] // Born 2001, 4th digit 2
    [InlineData("079325000001")] // Born 2025, 4th digit 3
    [InlineData("079326000001")] // Born 2026, the current year in the fixed clock
    [InlineData("084090123456")] // 084 is a valid code that starts with 0 then 84
    public void Detect_ValidStructure_ReturnsHighFinding(string number)
    {
        var finding = Assert.Single(Detect($"CCCD: {number}."));

        Assert.Equal(FindingKind.CitizenId, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(6, finding.Start);
        Assert.Equal(12, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.CitizenId", finding.RuleId);
    }

    [Theory]
    [InlineData("003095123456")] // 003 is not a province code
    [InlineData("099095123456")] // 099 is beyond the last code
    [InlineData("000095123456")] // 000 is not a province code
    [InlineData("100095123456")] // First digit must be 0
    [InlineData("079495123456")] // 4th digit above 3
    [InlineData("079995123456")] // 4th digit above 3
    [InlineData("079327000001")] // Born 2027, in the future
    [InlineData("079399000001")] // Born 2099, in the future
    public void Detect_InvalidStructure_ReturnsNothing(string number)
    {
        Assert.Empty(Detect($"Số {number}"));
    }

    [Theory]
    [InlineData("Mã đơn DH202312150012")]
    [InlineData("Tổng 1.250.000.000.000")]
    [InlineData("079 095 123 456")]
    [InlineData("07909512345")]
    [InlineData("0790951234567")]
    [InlineData("079095123456789")]
    [InlineData("Ngày 12/05/2023")]
    [InlineData("0912345678")]
    [InlineData("")]
    [InlineData("Không có số")]
    public void Detect_LookAlike_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_TwoNumbers_ReturnsBothWithPosition()
    {
        var findings = Detect("079095123456, 001185000001");

        Assert.Equal(2, findings.Length);
        Assert.Equal(0, findings[0].Start);
        Assert.Equal(14, findings[1].Start);
    }

    [Fact]
    public void Detect_ValidAndInvalidNumber_ReturnsOnlyValid()
    {
        var finding = Assert.Single(Detect("003095123456 và 079095123456"));

        Assert.Equal("079095123456", finding.Value);
        Assert.Equal(16, finding.Start);
    }

    [Fact]
    public void Detect_WithoutKeyword_IsStillHigh()
    {
        var finding = Assert.Single(Detect("079095123456", "Ghi chú"));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_SystemClock_AcceptsAdultBirthYear()
    {
        var detector = new CitizenIdDetector(DetectionTestData.Rule(FindingKind.CitizenId));

        Assert.Single(detector.Detect(DetectionTestData.Segment("079095123456")));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new CitizenIdDetector(null!));
    }

    [Fact]
    public void Constructor_RuleOfOtherKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CitizenIdDetector(DetectionTestData.Rule(FindingKind.LegacyId)));
    }
}
