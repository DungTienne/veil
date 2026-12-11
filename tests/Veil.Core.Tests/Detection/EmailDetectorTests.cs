using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class EmailDetectorTests
{
    private readonly EmailDetector _detector = new(DetectionTestData.Rule(FindingKind.Email));

    private Finding[] Detect(string text) => [.. _detector.Detect(DetectionTestData.Segment(text))];

    [Theory]
    [InlineData("nguyen.van@example.com")]
    [InlineData("a_b+tag@mail.example.co.vn")]
    [InlineData("USER123@EXAMPLE.ORG")]
    [InlineData("x-y@sub-domain.example.vn")]
    [InlineData("a@b.io")]
    public void Detect_ValidEmail_CoversWholeAddress(string email)
    {
        var finding = Assert.Single(Detect($"Email: {email}!"));

        Assert.Equal(FindingKind.Email, finding.Kind);
        Assert.Equal(email, finding.Value);
        Assert.Equal(7, finding.Start);
        Assert.Equal(email.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.Email", finding.RuleId);
    }

    [Fact]
    public void Detect_EmailInMailtoLink_ExcludesScheme()
    {
        var finding = Assert.Single(Detect("mailto:user@example.com"));

        Assert.Equal("user@example.com", finding.Value);
        Assert.Equal(7, finding.Start);
    }

    [Fact]
    public void Detect_EmailAtEndOfSentence_ExcludesTrailingDot()
    {
        var finding = Assert.Single(Detect("Gửi tới user@example.com."));

        Assert.Equal("user@example.com", finding.Value);
    }

    [Fact]
    public void Detect_TwoEmails_ReturnsBothInOrder()
    {
        var findings = Detect("a@example.com; b@example.org");

        Assert.Equal(2, findings.Length);
        Assert.Equal((0, "a@example.com"), (findings[0].Start, findings[0].Value));
        Assert.Equal((15, "b@example.org"), (findings[1].Start, findings[1].Value));
    }

    [Theory]
    [InlineData("user@")]
    [InlineData("@example.com")]
    [InlineData("user@example")]
    [InlineData("user@example.c")]
    [InlineData("user@@example.com")]
    [InlineData("Không có email")]
    [InlineData("")]
    [InlineData("Đặt lịch @ 9h")]
    [InlineData("0912345678")]
    public void Detect_LookAlike_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_LongRunWithoutAtSign_CompletesQuickly()
    {
        var text = new string('a', 20000) + "@";

        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new EmailDetector(null!));
    }

    [Fact]
    public void Constructor_RuleOfOtherKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new EmailDetector(DetectionTestData.Rule(FindingKind.Phone)));
    }
}
