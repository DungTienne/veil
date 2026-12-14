using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Model;

public sealed class RuleLabelTests
{
    [Theory]
    [InlineData("Người liên hệ", "NGUOI_LIEN_HE")]
    [InlineData("Mã KH", "MA_KH")]
    [InlineData("Đơn hàng", "DON_HANG")]
    [InlineData("đường dây", "DUONG_DAY")]
    [InlineData("  Số  hợp đồng -- (2024)  ", "SO_HOP_DONG_2024")]
    [InlineData("Công_ty__A", "CONG_TY_A")]
    [InlineData("_abc_", "ABC")]
    [InlineData("HD123", "HD123")]
    [InlineData("a/b\\c", "A_B_C")]
    public void FromName_Name_ReturnsUpperAsciiLabel(string name, string expected)
    {
        Assert.Equal(expected, RuleLabel.FromName(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    [InlineData("_ _")]
    [InlineData(null)]
    public void FromName_NoLetterOrDigit_ReturnsNull(string? name)
    {
        Assert.Null(RuleLabel.FromName(name));
    }

    [Fact]
    public void NewCustomId_CalledTwice_ReturnsUniqueCustomIds()
    {
        string first = RuleIds.NewCustomId();
        string second = RuleIds.NewCustomId();

        Assert.StartsWith("custom.", first, StringComparison.Ordinal);
        Assert.Equal("custom.".Length + 32, first.Length);
        Assert.NotEqual(first, second);
    }
}
