using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class ProfileSummaryFormatterTests
{
    internal const string DefaultSummary = "Liên hệ, Tài chính → mã giả · Giấy tờ → che toàn bộ · Khác → nhiều cách";

    internal static readonly string[] DefaultLines = ["Liên hệ (2)", "Giấy tờ (7)", "Tài chính (2)", "Khác (5)"];

    internal static readonly string[] DefaultMethods = ["Mã giả", "Che toàn bộ", "Mã giả", "Nhiều cách"];

    // The four kinds of v0.1.0: enough to test grouping and merging without the long default list.
    private static Rule[] ClassicRules() =>
    [
        .. DefaultProfile.Create("x").Rules.Where(rule => rule is BuiltInRule
        {
            Kind: FindingKind.Phone or FindingKind.Email or FindingKind.CitizenId or FindingKind.LegacyId,
        }),
    ];

    private static BuiltInRule Rule(FindingKind kind, RedactionMethod method, bool enabled = true) =>
        new($"builtin.{kind}", kind.ToString(), enabled, new RedactionOptions(method), kind);

    [Fact]
    public void Format_DefaultProfile_GroupsCategoriesByMethod()
    {
        var summary = ProfileSummaryFormatter.Format(DefaultProfile.Create("Mặc định"));

        Assert.Equal(DefaultSummary, summary);
    }

    [Fact]
    public void Format_CategoryWithOneMethod_ShowsIt()
    {
        var profile = new Profile("x", [.. ClassicRules()], []);

        Assert.Equal("Liên hệ → mã giả · Giấy tờ → che toàn bộ", ProfileSummaryFormatter.Format(profile));
    }

    [Fact]
    public void Format_CategoryWithDifferentMethods_SaysManyWays()
    {
        Rule[] rules =
        [
            Rule(FindingKind.Phone, RedactionMethod.Pseudonym),
            Rule(FindingKind.Email, RedactionMethod.Remove),
        ];

        Assert.Equal("Liên hệ → nhiều cách", ProfileSummaryFormatter.Format(new Profile("x", rules, [])));
    }

    [Fact]
    public void Format_DisabledRules_AreLeftOut()
    {
        // The legacy id is off, so the identity category shows the method of the citizen id alone.
        Rule[] rules =
        [
            Rule(FindingKind.CitizenId, RedactionMethod.MaskAll),
            Rule(FindingKind.LegacyId, RedactionMethod.Remove, enabled: false),
            Rule(FindingKind.Phone, RedactionMethod.Pseudonym),
        ];

        Assert.Equal("Liên hệ → mã giả · Giấy tờ → che toàn bộ", ProfileSummaryFormatter.Format(new Profile("x", rules, [])));
    }

    [Fact]
    public void Format_CustomRules_AreCountedAtTheEnd()
    {
        Rule[] custom =
        [
            PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát"),
            PasteTextTestData.KeywordPseudonymRule("c2", "Dự án", "Orion"),
            PasteTextTestData.KeywordPseudonymRule("c3", "Tắt", "Zeta") with { Enabled = false },
        ];
        var profile = new Profile("x", [.. ClassicRules(), .. custom], []);

        Assert.Equal("Liên hệ → mã giả · Giấy tờ → che toàn bộ · 2 quy tắc riêng", ProfileSummaryFormatter.Format(profile));
    }

    [Fact]
    public void Format_CategoriesWithTheSameText_AreMergedInOrderOfFirstAppearance()
    {
        Rule[] rules =
        [
            Rule(FindingKind.Phone, RedactionMethod.Remove),
            Rule(FindingKind.CitizenId, RedactionMethod.MaskAll),
            Rule(FindingKind.BankAccount, RedactionMethod.Remove),
            Rule(FindingKind.DateOfBirth, RedactionMethod.MaskAll),
            Rule(FindingKind.Secret, RedactionMethod.Label),
        ];

        Assert.Equal(
            "Liên hệ, Tài chính → xóa · Giấy tờ → che toàn bộ · Khác → nhiều cách",
            ProfileSummaryFormatter.Format(new Profile("x", rules, [])));
    }

    [Fact]
    public void Format_ManyWaysInTwoCategories_AreMerged()
    {
        Rule[] rules =
        [
            Rule(FindingKind.Phone, RedactionMethod.Remove),
            Rule(FindingKind.Email, RedactionMethod.Fake),
            Rule(FindingKind.BankAccount, RedactionMethod.Remove),
            Rule(FindingKind.PaymentCard, RedactionMethod.MaskPartial),
        ];

        Assert.Equal("Liên hệ, Tài chính → nhiều cách", ProfileSummaryFormatter.Format(new Profile("x", rules, [])));
    }

    [Fact]
    public void Format_NoEnabledRule_SaysSo()
    {
        var rules = ClassicRules().Select(rule => rule with { Enabled = false });

        Assert.Equal("Chưa bật quy tắc nào", ProfileSummaryFormatter.Format(new Profile("x", [.. rules], [])));
    }

    [Fact]
    public void Describe_DefaultProfile_HasOneLinePerCategory()
    {
        ProfileCardInfo card = ProfileSummaryFormatter.Describe(DefaultProfile.Create("Mặc định"));

        Assert.Equal(DefaultLines, card.Kinds.Select(line => line.Kind.Text));
        Assert.Equal(DefaultMethods, card.Kinds.Select(line => line.MethodText));
        Assert.Equal(
            [FindingCategory.Contact, FindingCategory.Identity, FindingCategory.Finance, FindingCategory.Other],
            card.Kinds.Select(line => line.Kind.Category));
        Assert.Equal(["person", "contact_card", "building_bank", "more_horizontal"], card.Kinds.Select(line => line.Kind.IconName));
        Assert.Equal(0, card.CustomRuleCount);
    }

    [Fact]
    public void Describe_CategoryWithDifferentMethods_SaysManyWays()
    {
        Rule[] rules =
        [
            Rule(FindingKind.CitizenId, RedactionMethod.MaskAll),
            Rule(FindingKind.LegacyId, RedactionMethod.Remove),
        ];

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", rules, []));

        Assert.Equal(["Giấy tờ (2)"], card.Kinds.Select(line => line.Kind.Text));
        Assert.Equal(["Nhiều cách"], card.Kinds.Select(line => line.MethodText));
    }

    [Fact]
    public void Describe_CountsOnlyTheEnabledKindsOfACategory()
    {
        var rules = ClassicRules().Select(rule => rule is BuiltInRule { Kind: FindingKind.LegacyId } ? rule with { Enabled = false } : rule);

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", [.. rules], []));

        Assert.Equal(["Liên hệ (2)", "Giấy tờ (1)"], card.Kinds.Select(line => line.Kind.Text));
    }

    [Fact]
    public void Describe_DisabledAndCustomRules_AreCountedOrLeftOut()
    {
        Rule[] custom =
        [
            PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát"),
            PasteTextTestData.KeywordPseudonymRule("c2", "Tắt", "Zeta") with { Enabled = false },
        ];
        var builtIn = ClassicRules().Select(rule => rule is BuiltInRule { Kind: FindingKind.Email } ? rule with { Enabled = false } : rule);

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", [.. builtIn, .. custom], []));

        Assert.Equal(["Liên hệ (1)", "Giấy tờ (2)"], card.Kinds.Select(line => line.Kind.Text));
        Assert.Equal(1, card.CustomRuleCount);
        Assert.Equal("1 quy tắc riêng", ProfileSummaryFormatter.CustomRulesText(card.CustomRuleCount));
    }

    [Fact]
    public void Describe_NoEnabledRule_HasNoLines()
    {
        var rules = ClassicRules().Select(rule => rule with { Enabled = false });

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", [.. rules], []));

        Assert.Empty(card.Kinds);
        Assert.Equal(0, card.CustomRuleCount);
    }

    [Fact]
    public void Describe_NullProfile_Throws() => Assert.Throws<ArgumentNullException>(() => ProfileSummaryFormatter.Describe(null!));
}
