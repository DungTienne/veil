using System.Globalization;
using System.Text.RegularExpressions;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Redaction;
using Veil.Core.Tests.Detection;
using Xunit;

namespace Veil.Core.Tests.Redaction;

public sealed class FakeValueGeneratorTests
{
    private const int SeedCount = 40;

    private static readonly DetectionTestData.FixedTimeProvider _clock =
        new(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero));

    private static readonly PhoneDetector _phoneDetector = new(DetectionTestData.Rule(FindingKind.Phone));
    private static readonly CitizenIdDetector _citizenIdDetector = new(DetectionTestData.Rule(FindingKind.CitizenId), _clock);
    private static readonly EmailDetector _emailDetector = new(DetectionTestData.Rule(FindingKind.Email));

    // True when both strings have the same length and the same non-digit characters at the same positions.
    private static bool SameDigitLayout(string original, string fake)
    {
        if (original.Length != fake.Length)
        {
            return false;
        }

        for (int i = 0; i < original.Length; i++)
        {
            bool originalIsDigit = char.IsAsciiDigit(original[i]);
            if (originalIsDigit != char.IsAsciiDigit(fake[i]) || (!originalIsDigit && original[i] != fake[i]))
            {
                return false;
            }
        }

        return true;
    }

    // True when digits stay digits, letters stay letters of the same case and every other character is unchanged.
    private static bool SameCharacterClasses(string original, string fake)
    {
        if (original.Length != fake.Length)
        {
            return false;
        }

        for (int i = 0; i < original.Length; i++)
        {
            bool same = char.IsAsciiDigit(original[i]) ? char.IsAsciiDigit(fake[i])
                : char.IsLetter(original[i]) ? char.IsLetter(fake[i]) && char.IsUpper(original[i]) == char.IsUpper(fake[i])
                : original[i] == fake[i];
            if (!same)
            {
                return false;
            }
        }

        return true;
    }

    [Theory]
    [InlineData("0912345678")]
    [InlineData("0912 345 678")]
    [InlineData("0912.345.678")]
    [InlineData("+84912345678")]
    [InlineData("+84 912 345 678")]
    [InlineData("(+84) 912-345-678")]
    [InlineData("+84 0912345678")] // Stray 0 after the country code
    [InlineData("84912345678")]
    [InlineData("024 3999 8888")]
    [InlineData("(024) 3999 8888")]
    [InlineData("+84 24 3999 8888")]
    [InlineData("02838221234")]
    [InlineData("1900 6868")]
    [InlineData("1800 123 456")]
    [InlineData("912345678")] // Bare 9-digit mobile (leading 0 lost)
    public void Generate_Phone_StillLooksLikeAPhoneWithTheSameLayout(string original)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.Phone, original, new Random(seed));

            Assert.True(SameDigitLayout(original, fake), $"Layout changed: {fake}");
            var finding = Assert.Single(_phoneDetector.Detect(DetectionTestData.Segment(fake)));
            Assert.Equal(FindingKind.Phone, finding.Kind);
            Assert.Equal(0, finding.Start);
            Assert.Equal(fake.Length, finding.Length);
        }
    }

    [Theory]
    [InlineData("0912345678", "0")]
    [InlineData("+84 912 345 678", "+84")]
    [InlineData("024 3999 8888", "024")]
    [InlineData("+84 24 3999 8888", "+84 2")]
    [InlineData("1900 6868", "1900")]
    [InlineData("1800 123 456", "1800")]
    public void Generate_Phone_KeepsCountryCodeAreaCodeOrHotlineNumber(string original, string expectedStart)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.Phone, original, new Random(seed));

            Assert.StartsWith(expectedStart, fake);
        }
    }

    [Theory]
    [InlineData("079095123456")]
    [InlineData("001185000001")]
    public void Generate_CitizenId_HasValidStructure(string original)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.CitizenId, original, new Random(seed));

            var finding = Assert.Single(_citizenIdDetector.Detect(DetectionTestData.Segment(fake)));
            Assert.Equal(FindingKind.CitizenId, finding.Kind);
            Assert.Equal(fake, finding.Value);
        }
    }

    [Fact]
    public void Generate_CitizenIdWithSeparators_KeepsLayout()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.CitizenId, "079 095 123 456", new Random(1));

        Assert.True(SameDigitLayout("079 095 123 456", fake));
    }

    [Theory]
    [InlineData("0790951234")] // Not 12 digits: only the shape is kept
    [InlineData("abc")]
    [InlineData("")]
    public void Generate_CitizenIdWithUnexpectedLength_KeepsShape(string original)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.CitizenId, original, new Random(1));

        Assert.Equal(original.Length, fake.Length);
    }

    [Theory]
    [InlineData("123456789")]
    [InlineData("123 456 789")]
    [InlineData("012-345-678")]
    public void Generate_LegacyId_ReplacesOnlyDigits(string original)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.LegacyId, original, new Random(1));

        Assert.True(SameDigitLayout(original, fake));
    }

    [Fact]
    public void Generate_Email_KeepsLocalPartShapeAndUsesExampleDomain()
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.Email, "Nguyen.Van_01@gmail.com", new Random(seed));

            Assert.EndsWith("@example.com", fake);
            string local = fake[..fake.IndexOf('@')];
            Assert.Equal("Nguyen.Van_01".Length, local.Length);
            Assert.True(char.IsAsciiLetterUpper(local[0]));
            Assert.All(local[1..6], c => Assert.True(char.IsAsciiLetterLower(c)));
            Assert.Equal('.', local[6]);
            Assert.True(char.IsAsciiLetterUpper(local[7]));
            Assert.Equal('_', local[10]);
            Assert.True(char.IsAsciiDigit(local[11]) && char.IsAsciiDigit(local[12]));

            var finding = Assert.Single(_emailDetector.Detect(DetectionTestData.Segment(fake)));
            Assert.Equal(fake, finding.Value);
        }
    }

    [Theory]
    [InlineData("a+tag@sub.domain.vn", 5)]
    [InlineData("a@b@c.com", 3)]
    public void Generate_Email_SplitsAtTheLastAt(string original, int localLength)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.Email, original, new Random(1));

        Assert.EndsWith("@example.com", fake);
        Assert.Equal(localLength + "@example.com".Length, fake.Length);
    }

    [Fact]
    public void Generate_EmailWithoutAt_KeepsShapeOnly()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.Email, "plain.Text9", new Random(1));

        Assert.Equal("plain.Text9".Length, fake.Length);
        Assert.DoesNotContain("example.com", fake);
        Assert.Equal('.', fake[5]);
    }

    [Fact]
    public void Generate_Custom_KeepsShape()
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.Custom, "KH-1234", new Random(seed));

            Assert.Matches("^[A-Z]{2}-[0-9]{4}$", fake);
        }
    }

    [Fact]
    public void Generate_CustomWithVietnameseLetters_UsesAsciiLettersOfTheSameCase()
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.Custom, "Đặng Văn Ơn, (số 5)", new Random(seed));

            Assert.Matches("^[A-Z][a-z]{3} [A-Z][a-z]{2} [A-Z][a-z]{1}, \\([a-z]{2} [0-9]\\)$", fake);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("---")]
    public void Generate_CustomWithoutLettersOrDigits_ReturnsItUnchanged(string original)
    {
        Assert.Equal(original, FakeValueGenerator.Generate(FindingKind.Custom, original, new Random(1)));
    }

    [Theory]
    [InlineData("12")]
    [InlineData("")]
    [InlineData("0912")]
    [InlineData("8412345")]
    public void Generate_PhoneThatIsNotARealPhone_DoesNotThrowAndKeepsLength(string original)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.Phone, original, new Random(1));

        Assert.Equal(original.Length, fake.Length);
    }

    [Fact]
    public void Generate_ValueLongerThanStackBuffer_Works()
    {
        string original = "KH-" + new string('7', 300);

        string fake = FakeValueGenerator.Generate(FindingKind.Custom, original, new Random(1));

        Assert.Equal(original.Length, fake.Length);
        Assert.Equal('-', fake[2]);
    }

    [Fact]
    public void Generate_PhoneLongerThanStackBuffer_Works()
    {
        string original = "0912" + new string('5', 200);

        string fake = FakeValueGenerator.Generate(FindingKind.Phone, original, new Random(1));

        Assert.True(SameDigitLayout(original, fake));
    }

    [Theory]
    [InlineData("0101248141")]
    [InlineData("0101248141-001")]
    [InlineData("0101 248 141")]
    [InlineData("MST: 0300588569")]
    public void Generate_TaxCode_HasValidCheckDigitAndKeepsLayoutAndBranchSuffix(string original)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.TaxCode, original, new Random(seed));

            Assert.True(SameDigitLayout(original, fake), $"{original} -> {fake}");
            string digits = new([.. fake.Where(char.IsAsciiDigit)]);
            Assert.True(TaxCodeChecksum.IsValid(digits.AsSpan(0, 10)), fake);
            string originalDigits = new([.. original.Where(char.IsAsciiDigit)]);
            Assert.Equal(originalDigits.AsSpan(10).ToString(), digits.AsSpan(10).ToString());
        }
    }

    [Theory]
    [InlineData("012345678901")]
    [InlineData("12345")]
    public void Generate_TaxCodeOfAnotherLength_KeepsLayoutWithRandomDigits(string original)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.TaxCode, original, new Random(1));

        Assert.True(SameDigitLayout(original, fake));
    }

    [Theory]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("5555-5555-5555-4444")]
    [InlineData("378282246310005")]
    [InlineData("9704 1234 5678 9012 345")]
    [InlineData("4111111111111")]
    public void Generate_PaymentCard_KeepsFirstDigitAndLayoutAndPassesLuhn(string original)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.PaymentCard, original, new Random(seed));

            Assert.True(SameDigitLayout(original, fake), $"{original} -> {fake}");
            Assert.Equal(original[0], fake[0]);
            Assert.True(Luhn.IsValid(new string([.. fake.Where(char.IsAsciiDigit)])), fake);
        }
    }

    [Fact]
    public void Generate_PaymentCardWithUnexpectedLength_KeepsShape()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.PaymentCard, "1234 5678", new Random(1));

        Assert.True(SameDigitLayout("1234 5678", fake));
    }

    [Theory]
    [InlineData("192.168.1.10", "")]
    [InlineData("10.0.0.1/24", "/24")]
    [InlineData("8.8.8.8", "")]
    public void Generate_IpV4_ComesFromADocumentationRangeAndKeepsThePrefixLength(string original, string suffix)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.IpAddress, original, new Random(seed));

            Assert.Matches(@"^(192\.0\.2|198\.51\.100|203\.0\.113)\.(?:[1-9]|[1-9]\d|1\d\d|2[0-4]\d|25[0-4])(/\d+)?$", fake);
            Assert.EndsWith(suffix, fake, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("2001:0db8:85a3::8a2e:0370:7334", false, "")]
    [InlineData("fe80::1", false, "")]
    [InlineData("FE80::ABCD:1", true, "")]
    [InlineData("fd00::1/64", false, "/64")]
    public void Generate_IpV6_UsesTheDocumentationPrefixAndKeepsCaseAndPrefixLength(string original, bool upper, string suffix)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.IpAddress, original, new Random(seed));

            Assert.StartsWith("2001:db8:", fake, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith(suffix, fake, StringComparison.Ordinal);
            string address = suffix.Length == 0 ? fake : fake[..fake.IndexOf('/', StringComparison.Ordinal)];
            Assert.True(System.Net.IPAddress.TryParse(address, out _), fake);
            Assert.Equal(upper, fake.Any(ch => ch is >= 'A' and <= 'F'));
        }
    }

    [Theory]
    [InlineData("AA:BB:CC:DD:EE:FF", true)]
    [InlineData("aa-bb-cc-dd-ee-ff", false)]
    [InlineData("aabb.ccdd.eeff", false)]
    [InlineData("A1B2C3D4E5F6", true)]
    public void Generate_MacAddress_IsLocallyAdministeredAndKeepsSeparatorsAndCase(string original, bool upper)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.MacAddress, original, new Random(seed));

            Assert.Equal(original.Length, fake.Length);
            Assert.StartsWith("02", fake.Replace(":", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal).Replace(".", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
            for (int i = 0; i < original.Length; i++)
            {
                if (char.IsAsciiHexDigit(original[i]))
                {
                    Assert.True(char.IsAsciiHexDigit(fake[i]), fake);
                    Assert.False(char.IsAsciiLetter(fake[i]) && char.IsAsciiLetterUpper(fake[i]) != upper, fake);
                }
                else
                {
                    Assert.Equal(original[i], fake[i]);
                }
            }
        }
    }

    [Theory]
    [InlineData("AKIAIOSFODNN7EXAMPLE", "AKIA")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789", "ghp_")]
    [InlineData("github_pat_11ABCDEFG0abcdefgh", "github_pat_")]
    [InlineData("sk-ant-abc123def456ghi789", "sk-ant-")]
    [InlineData("xoxb-1234567890-abcdefghij", "xoxb-")]
    [InlineData("sk-proj-abc123def456ghi789", "sk-proj-")]
    [InlineData("sk_test_abcdefghijklmnop12", "sk_test_")]
    [InlineData("rk_test_abcdefghijklmnop12", "rk_test_")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30.abc", "eyJ")]
    [InlineData("Bearer abcdefghijklmnop12", "Bearer ")]
    [InlineData("hunter2secret", "")]
    public void Generate_Secret_KeepsTheKnownPrefixAndTheShapeOfTheRest(string original, string prefix)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.Secret, original, new Random(3));

        Assert.StartsWith(prefix, fake, StringComparison.Ordinal);
        Assert.Equal(original.Length, fake.Length);
        for (int i = prefix.Length; i < original.Length; i++)
        {
            Assert.Equal(char.IsAsciiDigit(original[i]), char.IsAsciiDigit(fake[i]));
            Assert.Equal(char.IsLetter(original[i]) && char.IsUpper(original[i]), char.IsLetter(fake[i]) && char.IsUpper(fake[i]));
            if (!char.IsLetterOrDigit(original[i]))
            {
                Assert.Equal(original[i], fake[i]);
            }
        }
    }

    [Theory]
    [InlineData("05/03/1990", @"^\d{2}/\d{2}/\d{4}$")]
    [InlineData("5-3-1990", @"^\d{1,2}-\d{1,2}-\d{4}$")]
    [InlineData("05.03.1990", @"^\d{2}\.\d{2}\.\d{4}$")]
    [InlineData("1990-03-05", @"^\d{4}-\d{2}-\d{2}$")]
    [InlineData("ngày 05 tháng 3 năm 1990", @"^ngày \d{2} tháng \d{1,2} năm \d{4}$")]
    [InlineData("1990", @"^\d{4}$")]
    public void Generate_DateOfBirth_KeepsTheWrittenLayoutAndIsAnAdultAged18To70(string original, string layout)
    {
        var now = new DateTime(2026, 6, 15);
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.DateOfBirth, original, new Random(seed), _clock);

            Assert.Matches(layout, fake);
            Assert.True(VietnamDate.TryParse(fake, timeProvider: null, out int year, out int month, out int day), fake);
            if (month == 0)
            {
                Assert.InRange(year, now.Year - 70, now.Year - 18);
            }
            else
            {
                var born = new DateTime(year, month, day);
                Assert.InRange(born, now.AddYears(-70), now.AddYears(-18));
            }
        }
    }

    [Fact]
    public void Generate_DateOfBirthThatDoesNotParse_KeepsShape()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.DateOfBirth, "31/02/1990", new Random(1), _clock);

        Assert.True(SameDigitLayout("31/02/1990", fake));
    }

    [Fact]
    public void Generate_DateOfBirthWithoutClock_UsesTheSystemClock()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.DateOfBirth, "05/03/1990", new Random(2));

        Assert.True(VietnamDate.TryParse(fake, TimeProvider.System, out _, out _, out _), fake);
    }

    [Theory]
    [InlineData("B1234567", "B")]
    [InlineData("AB1234567", "AB")]
    [InlineData("C 1234567", "C")]
    [InlineData("1234567", "")]
    public void Generate_Passport_KeepsLeadingLettersAndReplacesTheRest(string original, string letters)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.Passport, original, new Random(5));

        Assert.StartsWith(letters, fake, StringComparison.Ordinal);
        Assert.True(SameDigitLayout(original[letters.Length..], fake[letters.Length..]));
    }

    [Theory]
    [InlineData("DN4791234567890", "DN4")]
    [InlineData("DN 4 79 1234567890", "DN 4")]
    [InlineData("hc4791234567890", "hc4")]
    public void Generate_HealthInsurance_KeepsTheGroupCodeAndLevel(string original, string kept)
    {
        string fake = FakeValueGenerator.Generate(FindingKind.HealthInsurance, original, new Random(5));

        Assert.StartsWith(kept, fake, StringComparison.Ordinal);
        Assert.Equal(original.Length, fake.Length);
        Assert.True(SameDigitLayout(original[kept.Length..], fake[kept.Length..]));
    }

    [Theory]
    [InlineData("30A-123.45")]
    [InlineData("59X1-123.45")]
    [InlineData("29LD-12345")]
    [InlineData("30A12345")]
    public void Generate_LicensePlate_ChoosesAProvinceCodeAndKeepsTheShape(string original)
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.LicensePlate, original, new Random(seed));

            Assert.Equal(original.Length, fake.Length);
            Assert.InRange(int.Parse(fake.AsSpan(0, 2), CultureInfo.InvariantCulture), 11, 99);
            Assert.True(SameCharacterClasses(original.AsSpan(2).ToString(), fake.AsSpan(2).ToString()), fake);
        }
    }

    [Fact]
    public void Generate_LicensePlateWithoutProvinceDigits_KeepsShape()
    {
        string fake = FakeValueGenerator.Generate(FindingKind.LicensePlate, "LD-1234", new Random(1));

        Assert.Matches(@"^[A-Z]{2}-\d{4}$", fake);
    }

    [Theory]
    [InlineData(FindingKind.BankAccount, "0071 0001 23456")]
    [InlineData(FindingKind.SocialInsurance, "7912345678")]
    [InlineData(FindingKind.DriverLicense, "012345678901")]
    [InlineData(FindingKind.DriverLicense, "B2 1234567")]
    public void Generate_NumberKindsWithoutChecksum_KeepTheLayoutWithRandomDigits(FindingKind kind, string original)
    {
        string fake = FakeValueGenerator.Generate(kind, original, new Random(9));

        Assert.Equal(original.Length, fake.Length);
        for (int i = 0; i < original.Length; i++)
        {
            Assert.Equal(char.IsAsciiDigit(original[i]), char.IsAsciiDigit(fake[i]));
            Assert.Equal(char.IsLetter(original[i]), char.IsLetter(fake[i]));
        }
    }

    [Fact]
    public void Generate_EveryBuiltInKind_DoesNotThrowOnAnEmptyOrOddValue()
    {
        foreach (FindingKind kind in FindingKinds.BuiltInOrder)
        {
            foreach (string value in new[] { string.Empty, "---", "x", new string('9', 300) })
            {
                string fake = FakeValueGenerator.Generate(kind, value, new Random(1), _clock);

                Assert.NotNull(fake);
            }
        }
    }
}
