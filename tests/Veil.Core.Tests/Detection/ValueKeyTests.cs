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

    [Theory]
    [InlineData(FindingKind.TaxCode, "0101248141-001", "0101248141001")]
    [InlineData(FindingKind.TaxCode, "0101 248 141", "0101248141")]
    [InlineData(FindingKind.BankAccount, "1903 6666 6666 88", "19036666666688")]
    [InlineData(FindingKind.BankAccount, "STK 0071000123456", "0071000123456")]
    [InlineData(FindingKind.PaymentCard, "4111-1111-1111-1111", "4111111111111111")]
    [InlineData(FindingKind.SocialInsurance, "79 12345678", "7912345678")]
    [InlineData(FindingKind.DriverLicense, "012345678901", "012345678901")]
    public void For_OtherNumericKinds_KeepDigitsOnlyWithoutPhoneRepair(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(kind, value));
    }

    [Theory]
    [InlineData("84912345678")]
    [InlineData("912345678")]
    public void For_BankAccountThatLooksLikeAPhone_IsNotRewrittenToAPhoneNumber(string value)
    {
        Assert.Equal(value, ValueKey.For(FindingKind.BankAccount, value));
    }

    [Theory]
    [InlineData(FindingKind.Passport, "b 1234567", "B1234567")]
    [InlineData(FindingKind.Passport, "B1234567", "B1234567")]
    [InlineData(FindingKind.LicensePlate, "30a-123.45", "30A12345")]
    [InlineData(FindingKind.LicensePlate, "30A 123 45", "30A12345")]
    [InlineData(FindingKind.HealthInsurance, "dn 4 79 1234567890", "DN4791234567890")]
    [InlineData(FindingKind.HealthInsurance, "DN4791234567890", "DN4791234567890")]
    public void For_CodeKinds_ReturnsUpperCaseLettersAndDigits(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(kind, value));
    }

    [Theory]
    [InlineData("05/03/1990", "1990-03-05")]
    [InlineData("5-3-1990", "1990-03-05")]
    [InlineData("05.03.1990", "1990-03-05")]
    [InlineData("1990-03-05", "1990-03-05")]
    [InlineData("ngày 05 tháng 3 năm 1990", "1990-03-05")]
    [InlineData("1990", "1990")]
    public void For_DateOfBirth_ReturnsIsoDate(string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(FindingKind.DateOfBirth, value));
    }

    [Fact]
    public void For_DateOfBirthThatIsNotADate_ReturnsTrimmedLowerCase()
    {
        Assert.Equal("31/02/1990", ValueKey.For(FindingKind.DateOfBirth, " 31/02/1990 "));
        Assert.Equal("abc", ValueKey.For(FindingKind.DateOfBirth, " ABC "));
    }

    [Fact]
    public void For_Secret_IsExactAndCaseSensitiveButTrimmed()
    {
        Assert.Equal("ghp_AbCd", ValueKey.For(FindingKind.Secret, "  ghp_AbCd "));
        Assert.NotEqual(ValueKey.For(FindingKind.Secret, "ghp_AbCd"), ValueKey.For(FindingKind.Secret, "ghp_abcd"));
    }

    [Theory]
    [InlineData(FindingKind.IpAddress, " 192.168.1.10 ", "192.168.1.10")]
    [InlineData(FindingKind.IpAddress, "2001:DB8::1", "2001:db8::1")]
    public void For_IpAddress_ReturnsTrimmedLowerCase(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(kind, value));
    }

    [Theory]
    [InlineData("AA:BB:CC:DD:EE:FF")]
    [InlineData("aa-bb-cc-dd-ee-ff")]
    [InlineData("AABB.CCDD.EEFF")]
    [InlineData("aa:BB:cc:DD:ee:FF")]
    public void For_MacAddress_UnifiesCaseAndSeparators(string value)
    {
        Assert.Equal("aa:bb:cc:dd:ee:ff", ValueKey.For(FindingKind.MacAddress, value));
    }

    [Theory]
    [InlineData("AA:BB:CC:DD:EE", "aa:bb:cc:dd:ee")]
    [InlineData("AA-BB-CC-DD-EE-FF-00", "aa:bb:cc:dd:ee:ff:00")]
    [InlineData(" nonsense ", "nonsense")]
    public void For_MacAddressThatIsNotSixPairs_ReturnsTrimmedLowerCaseWithColons(string value, string expected)
    {
        Assert.Equal(expected, ValueKey.For(FindingKind.MacAddress, value));
    }
}
