using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Redaction;
using Veil.Core.Tests.Detection;
using Xunit;

namespace Veil.Core.Tests.Redaction;

/// <summary>Masking and fake values for the spans that the structured detectors really report (spaces, dashes, dots, prefix lengths).</summary>
public sealed class RedactionOfDetectedValuesTests
{
    private const int SeedCount = 20;

    public static TheoryData<FindingKind, string> DetectedValues => new()
    {
        { FindingKind.PaymentCard, "4111 1111 1111 1111 110" },
        { FindingKind.PaymentCard, "3782-822463-10005" },
        { FindingKind.PaymentCard, "9704123456789016" },
        { FindingKind.TaxCode, "0101248141" },
        { FindingKind.TaxCode, "0101248141 - 001" },
        { FindingKind.TaxCode, "079201234567" },
        { FindingKind.Passport, "B1234567" },
        { FindingKind.Passport, "AB123456" },
        { FindingKind.HealthInsurance, "DN4012345678901" },
        { FindingKind.HealthInsurance, "DN 4 012345678901" },
        { FindingKind.HealthInsurance, "0123456789" },
        { FindingKind.LicensePlate, "30A-123.45" },
        { FindingKind.LicensePlate, "59-X1 123.45" },
        { FindingKind.LicensePlate, "51F - 12345" },
        { FindingKind.LicensePlate, "29LD12345" },
        { FindingKind.IpAddress, "192.168.1.1" },
        { FindingKind.IpAddress, "10.0.0.1/24" },
        { FindingKind.IpAddress, "2001:db8::1/64" },
        { FindingKind.IpAddress, "::1" },
        { FindingKind.MacAddress, "00:1A:2B:3C:4D:5E" },
        { FindingKind.MacAddress, "00-1a-2b-3c-4d-5e" },
        { FindingKind.MacAddress, "001A.2B3C.4D5E" },
        { FindingKind.MacAddress, "12-34-56-78-90-12" },
    };

    [Theory]
    [MemberData(nameof(DetectedValues))]
    public void MaskPartial_KeepsTheLengthAndSeparatorsAndHidesAtLeastHalf(FindingKind kind, string value)
    {
        string masked = Masking.MaskPartial(kind, value);

        Assert.Equal(value.Length, masked.Length);
        int alphanumeric = 0;
        int visible = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsLetterOrDigit(value[i]))
            {
                Assert.Equal(value[i], masked[i]);
                continue;
            }

            alphanumeric++;
            visible += masked[i] == value[i] ? 1 : 0;
            Assert.True(masked[i] == value[i] || masked[i] == '*');
        }

        Assert.True(visible * 2 <= alphanumeric, $"{value} -> {masked}");
    }

    [Theory]
    [MemberData(nameof(DetectedValues))]
    public void Generate_KeepsTheSeparatorsAndChangesTheValue(FindingKind kind, string value)
    {
        bool isIpAddress = kind == FindingKind.IpAddress;
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(kind, value, new Random(seed));

            Assert.NotEqual(value, fake);
            if (isIpAddress)
            {
                continue;
            }

            Assert.Equal(value.Length, fake.Length);
            for (int i = 0; i < value.Length; i++)
            {
                if (!char.IsLetterOrDigit(value[i]))
                {
                    Assert.Equal(value[i], fake[i]);
                }
            }
        }
    }

    [Fact]
    public void Generate_FakeCardOfAGroupedVisa_IsAValidCardNumberThatKeepsTheGrouping()
    {
        var detector = new PaymentCardDetector(DetectionTestData.Rule(FindingKind.PaymentCard));
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.PaymentCard, "4111 1111 1111 1111", new Random(seed));

            var finding = Assert.Single(detector.Detect(DetectionTestData.Segment(fake)));
            Assert.Equal(fake, finding.Value);
        }
    }

    [Fact]
    public void Generate_FakeTaxCodeWithBranch_HasAValidCheckDigitAndKeepsTheBranch()
    {
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.TaxCode, "0101248141-001", new Random(seed));

            Assert.EndsWith("-001", fake, StringComparison.Ordinal);
            Assert.True(TaxCodeChecksum.IsValid(fake.AsSpan(0, 10)), fake);
        }
    }

    [Fact]
    public void Generate_FakeLicensePlate_KeepsThePlateShapeWithAProvinceCode()
    {
        var detector = new LicensePlateDetector(DetectionTestData.Rule(FindingKind.LicensePlate));
        for (int seed = 0; seed < SeedCount; seed++)
        {
            string fake = FakeValueGenerator.Generate(FindingKind.LicensePlate, "30A-123.45", new Random(seed));

            var finding = Assert.Single(detector.Detect(DetectionTestData.Segment(fake)));
            Assert.Equal(fake, finding.Value);
        }
    }
}
