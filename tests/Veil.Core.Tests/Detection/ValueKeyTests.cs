using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class ValueKeyTests
{
    [Theory]
    [InlineData("0912345678")]
    [InlineData("0912 345 678")]
    [InlineData("0912.345.678")]
    [InlineData("+84912345678")]
    [InlineData("+84 912 345 678")]
    [InlineData("(+84) 912-345-678")]
    [InlineData("84912345678")]
    public void For_PhoneSpellings_ReturnsSameKey(string value)
    {
        Assert.Equal("0912345678", ValueKey.For(FindingKind.Phone, value));
    }

    [Fact]
    public void For_BareNineDigitMobile_GetsLeadingZeroBack()
    {
        Assert.Equal("0912345678", ValueKey.For(FindingKind.Phone, "912345678"));
    }

    [Fact]
    public void For_CitizenId_KeepsDigitsOnly()
    {
        Assert.Equal("079095123456", ValueKey.For(FindingKind.CitizenId, "079095123456"));
    }

    [Theory]
    [InlineData(FindingKind.Email, "  Nguyen@Gmail.COM ", "nguyen@gmail.com")]
    [InlineData(FindingKind.Custom, "Khách Hàng A", "khách hàng a")]
    public void For_TextKinds_ReturnsTrimmedLowerCase(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(kind, value));
    }
}
