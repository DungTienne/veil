using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class AllowlistTests
{
    private static Finding Finding(FindingKind kind, string value) =>
        new(new TextLocation("doc", 0), 0, value.Length, kind, value, Confidence.High);

    private static Allowlist Create(params string[] values) =>
        new(values.Select(value => new AllowlistEntry(value)));

    [Theory]
    [InlineData("1900 6868")]
    [InlineData("19006868")]
    [InlineData("1900.6868")]
    [InlineData("1900-6868")]
    [InlineData(" 1900 6868 ")]
    public void IsAllowed_SameHotlineInAnyFormat_ReturnsTrue(string foundValue)
    {
        var allowlist = Create("1900 6868");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Phone, foundValue)));
    }

    [Theory]
    [InlineData("0912345678")]
    [InlineData("+84 912 345 678")]
    [InlineData("+84912345678")]
    [InlineData("(+84) 912.345.678")]
    [InlineData("84912345678")]
    [InlineData("0912 345 678")]
    [InlineData("912345678")]
    public void IsAllowed_SameMobileInAnyFormat_ReturnsTrue(string foundValue)
    {
        var allowlist = Create("+84 912 345 678");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Phone, foundValue)));
        Assert.True(Create("0912345678").IsAllowed(Finding(FindingKind.Phone, foundValue)));
    }

    [Fact]
    public void IsAllowed_LandlineWithCountryCode_MatchesLocalFormat()
    {
        var allowlist = Create("+84 24 3999 8888");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Phone, "(024) 3999 8888")));
    }

    [Theory]
    [InlineData("0912345679")]
    [InlineData("1900 6869")]
    [InlineData("0912 345")]
    public void IsAllowed_DifferentNumber_ReturnsFalse(string foundValue)
    {
        var allowlist = Create("0912345678", "1900 6868");

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Phone, foundValue)));
    }

    [Fact]
    public void IsAllowed_CitizenIdAndLegacyId_UseNumberMatching()
    {
        var allowlist = Create("079 095 123 456", "123456789");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.CitizenId, "079095123456")));
        Assert.True(allowlist.IsAllowed(Finding(FindingKind.LegacyId, "123456789")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.LegacyId, "123456780")));
    }

    [Theory]
    [InlineData("Support@Example.com")]
    [InlineData("SUPPORT@EXAMPLE.COM")]
    [InlineData("  support@example.com ")]
    public void IsAllowed_EmailWithDifferentCase_ReturnsTrue(string foundValue)
    {
        var allowlist = Create("support@example.com");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Email, foundValue)));
    }

    [Fact]
    public void IsAllowed_DifferentEmail_ReturnsFalse()
    {
        var allowlist = Create("support@example.com");

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Email, "other@example.com")));
    }

    [Fact]
    public void IsAllowed_CustomFinding_UsesTextMatching()
    {
        var allowlist = Create("Công ty ABC", "0912 345 678");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Custom, "CÔNG TY abc")));
        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Custom, "0912 345 678")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Custom, "0912345678")));
    }

    [Fact]
    public void IsAllowed_EmailEntryDoesNotAllowPhone()
    {
        var allowlist = Create("support@example.com");

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Phone, "support@example.com")));
    }

    [Fact]
    public void IsAllowed_EmptyAllowlist_ReturnsFalse()
    {
        var allowlist = new Allowlist([]);

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Phone, "0912345678")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Email, "a@example.com")));
    }

    [Fact]
    public void IsAllowed_BlankEntries_AreIgnored()
    {
        var allowlist = Create("", "   ");

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Custom, "")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Phone, "0912345678")));
    }

    [Fact]
    public void IsAllowed_VeryLongNumberLikeEntry_DoesNotThrow()
    {
        var allowlist = Create(new string('1', 500));

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Phone, new string('1', 500))));
    }

    [Fact]
    public void IsAllowed_NullFinding_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Create("1").IsAllowed(null!));
    }

    [Fact]
    public void Constructor_NullEntries_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new Allowlist(null!));
    }

    [Theory]
    [InlineData("1900 6868")]
    [InlineData("19006868")]
    [InlineData("1900.6868")]
    [InlineData(" 1900-6868 ")]
    public void ContainsValue_HotlineInAnyFormat_ReturnsTrue(string value)
    {
        Assert.True(Create("1900 6868").ContainsValue(value));
    }

    [Theory]
    [InlineData("0912345678")]
    [InlineData("+84 912 345 678")]
    [InlineData("84912345678")]
    [InlineData("912345678")]
    public void ContainsValue_MobileWithCountryCode_MatchesLocalFormat(string value)
    {
        Assert.True(Create("+84912345678").ContainsValue(value));
    }

    [Theory]
    [InlineData("HELLO@Example.com")]
    [InlineData("  hello@example.com ")]
    public void ContainsValue_TextIgnoresCase_ReturnsTrue(string value)
    {
        Assert.True(Create("hello@example.com").ContainsValue(value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0987654321")]
    [InlineData("other@example.com")]
    public void ContainsValue_ValueNotListedOrBlank_ReturnsFalse(string value)
    {
        Assert.False(Create("0912345678", "hello@example.com").ContainsValue(value));
    }

    [Fact]
    public void ContainsValue_EmptyAllowlist_ReturnsFalse()
    {
        Assert.False(Create().ContainsValue("0912345678"));
    }

    [Theory]
    [InlineData(FindingKind.BankAccount, "0071000123456")]
    [InlineData(FindingKind.BankAccount, "0071 0001 23456")]
    [InlineData(FindingKind.PaymentCard, "0071-0001-23456")]
    [InlineData(FindingKind.TaxCode, "0071000123456")]
    public void IsAllowed_NumericKinds_CompareByDigits(FindingKind kind, string foundValue)
    {
        var allowlist = Create("0071000123456");

        Assert.True(allowlist.IsAllowed(Finding(kind, foundValue)));
    }

    [Fact]
    public void IsAllowed_BankAccountEntry_DoesNotApplyThePhoneCountryCodeRule()
    {
        // As a phone number 84912345678 equals 0912345678, but an account number is only its digits.
        var allowlist = Create("84912345678");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.BankAccount, "84912345678")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.BankAccount, "0912345678")));
        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Phone, "0912345678")));
    }

    [Theory]
    [InlineData(FindingKind.Passport, "B1234567")]
    [InlineData(FindingKind.Passport, "b 1234567")]
    [InlineData(FindingKind.LicensePlate, "30A-123.45")]
    [InlineData(FindingKind.LicensePlate, "30a12345")]
    public void IsAllowed_CodeKinds_IgnoreCaseAndSeparators(FindingKind kind, string foundValue)
    {
        var allowlist = Create("B1234567", "30A-123.45");

        Assert.True(allowlist.IsAllowed(Finding(kind, foundValue)));
    }

    [Fact]
    public void IsAllowed_CodeEntry_DoesNotAllowADifferentCode()
    {
        var allowlist = Create("30A-123.45");

        Assert.False(allowlist.IsAllowed(Finding(FindingKind.LicensePlate, "30A-123.46")));
    }

    [Theory]
    [InlineData("05/03/1990")]
    [InlineData("5-3-1990")]
    [InlineData("1990-03-05")]
    [InlineData("ngày 05 tháng 3 năm 1990")]
    public void IsAllowed_DateOfBirth_ComparesByCalendarDate(string foundValue)
    {
        var allowlist = Create("05.03.1990");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.DateOfBirth, foundValue)));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.DateOfBirth, "06/03/1990")));
    }

    [Theory]
    [InlineData("AA-BB-CC-DD-EE-FF")]
    [InlineData("aa:bb:cc:dd:ee:ff")]
    [InlineData("AABB.CCDD.EEFF")]
    public void IsAllowed_MacAddress_IgnoresSeparatorsAndCase(string foundValue)
    {
        var allowlist = Create("aa:bb:cc:dd:ee:ff");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.MacAddress, foundValue)));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.MacAddress, "aa:bb:cc:dd:ee:00")));
    }

    [Fact]
    public void IsAllowed_Secret_IsExactAndCaseSensitive()
    {
        var allowlist = Create("ghp_ExampleToken");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.Secret, " ghp_ExampleToken ")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.Secret, "ghp_exampletoken")));
    }

    [Fact]
    public void IsAllowed_IpAddress_IgnoresCase()
    {
        var allowlist = Create("2001:DB8::1", "10.0.0.1");

        Assert.True(allowlist.IsAllowed(Finding(FindingKind.IpAddress, "2001:db8::1")));
        Assert.True(allowlist.IsAllowed(Finding(FindingKind.IpAddress, "10.0.0.1")));
        Assert.False(allowlist.IsAllowed(Finding(FindingKind.IpAddress, "10.0.0.2")));
    }

    [Fact]
    public void IsAllowed_EmptyAllowlist_AllowsNothingOfTheNewKinds()
    {
        var allowlist = Create();

        foreach (var kind in FindingKinds.BuiltInOrder)
        {
            Assert.False(allowlist.IsAllowed(Finding(kind, "05/03/1990")));
        }
    }

    [Theory]
    [InlineData("0071 0001 23456", true)]
    [InlineData("05/03/1990", true)]
    [InlineData("AA:BB:CC:DD:EE:FF", true)]
    [InlineData("1990-03-06", false)]
    [InlineData("hello", false)]
    public void ContainsValue_OtherSpellings_AreFoundByTheirKeys(string value, bool expected)
    {
        var allowlist = Create("00710001 23456", "5.3.1990", "aa-bb-cc-dd-ee-ff");

        Assert.Equal(expected, allowlist.ContainsValue(value));
    }
}
