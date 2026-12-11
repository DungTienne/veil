using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class PhoneDetectorTests
{
    private readonly PhoneDetector _detector = new(DetectionTestData.Rule(FindingKind.Phone));
    private readonly LegacyIdDetector _legacyDetector = new(DetectionTestData.Rule(FindingKind.LegacyId));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("0912.345.678")]
    [InlineData("0912 345 678")]
    [InlineData("0912-345-678")]
    [InlineData("0912345678")]
    [InlineData("+84 912 345 678")]
    [InlineData("+84912345678")]
    [InlineData("(+84) 912345678")]
    [InlineData("0912.345 678")]
    [InlineData("024 3999.8888")]
    [InlineData("1900 68.68")]
    [InlineData("(+84) 912.345.678")]
    [InlineData("+84 912-345-678")]
    [InlineData("84 912.345.678")]
    [InlineData("0912 345 678")]
    [InlineData("(024)3999 8888")]
    [InlineData("+84 0912 345 678")]
    [InlineData("84912345678")]
    [InlineData("0382345678")]
    [InlineData("0522345678")]
    [InlineData("0702345678")]
    [InlineData("0762345678")]
    [InlineData("0812345678")]
    [InlineData("(024) 3999 8888")]
    [InlineData("024 3999 8888")]
    [InlineData("024.3999.8888")]
    [InlineData("02439998888")]
    [InlineData("0203 888 9999")]
    [InlineData("+84 24 3999 8888")]
    [InlineData("(0203) 8889999")]
    [InlineData("1900 6868")]
    [InlineData("19006868")]
    [InlineData("1800 123456")]
    [InlineData("1800.1234")]
    public void Detect_ValidNumber_CoversWholeNumber(string number)
    {
        var findings = Detect($"Gọi {number} nhé");

        var finding = Assert.Single(findings);
        Assert.Equal(FindingKind.Phone, finding.Kind);
        Assert.Equal(number, finding.Value);
        Assert.Equal(4, finding.Start);
        Assert.Equal(number.Length, finding.Length);
        Assert.Equal("builtin.Phone", finding.RuleId);
    }

    [Theory]
    [InlineData("Mã đơn DH20231215001")]
    [InlineData("Tổng 1.250.000.000 đồng")]
    [InlineData("Ngày 12/05/2023")]
    [InlineData("Ngày 02-05-2023 12:30")]
    [InlineData("Ngày 09.05.2023 10:30")]
    [InlineData("09.12.2023 10:30")]
    [InlineData("Họp lúc 09.12.2023 10:30")]
    [InlineData("08.12.2023 09:00")]
    [InlineData("07-01-2024 15:45")]
    [InlineData("09/12/2023 10")]
    [InlineData("Ngày 09.01.2024 08:00 tại phòng họp")]
    [InlineData("0112345678")]
    [InlineData("0212345")]
    [InlineData("09123456789")]
    [InlineData("091234567")]
    [InlineData("+84 112345678")]
    [InlineData("123456789012")]
    [InlineData("a.b@example.com")]
    [InlineData("1900")]
    [InlineData("1900 686")]
    [InlineData("2000 6868")]
    [InlineData("Số 912345678 trong câu")]
    [InlineData("123456789")]
    [InlineData("")]
    [InlineData("Không có chữ số")]
    public void Detect_LookAlike_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_MultipleNumbers_ReturnsEachWithPosition()
    {
        var findings = Detect("0912345678 và 0987.654.321, hotline 1900 6868");

        Assert.Equal(3, findings.Length);
        Assert.Equal((0, 10, "0912345678"), (findings[0].Start, findings[0].Length, findings[0].Value));
        Assert.Equal((14, 12, "0987.654.321"), (findings[1].Start, findings[1].Length, findings[1].Value));
        Assert.Equal((36, 9, "1900 6868"), (findings[2].Start, findings[2].Length, findings[2].Value));
    }

    [Fact]
    public void Detect_FindingsFromDifferentPatterns_AreSortedAndNotOverlapping()
    {
        // The hotline pattern could also swallow the first digits of the mobile number that follows.
        var finding = Assert.Single(Detect("1900 0912 345 678"));

        Assert.Equal(0, finding.Start);
        Assert.Equal("1900 0912", finding.Value);
    }

    [Fact]
    public void Detect_MobileAfterLandline_ReturnsBothInOrder()
    {
        var findings = Detect("024 3999 8888 / 0912345678");

        Assert.Equal(2, findings.Length);
        Assert.Equal(FindingKind.Phone, findings[0].Kind);
        Assert.Equal("024 3999 8888", findings[0].Value);
        Assert.Equal("0912345678", findings[1].Value);
    }

    [Fact]
    public void Detect_MobileWithValidPrefix_IsHighWithoutKeyword()
    {
        var finding = Assert.Single(Detect("0912345678"));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("024 3999 8888")]
    [InlineData("1900 6868")]
    public void Detect_LandlineOrHotlineWithoutKeyword_IsMedium(string number)
    {
        var finding = Assert.Single(Detect($"Số {number}"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Theory]
    [InlineData("SĐT: 024 3999 8888")]
    [InlineData("sdt 024 3999 8888")]
    [InlineData("Điện thoại: 024 3999 8888")]
    [InlineData("DIEN THOAI 024 3999 8888")]
    [InlineData("Hotline: 024 3999 8888")]
    [InlineData("Zalo 024 3999 8888")]
    [InlineData("Liên hệ 024 3999 8888")]
    [InlineData("Tel:024 3999 8888")]
    [InlineData("Di động 024 3999 8888")]
    public void Detect_LandlineWithKeywordBefore_IsHigh(string text)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("Số điện thoại")]
    [InlineData("so dien thoai")]
    [InlineData("SĐT")]
    public void Detect_HotlineWithKeywordInContext_IsHigh(string context)
    {
        var finding = Assert.Single(Detect("1900 6868", context));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_KeywordTooFarBefore_IsMedium()
    {
        var finding = Assert.Single(Detect("SĐT" + new string('x', 40) + " 024 3999 8888"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Fact]
    public void Detect_KeywordInsideAnotherWord_IsMedium()
    {
        var finding = Assert.Single(Detect("Khách sạn hotel 024 3999 8888"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Fact]
    public void Detect_UnrelatedContext_IsMedium()
    {
        var finding = Assert.Single(Detect("024 3999 8888", "Ghi chú"));

        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Fact]
    public void Detect_BareNineDigitsWithoutKeyword_IsMediumPhone()
    {
        var finding = Assert.Single(Detect("912345678"));

        Assert.Equal(FindingKind.Phone, finding.Kind);
        Assert.Equal(Confidence.Medium, finding.Confidence);
        Assert.Equal((0, 9), (finding.Start, finding.Length));
    }

    [Fact]
    public void Detect_BareNineDigitsWithPhoneKeywordInContext_IsHigh()
    {
        var finding = Assert.Single(Detect("912345678", "SĐT"));

        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_BareNineDigitsWithSurroundingSpaces_ReportsTrimmedRange()
    {
        var finding = Assert.Single(Detect("  912345678 "));

        Assert.Equal((2, 9, "912345678"), (finding.Start, finding.Length, finding.Value));
    }

    [Theory]
    [InlineData("CMND")]
    [InlineData("Số chứng minh nhân dân")]
    [InlineData("chung minh")]
    public void Detect_BareNineDigitsWithLegacyIdKeyword_ReturnsNothing(string context)
    {
        Assert.Empty(Detect("912345678", context));
    }

    [Fact]
    public void Detect_BareNineDigitsWithInvalidMobilePrefix_ReturnsNothing()
    {
        Assert.Empty(Detect("112345678"));
    }

    [Theory]
    [InlineData("912345678", null, 1, 0)]
    [InlineData("912345678", "SĐT", 1, 0)]
    [InlineData("912345678", "CMND", 0, 1)]
    [InlineData("912345678", "Số CMND/SĐT", 0, 1)]
    [InlineData("112345678", null, 0, 1)]
    public void Detect_BareNineDigitCell_IsReportedByExactlyOneDetector(
        string text, string? context, int phoneCount, int legacyCount)
    {
        var segment = DetectionTestData.Segment(text, context);

        Assert.Equal(phoneCount, _detector.Detect(segment).Count());
        Assert.Equal(legacyCount, _legacyDetector.Detect(segment).Count());
    }

    [Fact]
    public void Detect_NoMatchInDigitText_ReturnsEmpty()
    {
        Assert.Empty(_detector.Detect(DetectionTestData.Segment("Năm 2023 có 365 ngày")));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }

    [Fact]
    public void Constructor_NullRule_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new PhoneDetector(null!));
    }

    [Fact]
    public void Constructor_RuleOfOtherKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PhoneDetector(DetectionTestData.Rule(FindingKind.Email)));
    }
}
