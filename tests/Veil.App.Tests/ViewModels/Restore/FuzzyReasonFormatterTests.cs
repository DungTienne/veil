using Veil.App.ViewModels.Restore;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>The words that tell how an AI bent a code.</summary>
public sealed class FuzzyReasonFormatterTests
{
    [Theory]
    [InlineData("SDT_002", "[SĐT_002]", "Thiếu ngoặc, thiếu dấu")]
    [InlineData("[sđt_014]", "[SĐT_014]", "Khác hoa/thường")]
    [InlineData("[ SĐT_002 ]", "[SĐT_002]", "Thừa khoảng trắng")]
    [InlineData("[ Email_002 ]", "[EMAIL_002]", "Thừa khoảng trắng, khác hoa/thường")]
    [InlineData("[KHACH-HANG-A]", "[KHACH_HANG_A]", "Đổi ký tự nối")]
    [InlineData("[SĐT_1]", "[SĐT_001]", "Khác số 0 đầu")]
    [InlineData("[SDT_001]", "[SĐT_001]", "Thiếu dấu")]
    [InlineData("[SĐT_001]", "[SĐT_001]", "Viết lệch")]
    public void Describe_TellsHowTheCodeWasBent(string matched, string pseudonym, string expected) =>
        Assert.Equal(expected, FuzzyReasonFormatter.Describe(matched, pseudonym));

    [Fact]
    public void Describe_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => FuzzyReasonFormatter.Describe(null!, "[SĐT_001]"));
        Assert.Throws<ArgumentNullException>(() => FuzzyReasonFormatter.Describe("SDT_001", null!));
    }
}
