using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class CustomRuleDetectorsTests
{
    [Fact]
    public void Create_ValidRules_ReturnsDetectorsInRuleOrder()
    {
        Rule[] rules =
        [
            DetectionTestData.Labels(["Tên"], id: "label"),
            DetectionTestData.Keywords(["ABC"], id: "keyword"),
            DetectionTestData.Pattern("KH-####", id: "pattern"),
        ];

        var set = CustomRuleDetectors.Create(rules);

        Assert.Empty(set.Invalid);
        Assert.Collection(
            set.Detectors,
            detector => Assert.IsType<LabelDetector>(detector),
            detector => Assert.IsType<KeywordDetector>(detector),
            detector => Assert.IsType<PatternDetector>(detector));
    }

    [Fact]
    public void Create_DisabledRules_AreSkippedWithoutBeingReported()
    {
        Rule[] rules =
        [
            DetectionTestData.Keywords(["ABC"], enabled: false),
            DetectionTestData.Pattern("(broken", isRegex: true, enabled: false),
            DetectionTestData.Labels([], enabled: false),
        ];

        var set = CustomRuleDetectors.Create(rules);

        Assert.Empty(set.Detectors);
        Assert.Empty(set.Invalid);
    }

    [Fact]
    public void Create_RulesOfOtherKinds_AreIgnored()
    {
        var set = CustomRuleDetectors.Create([DetectionTestData.Rule(FindingKind.Phone), DetectionTestData.Keywords(["ABC"])]);

        Assert.IsType<KeywordDetector>(Assert.Single(set.Detectors));
        Assert.Empty(set.Invalid);
    }

    [Fact]
    public void Create_InvalidRules_AreSkippedAndReportedInOrder()
    {
        Rule[] rules =
        [
            DetectionTestData.Keywords([], id: "kw-empty"),
            DetectionTestData.Keywords(["ABC"], id: "kw-ok"),
            DetectionTestData.Pattern("", id: "pat-empty"),
            DetectionTestData.Pattern("(broken", isRegex: true, id: "pat-broken"),
            DetectionTestData.Labels([" "], id: "lab-empty"),
            DetectionTestData.Labels(["Tên"], LabelValueEnd.WordCount, 0, id: "lab-count"),
            DetectionTestData.Labels(["Tên"], id: "lab-ok"),
        ];

        var set = CustomRuleDetectors.Create(rules);

        Assert.Equal(2, set.Detectors.Count);
        Assert.Equal(
            [
                new InvalidRule("kw-empty", CustomRuleError.NoValues),
                new InvalidRule("pat-empty", CustomRuleError.EmptyPattern),
                new InvalidRule("pat-broken", CustomRuleError.InvalidRegex),
                new InvalidRule("lab-empty", CustomRuleError.NoLabels),
                new InvalidRule("lab-count", CustomRuleError.InvalidWordCount),
            ],
            set.Invalid);
    }

    [Fact]
    public void Create_Detectors_ProduceFindingsWithTheirRuleIds()
    {
        var set = CustomRuleDetectors.Create(
        [
            DetectionTestData.Keywords(["ABC"], id: "keyword"),
            DetectionTestData.Pattern("KH-####", id: "pattern"),
            DetectionTestData.Labels(["Tên"], id: "label"),
        ]);
        var segment = DetectionTestData.Segment("Tên: An, ABC, KH-1234");

        string?[] ruleIds = [.. set.Detectors.SelectMany(detector => detector.Detect(segment)).Select(finding => finding.RuleId)];

        Assert.Equal(["keyword", "pattern", "label"], ruleIds);
    }

    [Fact]
    public void Create_RegexTimeout_IsPassedToPatternDetectors()
    {
        var set = CustomRuleDetectors.Create([DetectionTestData.Pattern("(a+)+$", isRegex: true)], TimeSpan.FromMilliseconds(1));
        var detector = Assert.IsType<PatternDetector>(Assert.Single(set.Detectors));

        Assert.Empty(detector.Detect(DetectionTestData.Segment(new string('a', 60) + "!")));
        Assert.Equal(1, detector.TimedOutSegments);
    }

    [Fact]
    public void Create_NoRules_ReturnsEmptySet()
    {
        var set = CustomRuleDetectors.Create([]);

        Assert.Empty(set.Detectors);
        Assert.Empty(set.Invalid);
    }

    [Fact]
    public void Create_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CustomRuleDetectors.Create(null!));
    }
}
