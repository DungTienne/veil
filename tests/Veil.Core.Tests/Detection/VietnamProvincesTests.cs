using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class VietnamProvincesTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(79)]
    [InlineData(96)]
    public void IsValid_ProvinceCode_ReturnsTrue(int code)
    {
        Assert.True(VietnamProvinces.IsValid(code));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(97)]
    [InlineData(1000)]
    public void IsValid_NotAProvinceCode_ReturnsFalse(int code)
    {
        Assert.False(VietnamProvinces.IsValid(code));
    }

    [Fact]
    public void Codes_AllProvinces_Returns63ValidCodes()
    {
        Assert.Equal(63, VietnamProvinces.Codes.Length);
        foreach (int code in VietnamProvinces.Codes)
        {
            Assert.True(VietnamProvinces.IsValid(code));
        }
    }
}
