using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class ProfileSummaryFormatterTests
{
    [Fact]
    public void Format_DefaultProfile_GroupsKindsByMethod()
    {
        var summary = ProfileSummaryFormatter.Format(DefaultProfile.Create("Mặc định"));

        Assert.Equal("SĐT, email → mã giả · CCCD, CMND → che toàn bộ", summary);
    }

    [Fact]
    public void Format_DisabledRules_AreLeftOut()
    {
        var rules = DefaultProfile.Create("x").Rules.Select(rule => rule is BuiltInRule { Kind: FindingKind.LegacyId } ? rule with { Enabled = false } : rule);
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
        var profile = new Profile("x", [.. DefaultProfile.Create("x").Rules, .. custom], []);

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
        var rules = DefaultProfile.Create("x").Rules.Select(rule => rule with { Enabled = false });

        Assert.Equal("Chưa bật quy tắc nào", ProfileSummaryFormatter.Format(new Profile("x", [.. rules], [])));
    }
}
