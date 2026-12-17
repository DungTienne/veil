using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class BuiltInDetectorsTests
{
    private static readonly FindingKind[] _builtInKinds =
    [
        FindingKind.Phone,
        FindingKind.Email,
        FindingKind.CitizenId,
        FindingKind.LegacyId,
        FindingKind.PaymentCard,
        FindingKind.TaxCode,
        FindingKind.Passport,
        FindingKind.HealthInsurance,
        FindingKind.LicensePlate,
        FindingKind.IpAddress,
        FindingKind.MacAddress,
        FindingKind.BankAccount,
        FindingKind.SocialInsurance,
        FindingKind.DriverLicense,
        FindingKind.DateOfBirth,
    ];

    [Fact]
    public void Create_AllRulesEnabled_ReturnsOneDetectorPerKind()
    {
        var rules = _builtInKinds.Select(kind => (Rule)DetectionTestData.Rule(kind)).ToList();

        var detectors = BuiltInDetectors.Create(rules);

        Assert.Collection(
            detectors,
            detector => Assert.IsType<PhoneDetector>(detector),
            detector => Assert.IsType<EmailDetector>(detector),
            detector => Assert.IsType<CitizenIdDetector>(detector),
            detector => Assert.IsType<LegacyIdDetector>(detector),
            detector => Assert.IsType<PaymentCardDetector>(detector),
            detector => Assert.IsType<TaxCodeDetector>(detector),
            detector => Assert.IsType<PassportDetector>(detector),
            detector => Assert.IsType<HealthInsuranceDetector>(detector),
            detector => Assert.IsType<LicensePlateDetector>(detector),
            detector => Assert.IsType<IpAddressDetector>(detector),
            detector => Assert.IsType<MacAddressDetector>(detector),
            detector => Assert.IsType<BankAccountDetector>(detector),
            detector => Assert.IsType<SocialInsuranceDetector>(detector),
            detector => Assert.IsType<DriverLicenseDetector>(detector),
            detector => Assert.IsType<DateOfBirthDetector>(detector));
    }

    [Fact]
    public void Create_RuleOfAKindWithoutADetectorYet_IsIgnoredWithoutError()
    {
        var rules = Veil.Core.Profiles.DefaultProfile.Create("Default").Rules;

        var detectors = BuiltInDetectors.Create(rules);

        // Secrets are added by a later batch.
        Assert.Equal(_builtInKinds.Length, detectors.Count);
        Assert.Empty(BuiltInDetectors.Create([DetectionTestData.Rule(FindingKind.Secret)]));
    }

    [Theory]
    [InlineData(FindingKind.PaymentCard)]
    [InlineData(FindingKind.TaxCode)]
    [InlineData(FindingKind.Passport)]
    [InlineData(FindingKind.HealthInsurance)]
    [InlineData(FindingKind.LicensePlate)]
    [InlineData(FindingKind.IpAddress)]
    [InlineData(FindingKind.MacAddress)]
    [InlineData(FindingKind.BankAccount)]
    [InlineData(FindingKind.SocialInsurance)]
    [InlineData(FindingKind.DriverLicense)]
    [InlineData(FindingKind.DateOfBirth)]
    public void Create_NewKindDisabled_IsSkipped(FindingKind kind)
    {
        Assert.Empty(BuiltInDetectors.Create([DetectionTestData.Rule(kind, enabled: false)]));
        Assert.Single(BuiltInDetectors.Create([DetectionTestData.Rule(kind)]));
    }

    [Fact]
    public void Create_DisabledRule_IsSkipped()
    {
        Rule[] rules =
        [
            DetectionTestData.Rule(FindingKind.Phone, enabled: false),
            DetectionTestData.Rule(FindingKind.Email),
            DetectionTestData.Rule(FindingKind.CitizenId, enabled: false),
            DetectionTestData.Rule(FindingKind.LegacyId, enabled: false),
        ];

        var detectors = BuiltInDetectors.Create(rules);

        Assert.IsType<EmailDetector>(Assert.Single(detectors));
    }

    [Fact]
    public void Create_AllRulesDisabled_ReturnsEmpty()
    {
        var rules = _builtInKinds.Select(kind => (Rule)DetectionTestData.Rule(kind, enabled: false)).ToList();

        Assert.Empty(BuiltInDetectors.Create(rules));
    }

    [Fact]
    public void Create_NoRules_ReturnsEmpty()
    {
        Assert.Empty(BuiltInDetectors.Create([]));
    }

    [Fact]
    public void Create_CustomKindAndOtherRuleTypes_AreIgnored()
    {
        Rule[] rules =
        [
            DetectionTestData.Rule(FindingKind.Custom),
            new KeywordRule("kw", "Keyword", true, new RedactionOptions(RedactionMethod.MaskAll), ["abc"]),
        ];

        Assert.Empty(BuiltInDetectors.Create(rules));
    }

    [Fact]
    public void Create_DetectorsReportTheRuleId()
    {
        var detectors = BuiltInDetectors.Create([DetectionTestData.Rule(FindingKind.Email)]);

        var finding = Assert.Single(detectors[0].Detect(DetectionTestData.Segment("a@example.com")));

        Assert.Equal("builtin.Email", finding.RuleId);
    }

    [Fact]
    public void Create_TimeProvider_IsPassedToCitizenIdDetector()
    {
        var clock = new DetectionTestData.FixedTimeProvider(new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var detectors = BuiltInDetectors.Create([DetectionTestData.Rule(FindingKind.CitizenId)], clock);

        // Born 2025 is in the future for a clock set to 2010.
        Assert.Empty(detectors[0].Detect(DetectionTestData.Segment("079325000001")));
        Assert.Single(detectors[0].Detect(DetectionTestData.Segment("079305000001")));
    }

    [Fact]
    public void Create_TimeProvider_IsPassedToDateOfBirthDetector()
    {
        var clock = new DetectionTestData.FixedTimeProvider(new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var detectors = BuiltInDetectors.Create([DetectionTestData.Rule(FindingKind.DateOfBirth)], clock);

        Assert.Empty(detectors[0].Detect(DetectionTestData.Segment("Ngày sinh: 05/03/2015")));
        Assert.Single(detectors[0].Detect(DetectionTestData.Segment("Ngày sinh: 05/03/2005")));
    }

    [Fact]
    public void Create_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BuiltInDetectors.Create(null!));
    }
}
