using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class ProfileSummaryFormatterTests
{
    internal const string DefaultSummary =
        "SĐT, email, STK, số thẻ, IP, MAC → mã giả · CCCD, CMND, hộ chiếu, GPLX, MST, BHXH, BHYT, ngày sinh, biển số → che toàn bộ · bí mật → thay bằng nhãn";

    internal static readonly string[] DefaultLines =
        ["SĐT", "Email", "CCCD/CMND", "Hộ chiếu", "GPLX", "MST", "BHXH", "BHYT", "STK", "Số thẻ", "Ngày sinh", "Biển số", "IP", "MAC", "Bí mật"];

    internal static readonly string[] DefaultMethods =
        ["Mã giả", "Mã giả", "Che toàn bộ", "Che toàn bộ", "Che toàn bộ", "Che toàn bộ", "Che toàn bộ", "Che toàn bộ", "Mã giả", "Mã giả", "Che toàn bộ", "Che toàn bộ", "Mã giả", "Mã giả", "Thay bằng nhãn"];

    // The four kinds of v0.1.0: enough to test grouping and merging without the long default list.
    private static Rule[] ClassicRules() =>
    [
        .. DefaultProfile.Create("x").Rules.Where(rule => rule is BuiltInRule
        {
            Kind: FindingKind.Phone or FindingKind.Email or FindingKind.CitizenId or FindingKind.LegacyId,
        }),
    ];

    [Fact]
    public void Format_DefaultProfile_GroupsKindsByMethod()
    {
        var summary = ProfileSummaryFormatter.Format(DefaultProfile.Create("Mặc định"));

        Assert.Equal(DefaultSummary, summary);
    }

    [Fact]
    public void Format_DisabledRules_AreLeftOut()
    {
        var rules = ClassicRules().Select(rule => rule is BuiltInRule { Kind: FindingKind.LegacyId } ? rule with { Enabled = false } : rule);
        var profile = new Profile("x", [.. rules], []);

        Assert.Equal("SĐT, email → mã giả · CCCD → che toàn bộ", ProfileSummaryFormatter.Format(profile));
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

        Assert.Equal("SĐT, email → mã giả · CCCD, CMND → che toàn bộ · 2 quy tắc riêng", ProfileSummaryFormatter.Format(profile));
    }

    [Fact]
    public void Format_MethodsAreGroupedInOrderOfFirstRule()
    {
        Rule[] rules =
        [
            new BuiltInRule("builtin.email", "Email", true, new RedactionOptions(RedactionMethod.Remove), FindingKind.Email),
            new BuiltInRule("builtin.phone", "Phone", true, new RedactionOptions(RedactionMethod.MaskPartial), FindingKind.Phone),
            new BuiltInRule("builtin.citizen-id", "CitizenId", true, new RedactionOptions(RedactionMethod.Remove), FindingKind.CitizenId),
            new BuiltInRule("builtin.legacy-id", "LegacyId", true, new RedactionOptions(RedactionMethod.Fake), FindingKind.LegacyId),
        ];

        Assert.Equal(
            "email, CCCD → xóa · SĐT → che một phần · CMND → dữ liệu giả",
            ProfileSummaryFormatter.Format(new Profile("x", rules, [])));
    }

    [Fact]
    public void Format_NoEnabledRule_SaysSo()
    {
        var rules = ClassicRules().Select(rule => rule with { Enabled = false });

        Assert.Equal("Chưa bật quy tắc nào", ProfileSummaryFormatter.Format(new Profile("x", [.. rules], [])));
    }

    [Fact]
    public void Describe_DefaultProfile_MergesTheIdsIntoOneLine()
    {
        ProfileCardInfo card = ProfileSummaryFormatter.Describe(DefaultProfile.Create("Mặc định"));

        Assert.Equal(DefaultLines, card.Kinds.Select(line => line.Kind.Text));
        Assert.Equal(DefaultMethods, card.Kinds.Select(line => line.MethodText));
        Assert.Equal(FindingKinds.BuiltInOrder.Where(kind => kind != FindingKind.LegacyId), card.Kinds.Select(line => line.Kind.Kind));
        Assert.Equal(0, card.CustomRuleCount);
    }

    [Fact]
    public void Describe_IdsWithDifferentMethods_AreSeparateLines()
    {
        Rule[] rules =
        [
            new BuiltInRule("builtin.citizen-id", "CitizenId", true, new RedactionOptions(RedactionMethod.MaskAll), FindingKind.CitizenId),
            new BuiltInRule("builtin.legacy-id", "LegacyId", true, new RedactionOptions(RedactionMethod.Remove), FindingKind.LegacyId),
        ];

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", rules, []));

        Assert.Equal(["CCCD", "CMND"], card.Kinds.Select(line => line.Kind.Text));
        Assert.Equal(["Che toàn bộ", "Xóa"], card.Kinds.Select(line => line.MethodText));
    }

    [Fact]
    public void Describe_OneIdEnabled_KeepsItsOwnName()
    {
        var rules = ClassicRules().Select(rule => rule is BuiltInRule { Kind: FindingKind.LegacyId } ? rule with { Enabled = false } : rule);

        ProfileCardInfo card = ProfileSummaryFormatter.Describe(new Profile("x", [.. rules], []));

        Assert.Equal(["SĐT", "Email", "CCCD"], card.Kinds.Select(line => line.Kind.Text));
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

        Assert.Equal(["SĐT", "CCCD/CMND"], card.Kinds.Select(line => line.Kind.Text));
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
