using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class VietnamPhoneTests
{
    [Theory]
    [InlineData(32)]
    [InlineData(39)]
    [InlineData(52)]
    [InlineData(55)]
    [InlineData(56)]
    [InlineData(58)]
    [InlineData(59)]
    [InlineData(70)]
    [InlineData(76)]
    [InlineData(79)]
    [InlineData(81)]
    [InlineData(89)]
    [InlineData(90)]
    [InlineData(99)]
    public void IsMobilePrefix_AssignedPrefix_ReturnsTrue(int prefix)
    {
        Assert.True(VietnamPhone.IsMobilePrefix(prefix));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(24)]
    [InlineData(31)]
    [InlineData(40)]
    [InlineData(51)]
    [InlineData(53)]
    [InlineData(54)]
    [InlineData(57)]
    [InlineData(60)]
    [InlineData(71)]
    [InlineData(75)]
    [InlineData(80)]
    [InlineData(100)]
    public void IsMobilePrefix_UnassignedPrefix_ReturnsFalse(int prefix)
    {
        Assert.False(VietnamPhone.IsMobilePrefix(prefix));
    }

    [Theory]
    [InlineData("912345678", 0)]
    [InlineData("  912345678", 2)]
    [InlineData("912345678\t", 0)]
    public void TryGetBareMobile_BareNumber_ReturnsRange(string text, int expectedStart)
    {
        Assert.True(VietnamPhone.TryGetBareMobile(text, out int start, out int length));
        Assert.Equal(expectedStart, start);
        Assert.Equal(9, length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("112345678")]
    [InlineData("91234567")]
    [InlineData("9123456789")]
    [InlineData("91234567a")]
    [InlineData("912 345 678")]
    [InlineData("Số 912345678")]
    public void TryGetBareMobile_OtherText_ReturnsFalse(string text)
    {
        Assert.False(VietnamPhone.TryGetBareMobile(text, out _, out _));
    }
}
