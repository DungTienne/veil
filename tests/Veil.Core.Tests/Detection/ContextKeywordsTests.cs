using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class ContextKeywordsTests
{
    [Theory]
    [InlineData("SĐT: 0912345678", true)]
    [InlineData("sdt0912345678", true)]
    [InlineData("Số điện thoại 0912345678", true)]
    [InlineData("hotel 0912345678", false)]
    [InlineData("Telephone 0912345678", false)]
    [InlineData("Mã đơn 0912345678", false)]
    [InlineData("0912345678", false)]
    public void IsNear_KeywordBeforeMatch_FollowsWholeWordRule(string text, bool expected)
    {
        var segment = DetectionTestData.Segment(text);
        var matchStart = text.IndexOf("0912345678", StringComparison.Ordinal);

        Assert.Equal(expected, ContextKeywords.Phone.IsNear(segment, matchStart));
    }

    [Fact]
    public void IsNear_KeywordAfterMatch_IsIgnored()
    {
        var segment = DetectionTestData.Segment("0912345678 SĐT");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 0));
    }

    [Fact]
    public void IsNear_KeywordBeyondWindow_IsIgnored()
    {
        var text = "sdt " + new string('x', 30) + "0912345678";

        Assert.False(ContextKeywords.Phone.IsNear(DetectionTestData.Segment(text), text.Length - 10));
    }

    [Fact]
    public void IsNear_KeywordJustInsideWindow_IsFound()
    {
        var text = "sdt" + new string(' ', 27) + "0912345678";

        Assert.True(ContextKeywords.Phone.IsNear(DetectionTestData.Segment(text), text.Length - 10));
    }

    [Fact]
    public void IsNear_KeywordInContext_IsFound()
    {
        Assert.True(ContextKeywords.Phone.IsNear(DetectionTestData.Segment("0912345678", "Số điện thoại"), 0));
    }

    [Fact]
    public void IsNear_KeywordOfOtherSet_IsIgnored()
    {
        var segment = DetectionTestData.Segment("123456789", "CMND");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 0));
        Assert.True(ContextKeywords.LegacyId.IsNear(segment, 0));
        Assert.False(ContextKeywords.CitizenId.IsNear(segment, 0));
    }

    [Theory]
    [InlineData("Số CCCD")]
    [InlineData("căn cước công dân")]
    [InlineData("CAN CUOC")]
    [InlineData("Số định danh cá nhân")]
    public void IsNear_CitizenIdKeywords_AreFound(string context)
    {
        Assert.True(ContextKeywords.CitizenId.IsNear(DetectionTestData.Segment("079095123456", context), 0));
    }

    [Theory]
    [InlineData("SĐT: 0912345678", null, FindingEvidence.ContextKeyword)]
    [InlineData("0912345678", "Số điện thoại", FindingEvidence.ColumnHeader)]
    [InlineData("SĐT 0912345678", "Số điện thoại", FindingEvidence.ContextKeyword)]
    [InlineData("0912345678", "Mã đơn", FindingEvidence.None)]
    [InlineData("0912345678", null, FindingEvidence.None)]
    public void Match_KeywordInTextOrContext_TellsWhereItWasFound(string text, string? context, FindingEvidence expected)
    {
        var segment = DetectionTestData.Segment(text, context);
        var matchStart = text.IndexOf("0912345678", StringComparison.Ordinal);

        Assert.Equal(expected, ContextKeywords.Phone.Match(segment, matchStart));
        Assert.Equal(expected != FindingEvidence.None, ContextKeywords.Phone.IsNear(segment, matchStart));
    }

    [Fact]
    public void IsNear_MatchStartOutOfRange_DoesNotThrow()
    {
        var segment = DetectionTestData.Segment("abc");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 100));
        Assert.False(ContextKeywords.Phone.IsNear(segment, -5));
    }

    [Theory]
    [InlineData("STK: 123456789", true)]
    [InlineData("Số tài khoản 123456789", true)]
    [InlineData("Vietcombank 123456789", true)]
    [InlineData("A/C: 123456789", true)]
    [InlineData("a/c 123456789", true)]
    [InlineData("stk123456789", true)]
    [InlineData("TK 123456789", true)]
    [InlineData("Mã đơn 123456789", false)]
    [InlineData("Taking 123456789", false)]
    [InlineData("Chuyển khoản 123456789", false)]
    [InlineData("123456789", false)]
    public void IsNear_BankAccountKeywords_FollowWholeWordRule(string text, bool expected)
    {
        var matchStart = text.IndexOf("123456789", StringComparison.Ordinal);

        Assert.Equal(expected, ContextKeywords.BankAccount.IsNear(DetectionTestData.Segment(text), matchStart));
    }

    [Fact]
    public void IsNear_KeywordContainingASlash_MatchesOnlyAsAWholeWord()
    {
        // The word boundary is decided by letters and digits, so '/' inside a keyword is fine, but "xa/c" is not "a/c".
        Assert.True(ContextKeywords.BankAccount.IsNear(DetectionTestData.Segment("(a/c) 123"), 7));
        Assert.False(ContextKeywords.BankAccount.IsNear(DetectionTestData.Segment("xa/c 123"), 5));
    }

    public static TheoryData<string, string, bool> KindKeywordCases => new()
    {
        { nameof(ContextKeywords.PaymentCard), "Số thẻ: ", true },
        { nameof(ContextKeywords.PaymentCard), "VISA ", true },
        { nameof(ContextKeywords.PaymentCard), "Napas ", true },
        { nameof(ContextKeywords.PaymentCard), "Mã đơn ", false },
        { nameof(ContextKeywords.TaxCode), "MST: ", true },
        { nameof(ContextKeywords.TaxCode), "Mã số thuế ", true },
        { nameof(ContextKeywords.TaxCode), "Mã số doanh nghiệp ", true },
        { nameof(ContextKeywords.TaxCode), "Mã số ", false },
        { nameof(ContextKeywords.Passport), "Hộ chiếu ", true },
        { nameof(ContextKeywords.Passport), "Passport No. ", true },
        { nameof(ContextKeywords.Passport), "Pass ", false },
        { nameof(ContextKeywords.SocialInsurance), "Sổ BHXH ", true },
        { nameof(ContextKeywords.SocialInsurance), "Bảo hiểm xã hội ", true },
        { nameof(ContextKeywords.SocialInsurance), "Bảo hiểm ", false },
        { nameof(ContextKeywords.HealthInsurance), "Thẻ BHYT ", true },
        { nameof(ContextKeywords.HealthInsurance), "Bảo hiểm y tế ", true },
        { nameof(ContextKeywords.DriverLicense), "GPLX ", true },
        { nameof(ContextKeywords.DriverLicense), "Giấy phép lái xe ", true },
        { nameof(ContextKeywords.DriverLicense), "Bằng lái ", true },
        { nameof(ContextKeywords.DriverLicense), "Driving licence ", true },
        { nameof(ContextKeywords.DriverLicense), "Giấy phép ", false },
        { nameof(ContextKeywords.DateOfBirth), "Ngày sinh: ", true },
        { nameof(ContextKeywords.DateOfBirth), "NS ", true },
        { nameof(ContextKeywords.DateOfBirth), "DOB: ", true },
        { nameof(ContextKeywords.DateOfBirth), "Date of birth ", true },
        { nameof(ContextKeywords.DateOfBirth), "Ngày ký ", false },
        { nameof(ContextKeywords.DateOfBirth), "Năm sinh ", false },
        { nameof(ContextKeywords.BirthYear), "Năm sinh: ", true },
        { nameof(ContextKeywords.BirthYear), "Ngày sinh: ", false },
        { nameof(ContextKeywords.LicensePlate), "Biển số xe ", true },
        { nameof(ContextKeywords.LicensePlate), "BKS ", true },
        { nameof(ContextKeywords.LicensePlate), "Biển kiểm soát ", true },
        { nameof(ContextKeywords.LicensePlate), "Số xe ", false },
        { nameof(ContextKeywords.IpAddress), "IP: ", true },
        { nameof(ContextKeywords.IpAddress), "Server ", true },
        { nameof(ContextKeywords.IpAddress), "Địa chỉ IP ", true },
        { nameof(ContextKeywords.IpAddress), "Gateway ", true },
        { nameof(ContextKeywords.IpAddress), "Tip ", false },
        { nameof(ContextKeywords.MacAddress), "MAC: ", true },
        { nameof(ContextKeywords.MacAddress), "Macbook ", false },
    };

    [Theory]
    [MemberData(nameof(KindKeywordCases))]
    public void IsNear_NewKindKeywords_AreFoundOnlyAsWholeWords(string keywordSet, string prefix, bool expected)
    {
        var keywords = keywordSet switch
        {
            nameof(ContextKeywords.PaymentCard) => ContextKeywords.PaymentCard,
            nameof(ContextKeywords.TaxCode) => ContextKeywords.TaxCode,
            nameof(ContextKeywords.Passport) => ContextKeywords.Passport,
            nameof(ContextKeywords.SocialInsurance) => ContextKeywords.SocialInsurance,
            nameof(ContextKeywords.HealthInsurance) => ContextKeywords.HealthInsurance,
            nameof(ContextKeywords.DriverLicense) => ContextKeywords.DriverLicense,
            nameof(ContextKeywords.DateOfBirth) => ContextKeywords.DateOfBirth,
            nameof(ContextKeywords.BirthYear) => ContextKeywords.BirthYear,
            nameof(ContextKeywords.LicensePlate) => ContextKeywords.LicensePlate,
            nameof(ContextKeywords.IpAddress) => ContextKeywords.IpAddress,
            nameof(ContextKeywords.MacAddress) => ContextKeywords.MacAddress,
            _ => throw new ArgumentOutOfRangeException(nameof(keywordSet)),
        };

        Assert.Equal(expected, keywords.IsNear(DetectionTestData.Segment(prefix + "VALUE"), prefix.Length));
    }

    [Fact]
    public void Match_BankKeywordInColumnHeader_ReturnsColumnHeader()
    {
        var segment = DetectionTestData.Segment("0071000123456", context: "Số tài khoản");

        Assert.Equal(FindingEvidence.ColumnHeader, ContextKeywords.BankAccount.Match(segment, 0));
    }
}
