using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Redaction;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class EditBuilderTests
{
    private static Finding Phone(string value = "0912345678", string? ruleId = "builtin.phone", int line = 3, int start = 5) =>
        new(new TextLocation("text", line), start, value.Length, FindingKind.Phone, value, Confidence.High, ruleId);

    [Fact]
    public void Build_Finding_UsesTheRedactionOfItsRule()
    {
        var builder = new EditBuilder(PipelineTestData.Default());
        var map = new PseudonymMap(new Random(1));

        TextEdit edit = builder.Build(Phone(), map);

        Assert.Equal(new TextEdit(new TextLocation("text", 3), 5, 10, "[SĐT_001]"), edit);
    }

    [Theory]
    [InlineData(RedactionMethod.Remove, "")]
    [InlineData(RedactionMethod.MaskAll, "**********")]
    [InlineData(RedactionMethod.MaskPartial, "091****678")]
    [InlineData(RedactionMethod.Label, "[TEL]")]
    [InlineData(RedactionMethod.Pseudonym, "[TEL_001]")]
    public void Build_EachMethod_ReplacesAccordingToTheRule(RedactionMethod method, string expected)
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, method, "TEL"));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(new Random(1)));

        Assert.Equal(expected, edit.Replacement);
    }

    [Fact]
    public void Build_FakeMethod_ReplacesWithAnotherValueOfTheSameLength()
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.Fake));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(new Random(1)));

        Assert.NotEqual("0912345678", edit.Replacement);
        Assert.Equal(10, edit.Replacement.Length);
    }

    [Fact]
    public void Build_RulesWithDifferentMethods_AreMappedByRuleId()
    {
        var builder = new EditBuilder(PipelineTestData.Default());
        var map = new PseudonymMap(new Random(1));
        var id = new Finding(new TextLocation("text", 0), 0, 12, FindingKind.CitizenId, "001095012345", Confidence.High, "builtin.citizen-id");

        Assert.Equal("************", builder.Build(id, map).Replacement);
        Assert.Equal("[SĐT_001]", builder.Build(Phone(), map).Replacement);
    }

    [Fact]
    public void Build_CalledInOrder_NumbersPseudonymsInThatOrderAndReusesThem()
    {
        var builder = new EditBuilder(PipelineTestData.Default());
        var map = new PseudonymMap(new Random(1));

        string[] replacements =
        [
            builder.Build(Phone("0912345678"), map).Replacement,
            builder.Build(Phone("0987654321"), map).Replacement,
            builder.Build(Phone("+84912345678"), map).Replacement,
        ];

        Assert.Equal(["[SĐT_001]", "[SĐT_002]", "[SĐT_001]"], replacements);
    }

    [Fact]
    public void Build_RuleNotInTheProfile_ThrowsWithoutRevealingTheValue()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        var exception = Assert.Throws<InvalidOperationException>(() => builder.Build(Phone("0912345678", "gone"), new PseudonymMap()));

        Assert.DoesNotContain("0912345678", exception.Message);
        Assert.Contains("gone", exception.Message);
    }

    [Fact]
    public void Build_FindingWithoutRule_ThrowsInvalidOperationException()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        Assert.Throws<InvalidOperationException>(() => builder.Build(Phone(ruleId: null), new PseudonymMap()));
    }

    [Fact]
    public void Build_RuleIdThatRepeats_UsesTheFirstRule()
    {
        var profile = PipelineTestData.OnlyRules(
            PipelineTestData.BuiltIn("same", FindingKind.Phone, RedactionMethod.Remove),
            PipelineTestData.BuiltIn("same", FindingKind.Phone, RedactionMethod.MaskAll));
        var builder = new EditBuilder(profile);

        Assert.Equal(string.Empty, builder.Build(Phone(ruleId: "same"), new PseudonymMap()).Replacement);
    }

    [Theory]
    [InlineData(RedactionMethod.Remove, "")]
    [InlineData(RedactionMethod.MaskAll, "**********")]
    [InlineData(RedactionMethod.MaskPartial, "091****678")]
    [InlineData(RedactionMethod.Label, "[SĐT]")]
    [InlineData(RedactionMethod.Pseudonym, "[SĐT_001]")]
    public void Build_Override_ReplacesTheMethodOfTheRule(RedactionMethod method, string expected)
    {
        // The rule masks everything; the override wins. Label and pseudonym fall back to the default label of the kind.
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.MaskAll));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(new Random(1)), new RedactionOptions(method));

        Assert.Equal(expected, edit.Replacement);
    }

    [Fact]
    public void Build_OverrideFake_ReplacesWithAnotherValueOfTheSameLength()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(new Random(1)), new RedactionOptions(RedactionMethod.Fake));

        Assert.NotEqual("0912345678", edit.Replacement);
        Assert.Equal(10, edit.Replacement.Length);
    }

    [Theory]
    [InlineData(RedactionMethod.Label, "[TEL]")]
    [InlineData(RedactionMethod.Pseudonym, "[TEL_001]")]
    public void Build_OverrideWithoutLabel_UsesTheLabelOfTheRule(RedactionMethod method, string expected)
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.MaskAll, "TEL"));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(), new RedactionOptions(method, "  "));

        Assert.Equal(expected, edit.Replacement);
    }

    [Theory]
    [InlineData(RedactionMethod.Label, "[ẨN]")]
    [InlineData(RedactionMethod.Pseudonym, "[ẨN_001]")]
    public void Build_OverrideWithLabel_UsesItsOwnLabel(RedactionMethod method, string expected)
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.Label, "TEL"));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.Build(Phone(), new PseudonymMap(), new RedactionOptions(method, "ẨN"));

        Assert.Equal(expected, edit.Replacement);
    }

    [Fact]
    public void Build_OverrideForUnknownRule_StillThrows()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        Assert.Throws<InvalidOperationException>(
            () => builder.Build(Phone(ruleId: "gone"), new PseudonymMap(), new RedactionOptions(RedactionMethod.Remove)));
    }

    [Fact]
    public void Build_OverrideUsedRepeatedly_NumbersThePseudonymsOfTheSameLabelTogether()
    {
        var builder = new EditBuilder(PipelineTestData.Default());
        var map = new PseudonymMap();
        var pseudonym = new RedactionOptions(RedactionMethod.Pseudonym);

        string[] replacements =
        [
            builder.Build(Phone("0912345678"), map, pseudonym).Replacement,
            builder.Build(Phone("0987654321"), map).Replacement,
            builder.Build(Phone("+84912345678"), map, pseudonym).Replacement,
        ];

        // The rule of the phone is a pseudonym with the default label too, so both ways share one numbering.
        Assert.Equal(["[SĐT_001]", "[SĐT_002]", "[SĐT_001]"], replacements);
    }

    [Fact]
    public void Constructor_NullProfile_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new EditBuilder(null!));
    }

    [Fact]
    public void Build_NullArguments_Throw()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        Assert.Throws<ArgumentNullException>(() => builder.Build(null!, new PseudonymMap()));
        Assert.Throws<ArgumentNullException>(() => builder.Build(Phone(), null!));
    }

    [Theory]
    [InlineData(RedactionMethod.Remove)]
    [InlineData(RedactionMethod.MaskAll)]
    [InlineData(RedactionMethod.MaskPartial)]
    [InlineData(RedactionMethod.Label)]
    [InlineData(RedactionMethod.Pseudonym)]
    [InlineData(RedactionMethod.Fake)]
    public void BuildPseudonym_EachMethodOfTheRule_GivesAPseudonymWithTheLabelOfTheRule(RedactionMethod method)
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, method, "TEL"));
        var builder = new EditBuilder(profile);

        TextEdit edit = builder.BuildPseudonym(Phone(), new PseudonymMap(new Random(1)));

        Assert.Equal(new TextEdit(new TextLocation("text", 3), 5, 10, "[TEL_001]"), edit);
    }

    [Fact]
    public void BuildPseudonym_RuleWithoutLabel_UsesTheDefaultLabelOfTheKind()
    {
        var profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.MaskAll));

        TextEdit edit = new EditBuilder(profile).BuildPseudonym(Phone(), new PseudonymMap());

        Assert.Equal("[SĐT_001]", edit.Replacement);
    }

    [Fact]
    public void BuildPseudonym_OverrideOfAnotherMethod_OnlyItsLabelCounts()
    {
        var builder = new EditBuilder(PipelineTestData.Default());
        var map = new PseudonymMap();

        string withLabel = builder.BuildPseudonym(Phone("0912345678"), map, new RedactionOptions(RedactionMethod.Remove, "KHÁCH")).Replacement;
        string withoutLabel = builder.BuildPseudonym(Phone("0987654321"), map, new RedactionOptions(RedactionMethod.Fake)).Replacement;

        Assert.Equal(["[KHÁCH_001]", "[SĐT_001]"], [withLabel, withoutLabel]);
    }

    [Fact]
    public void BuildPseudonym_RecordsTheOriginalInTheMap()
    {
        var builder = new EditBuilder(PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.MaskAll)));
        var map = new PseudonymMap();

        string pseudonym = builder.BuildPseudonym(Phone("0912 345 678"), map).Replacement;

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("0912 345 678", entry.Original);
    }

    [Fact]
    public void BuildPseudonym_RuleNotInTheProfile_Throws()
    {
        var builder = new EditBuilder(PipelineTestData.Default());

        Assert.Throws<InvalidOperationException>(() => builder.BuildPseudonym(Phone(ruleId: "missing"), new PseudonymMap()));
    }
}
