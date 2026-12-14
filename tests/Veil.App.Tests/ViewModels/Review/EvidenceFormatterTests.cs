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
