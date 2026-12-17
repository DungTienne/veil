using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class BuiltInDetectorsTests
{
    private static readonly FindingKind[] _builtInKinds =
        [FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId, FindingKind.LegacyId];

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
            detector => Assert.IsType<LegacyIdDetector>(detector));
    }

    [Fact]
    public void Create_RulesOfKindsWithoutADetectorYet_AreIgnoredWithoutError()
    {
        var rules = Veil.Core.Profiles.DefaultProfile.Create("Default").Rules;

        var detectors = BuiltInDetectors.Create(rules);

        Assert.Equal(4, detectors.Count);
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
    public void Create_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BuiltInDetectors.Create(null!));
    }
}
