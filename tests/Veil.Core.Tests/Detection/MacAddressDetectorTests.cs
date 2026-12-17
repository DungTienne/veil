using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class MacAddressDetectorTests
{
    private readonly MacAddressDetector _detector = new(DetectionTestData.Rule(FindingKind.MacAddress));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("00:1A:2B:3C:4D:5E")]
    [InlineData("00:1a:2b:3c:4d:5e")]
    [InlineData("00-1A-2B-3C-4D-5E")]
    [InlineData("00-1a-2b-3c-4d-5e")]
    [InlineData("001A.2B3C.4D5E")]
    [InlineData("001a.2b3c.4d5e")]
    [InlineData("FF:FF:FF:FF:FF:FF")]
    [InlineData("12-34-56-78-90-AB")] // Digits and a letter: clearly hex
    [InlineData("12:34:56:78:90:ab")]
    public void Detect_ValidMac_ReturnsHigh(string mac)
    {
        var finding = Assert.Single(Detect($"thiết bị {mac}; xong"));

        Assert.Equal(FindingKind.MacAddress, finding.Kind);
        Assert.Equal(mac, finding.Value);
        Assert.Equal(9, finding.Start);
        Assert.Equal(mac.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
        Assert.Equal("builtin.MacAddress", finding.RuleId);
    }

    [Fact]
    public void Detect_KeywordBefore_IsRecordedAsEvidence()
    {
        var finding = Assert.Single(Detect("MAC: 00:1A:2B:3C:4D:5E"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Fact]
    public void Detect_KeywordInColumnHeader_IsRecordedAsEvidence()
    {
        var finding = Assert.Single(Detect("00:1A:2B:3C:4D:5E", context: "MAC"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("12-34-56-78-90-12")]
    [InlineData("12:34:56:78:90:12")]
    [InlineData("1234.5678.9012")]
    public void Detect_DecimalDigitsOnly_NeedsKeyword(string value)
    {
        Assert.Empty(Detect($"mã {value}"));

        var finding = Assert.Single(Detect($"MAC {value}"));
        Assert.Equal(value, finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("00:1A-2B:3C:4D:5E")] // Mixed separators
    [InlineData("00:1A:2B:3C:4D")] // Five pairs
    [InlineData("00:1A:2B:3C:4D:5E:6F")] // Seven pairs
    [InlineData("00:1G:2B:3C:4D:5E")] // Not hex
    [InlineData("001A:2B3C:4D5E")] // Groups of four with colons
    [InlineData("001A.2B3C.4D5")]
    [InlineData("001A.2B3C.4D5E.6F70")]
    [InlineData("001A2B3C4D5E")] // No separators
    [InlineData("12:30:45")] // Time
    [InlineData("0:1A:2B:3C:4D:5E")]
    [InlineData("00:1A:2B:3C:4D:5E1")]
    [InlineData("x00:1A:2B:3C:4D:5E")]
    [InlineData("00:1A:2B:3C:4D:5Ez")]
    [InlineData("2001:0db8:85a3:0000:0000:8a2e:0370:7334")] // IPv6
    public void Detect_NotAMac_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MultipleAddresses_ReturnsEachInOrder()
    {
        var findings = Detect("A 00:1A:2B:3C:4D:5E, B 00-aa-bb-cc-dd-ee, C 0011.2233.44ff");

        Assert.Equal(["00:1A:2B:3C:4D:5E", "00-aa-bb-cc-dd-ee", "0011.2233.44ff"], findings.Select(finding => finding.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có địa chỉ")]
    [InlineData("0912345678")]
    [InlineData("1.234.567.890")]
    [InlineData("a-b-c-d-e-f-g-h-i-j")]
    public void Detect_NoCandidate_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new MacAddressDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new MacAddressDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
