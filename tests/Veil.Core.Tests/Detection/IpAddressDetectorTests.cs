using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class IpAddressDetectorTests
{
    private readonly IpAddressDetector _detector = new(DetectionTestData.Rule(FindingKind.IpAddress));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("192.168.1.1")]
    [InlineData("10.0.0.254")]
    [InlineData("255.255.255.255")]
    [InlineData("172.16.0.1")]
    [InlineData("10.0.0.1/24")]
    [InlineData("192.168.0.0/16")]
    [InlineData("10.0.0.0/0")]
    [InlineData("10.0.0.1/32")]
    public void Detect_Ipv4WithoutKeyword_ReturnsMedium(string address)
    {
        var finding = Assert.Single(Detect($"kết nối {address} xong"));

        Assert.Equal(FindingKind.IpAddress, finding.Kind);
        Assert.Equal(address, finding.Value);
        Assert.Equal(8, finding.Start);
        Assert.Equal(address.Length, finding.Length);
        Assert.Equal(Confidence.Medium, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
        Assert.Equal("builtin.IpAddress", finding.RuleId);
    }

    [Theory]
    [InlineData("IP: 192.168.1.1")]
    [InlineData("Địa chỉ IP 192.168.1.1")]
    [InlineData("server 192.168.1.1")]
    [InlineData("Gateway: 192.168.1.1")]
    [InlineData("Máy chủ 192.168.1.1")]
    public void Detect_Ipv4WithKeyword_ReturnsHigh(string text)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal("192.168.1.1", finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Fact]
    public void Detect_Ipv4KeywordInColumnHeader_ReturnsHigh()
    {
        var finding = Assert.Single(Detect("192.168.1.1", context: "Địa chỉ IP"));

        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("1.2.3.4")] // Section number or version
    [InlineData("0.0.0.0")]
    [InlineData("9.9.9.9")]
    public void Detect_AllSingleDigitParts_NeedKeyword(string address)
    {
        Assert.Empty(Detect($"Mục {address} của hợp đồng"));

        var finding = Assert.Single(Detect($"IP {address}"));
        Assert.Equal(address, finding.Value);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_SingleDigitPartsWithKeywordInColumnHeader_AreReported()
    {
        Assert.Single(Detect("1.2.3.4", context: "IP"));
    }

    [Fact]
    public void Detect_InvalidPrefixLength_IsLeftOutOfTheSpan()
    {
        var finding = Assert.Single(Detect("mạng 10.0.0.1/45 xong"));

        Assert.Equal("10.0.0.1", finding.Value);
    }

    [Theory]
    [InlineData("256.1.1.1")]
    [InlineData("1.256.1.1")]
    [InlineData("192.168.1.300")]
    [InlineData("01.2.3.4")] // Leading zero
    [InlineData("192.168.01.1")]
    [InlineData("192.168.1.001")]
    [InlineData("1.2.3.4.5")] // Five parts
    [InlineData("10.0.19041.1")] // Windows build number
    [InlineData("1.234.567.890")] // Money
    [InlineData("1.234.567.89")]
    [InlineData("12.12.2024")] // Date with three parts
    [InlineData("1.2.3")]
    [InlineData("1.2.3.")]
    [InlineData("a192.168.1.1")]
    [InlineData("v1.2.3.4")]
    [InlineData("192.168.1.1a")]
    [InlineData("1192.168.1.1")]
    [InlineData("192.168.1.1234")]
    public void Detect_NotAnIpv4Address_ReturnsNothing(string text)
    {
        Assert.Empty(Detect($"IP {text}"));
    }

    [Fact]
    public void Detect_Ipv4AtTheEndOfASentence_ExcludesTheFullStop()
    {
        Assert.Equal("192.168.1.1", Assert.Single(Detect("Địa chỉ là 192.168.1.1.")).Value);
    }

    [Theory]
    [InlineData("2001:db8::1")]
    [InlineData("2001:0db8:85a3:0000:0000:8a2e:0370:7334")]
    [InlineData("fe80::1")]
    [InlineData("::1")]
    [InlineData("2001:db8::")]
    [InlineData("fe80::1/64")]
    [InlineData("2001:db8:0:0:0::1")]
    [InlineData("2001:DB8::A")]
    public void Detect_Ipv6_ReturnsHighWithoutKeyword(string address)
    {
        var finding = Assert.Single(Detect($"mạng {address} xong"));

        Assert.Equal(address, finding.Value);
        Assert.Equal(5, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Fact]
    public void Detect_Ipv6InBracketsWithPort_ReturnsTheAddressOnly()
    {
        Assert.Equal("2001:db8::1", Assert.Single(Detect("http://[2001:db8::1]:8080/")).Value);
    }

    [Fact]
    public void Detect_Ipv6WithInvalidPrefixLength_IsLeftOutOfTheSpan()
    {
        Assert.Equal("2001:db8::1", Assert.Single(Detect("2001:db8::1/200")).Value);
    }

    [Fact]
    public void Detect_Ipv6WithKeyword_RecordsEvidence()
    {
        var finding = Assert.Single(Detect("IP: 2001:db8::1"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("12:30:45")] // Time
    [InlineData("12:30")]
    [InlineData("10:20:30:40:50")] // Five groups of digits only
    [InlineData("1:2:3:4:5:6:7:8")] // Eight groups of digits only
    [InlineData("aa:bb:cc:dd:ee:ff")] // MAC address
    [InlineData("::")]
    [InlineData("std::vector")]
    [InlineData("Note::foo")]
    [InlineData("Ghi chú: abc")]
    [InlineData("a:b:c:d:e")]
    [InlineData("2001:db8:::1")]
    [InlineData("12345::1")]
    public void Detect_NotAnIpv6Address_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_Ipv4AndIpv6InOneSegment_ReturnsBothInTextOrder()
    {
        var findings = Detect("v6 2001:db8::1, v4 192.168.1.1 và 10.0.0.1");

        Assert.Equal(["2001:db8::1", "192.168.1.1", "10.0.0.1"], findings.Select(finding => finding.Value));
        Assert.Equal(findings.OrderBy(finding => finding.Start), findings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("không có địa chỉ")]
    [InlineData("1234567890")]
    [InlineData("a.b.c.d")]
    public void Detect_NoCandidate_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new IpAddressDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new IpAddressDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
