using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class BuiltInRuleUpgradeTests
{
    private static readonly RedactionOptions _mask = new(RedactionMethod.MaskAll);

    private static BuiltInRule Rule(FindingKind kind, bool enabled = true) =>
        new($"builtin.old-{kind}", kind.ToString(), enabled, new RedactionOptions(RedactionMethod.Remove), kind);

    private static KeywordRule Custom(string id) => new(id, id, true, _mask, ["x"], false, true);

    private static Profile Version010() => new(
        "Old",
        [
            Rule(FindingKind.Phone),
            Rule(FindingKind.Email),
            Rule(FindingKind.CitizenId),
            Rule(FindingKind.LegacyId),
            Custom("custom.one"),
        ],
        [new AllowlistEntry("1900 1234")]);

    [Fact]
    public void AddMissing_ProfileFromVersion010_AddsTwelveEnabledRulesAfterTheBuiltInOnes()
    {
        var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(Version010());

        Assert.Equal(12, added);
        Assert.Equal(17, upgraded.Rules.Count);
        Assert.Equal(
            FindingKinds.BuiltInOrder,
            upgraded.Rules.OfType<BuiltInRule>().Select(rule => rule.Kind));

        // The custom rule stays where it was: after the built-in rules, now at the very end.
        Assert.Equal("custom.one", upgraded.Rules[^1].Id);
        Assert.All(upgraded.Rules.OfType<BuiltInRule>(), rule => Assert.True(rule.Enabled));
    }

    [Fact]
    public void AddMissing_ExistingRules_AreKeptUntouched()
    {
        var original = Version010();

        var (upgraded, _) = BuiltInRuleUpgrade.AddMissing(original);

        for (int i = 0; i < 4; i++)
        {
            Assert.Same(original.Rules[i], upgraded.Rules[i]);
        }

        Assert.Same(original.Rules[4], upgraded.Rules[^1]);
        Assert.Equal(original.Name, upgraded.Name);
        Assert.Same(original.Allowlist, upgraded.Allowlist);
    }

    [Fact]
    public void AddMissing_NewRules_UseTheDefaultRuleOfTheirKind()
    {
        var (upgraded, _) = BuiltInRuleUpgrade.AddMissing(Version010());

        var secret = Assert.Single(upgraded.Rules.OfType<BuiltInRule>(), rule => rule.Kind == FindingKind.Secret);
        Assert.Equal(DefaultProfile.CreateBuiltInRule(FindingKind.Secret), secret);
    }

    [Fact]
    public void AddMissing_DisabledBuiltInRule_CountsAsPresentAndStaysDisabled()
    {
        var profile = new Profile("P", [Rule(FindingKind.Phone, enabled: false), Custom("c")], []);

        var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(profile);

        Assert.Equal(15, added);
        var phone = Assert.Single(upgraded.Rules.OfType<BuiltInRule>(), rule => rule.Kind == FindingKind.Phone);
        Assert.False(phone.Enabled);
    }

    [Fact]
    public void AddMissing_NoBuiltInRuleAtAll_InsertsThemAtTheStart()
    {
        var profile = new Profile("P", [Custom("a"), Custom("b")], []);

        var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(profile);

        Assert.Equal(16, added);
        Assert.Equal(18, upgraded.Rules.Count);
        Assert.IsType<BuiltInRule>(upgraded.Rules[0]);
        Assert.Equal("a", upgraded.Rules[16].Id);
        Assert.Equal("b", upgraded.Rules[17].Id);
    }

    [Fact]
    public void AddMissing_BuiltInRulesInterleavedWithCustomOnes_InsertsAfterTheLastBuiltIn()
    {
        var profile = new Profile("P", [Rule(FindingKind.Phone), Custom("a"), Rule(FindingKind.Email), Custom("b")], []);

        var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(profile);

        Assert.Equal(14, added);
        Assert.Equal("a", upgraded.Rules[1].Id);
        Assert.Equal(FindingKind.Email, Assert.IsType<BuiltInRule>(upgraded.Rules[2]).Kind);
        Assert.Equal(FindingKind.CitizenId, Assert.IsType<BuiltInRule>(upgraded.Rules[3]).Kind);
        Assert.Equal("b", upgraded.Rules[^1].Id);
    }

    [Fact]
    public void AddMissing_ProfileWithEveryKind_ReturnsTheSameInstance()
    {
        var profile = DefaultProfile.Create("Full");

        var (upgraded, added) = BuiltInRuleUpgrade.AddMissing(profile);

        Assert.Equal(0, added);
        Assert.Same(profile, upgraded);
    }

    [Fact]
    public void AddMissing_UpgradedProfile_NeedsNoFurtherUpgrade()
    {
        var (once, _) = BuiltInRuleUpgrade.AddMissing(Version010());

        var (_, addedAgain) = BuiltInRuleUpgrade.AddMissing(once);

        Assert.Equal(0, addedAgain);
    }

    [Fact]
    public void AddMissing_NullProfile_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BuiltInRuleUpgrade.AddMissing(null!));
    }
}
