using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The reason lines of the detail pane.</summary>
public sealed class EvidenceFormatterTests
{
    [Theory]
    [InlineData("0912 345 678", "Đúng định dạng SĐT di động Việt Nam")]
    [InlineData("+84 912 345 678", "Đúng định dạng SĐT di động Việt Nam")]
    [InlineData("912345678", "Đúng định dạng SĐT di động Việt Nam")]
    [InlineData("024 3826 4545", "Đúng định dạng SĐT cố định Việt Nam")]
    [InlineData("1900 6868", "Đúng định dạng SĐT Việt Nam")]
    public void Reasons_PhoneFormat_SaysMobileLandlineOrGeneric(string value, string expected)
    {
        IReadOnlyList<string> reasons = EvidenceFormatter.Reasons(FindingKind.Phone, FindingEvidence.Format, value, "SĐT");

        Assert.Equal([expected], reasons);
    }

    [Theory]
    [InlineData(FindingKind.Email, "Đúng định dạng email")]
    [InlineData(FindingKind.CitizenId, "Đúng định dạng CCCD (12 số)")]
    [InlineData(FindingKind.LegacyId, "Đúng định dạng CMND (9 số)")]
    [InlineData(FindingKind.Custom, "Đúng định dạng")]
    public void Reasons_FormatOfOtherKinds_NamesTheKind(FindingKind kind, string expected) =>
        Assert.Equal([expected], EvidenceFormatter.Reasons(kind, FindingEvidence.Format, "x", null));

    [Theory]
    [InlineData(FindingKind.PaymentCard, "Đúng định dạng số thẻ (đầu số mạng thẻ, kiểm tra Luhn)")]
    [InlineData(FindingKind.BankAccount, "Dãy 6-19 số, có thể là số tài khoản")]
    [InlineData(FindingKind.TaxCode, "Đúng định dạng MST (10 số, 10 số-3 số hoặc 12 số)")]
    [InlineData(FindingKind.Passport, "Đúng định dạng số hộ chiếu")]
    [InlineData(FindingKind.SocialInsurance, "Dãy 10 số, có thể là số sổ BHXH")]
    [InlineData(FindingKind.HealthInsurance, "Đúng định dạng mã thẻ BHYT")]
    [InlineData(FindingKind.DriverLicense, "Dãy số có thể là số GPLX (12 số hoặc mẫu cũ)")]
    [InlineData(FindingKind.DateOfBirth, "Ngày hợp lệ (năm từ 1900 đến nay)")]
    [InlineData(FindingKind.LicensePlate, "Đúng định dạng biển số xe")]
    [InlineData(FindingKind.IpAddress, "Đúng định dạng địa chỉ IP")]
    [InlineData(FindingKind.MacAddress, "Đúng định dạng địa chỉ MAC")]
    [InlineData(FindingKind.Secret, "Đúng dạng khóa API, token, khóa riêng hoặc giá trị sau nhãn mật khẩu")]
    public void Reasons_FormatOfTheNewKinds_NamesTheKind(FindingKind kind, string expected) =>
        Assert.Equal([expected], EvidenceFormatter.Reasons(kind, FindingEvidence.Format, "x", null));

    [Theory]
    [MemberData(nameof(BuiltInKinds))]
    public void Reasons_EveryBuiltInKind_HasItsOwnFormatText(FindingKind kind)
    {
        string text = Assert.Single(EvidenceFormatter.Reasons(kind, FindingEvidence.Format, "0912345678", null));

        Assert.NotEqual("Đúng định dạng", text);
    }

    public static TheoryData<FindingKind> BuiltInKinds => [.. FindingKinds.BuiltInOrder];

    [Fact]
    public void Reasons_KindThatNeedsAKeyword_ListsTheKeywordNextToTheFormat() =>
        Assert.Equal(
            ["Dãy 6-19 số, có thể là số tài khoản", "Có từ khóa ngữ cảnh gần giá trị"],
            EvidenceFormatter.Reasons(FindingKind.BankAccount, FindingEvidence.Format | FindingEvidence.ContextKeyword, "0123456789", null));

    [Fact]
    public void Reasons_AllFlags_ListsEveryReasonInAFixedOrder()
    {
        IReadOnlyList<string> reasons = EvidenceFormatter.Reasons(
            FindingKind.Custom,
            FindingEvidence.CustomRule | FindingEvidence.ColumnHeader | FindingEvidence.ContextKeyword | FindingEvidence.Format,
            "Công ty Minh Phát",
            "Tên KH lớn");

        Assert.Equal(
            [
                "Đúng định dạng",
                "Có từ khóa ngữ cảnh gần giá trị",
                "Nằm trong cột có tiêu đề khớp",
                "Theo quy tắc \"Tên KH lớn\"",
            ],
            reasons);
    }

    [Fact]
    public void Reasons_CustomRuleWithoutName_UsesTheGenericName() =>
        Assert.Equal(["Theo quy tắc \"Quy tắc riêng\""], EvidenceFormatter.Reasons(FindingKind.Custom, FindingEvidence.CustomRule, "x", null));

    [Fact]
    public void Reasons_NoEvidence_IsEmpty() =>
        Assert.Empty(EvidenceFormatter.Reasons(FindingKind.Phone, FindingEvidence.None, "0912345678", "SĐT"));
}
