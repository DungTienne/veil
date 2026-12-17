using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class TaxCodeChecksumTests
{
    // Public tax codes of listed companies: FPT, Vinamilk, Viettel.
    [Theory]
    [InlineData("0101248141")]
    [InlineData("0300588569")]
    [InlineData("0100109106")]
    public void IsValid_RealPublicTaxCode_ReturnsTrue(string code)
    {
        Assert.True(TaxCodeChecksum.IsValid(code));
    }

    [Theory]
    [InlineData("0101248142")] // Wrong check digit
    [InlineData("0101248140")]
    [InlineData("0300588560")]
    [InlineData("0100109107")]
    [InlineData("1101248141")] // A changed digit in the body
    [InlineData("010124814")] // Too short
    [InlineData("01012481411")] // Too long
    [InlineData("")]
    [InlineData("01012481a1")]
    [InlineData("0101248141-001")]
    public void IsValid_Invalid_ReturnsFalse(string code)
    {
        Assert.False(TaxCodeChecksum.IsValid(code));
    }

    [Theory]
    [InlineData("010124814", 1)]
    [InlineData("030058856", 9)]
    [InlineData("010010910", 6)]
    public void CheckDigitFor_RealPayload_ReturnsItsCheckDigit(string payload, int expected)
    {
        Assert.Equal(expected, TaxCodeChecksum.CheckDigitFor(payload));
    }

    [Fact]
    public void CheckDigitFor_PayloadWhoseFormulaGivesTen_ReturnsMinusOne()
    {
        // Zeros give a sum of 0, so 10 - (0 mod 11) = 10: no valid code exists for these digits.
        Assert.Equal(-1, TaxCodeChecksum.CheckDigitFor("000000000"));
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("1234567890")]
    [InlineData("12345678a")]
    public void CheckDigitFor_NotNineDigits_ReturnsMinusOne(string payload)
    {
        Assert.Equal(-1, TaxCodeChecksum.CheckDigitFor(payload));
    }
}
