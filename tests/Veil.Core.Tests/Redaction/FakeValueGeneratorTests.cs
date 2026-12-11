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
}
