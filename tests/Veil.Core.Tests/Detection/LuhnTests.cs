using System.Globalization;
using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class LuhnTests
{
    // Standard test numbers published by the card networks; none of them belongs to a real card.
    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("5555555555554444")]
    [InlineData("378282246310005")]
    [InlineData("6011111111111117")]
    [InlineData("3530111333300000")]
    [InlineData("79927398713")]
    public void IsValid_ValidNumber_ReturnsTrue(string digits)
    {
        Assert.True(Luhn.IsValid(digits));
    }

    [Theory]
    [InlineData("4111111111111112")]
    [InlineData("4111111111111110")]
    [InlineData("79927398710")]
    [InlineData("1234567890123456")]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("41111111111111a1")]
    public void IsValid_InvalidNumber_ReturnsFalse(string digits)
    {
        Assert.False(Luhn.IsValid(digits));
    }

    [Theory]
    [InlineData("411111111111111", 1)]
    [InlineData("555555555555444", 4)]
    [InlineData("37828224631000", 5)]
    [InlineData("7992739871", 3)]
    [InlineData("0", 0)]
    public void CheckDigitFor_Payload_ReturnsDigitThatMakesItValid(string payload, int expected)
    {
        Assert.Equal(expected, Luhn.CheckDigitFor(payload));
    }

    [Fact]
    public void CheckDigitFor_RandomPayloads_AlwaysProducesValidNumbers()
    {
        var random = new Random(7);
        for (int i = 0; i < 200; i++)
        {
            string payload = string.Concat(Enumerable.Range(0, 15).Select(_ => random.Next(10).ToString(CultureInfo.InvariantCulture)));

            Assert.True(Luhn.IsValid(payload + Luhn.CheckDigitFor(payload).ToString(CultureInfo.InvariantCulture)));
        }
    }
}
