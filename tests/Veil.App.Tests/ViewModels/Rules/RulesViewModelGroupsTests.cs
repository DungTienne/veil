using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

/// <summary>The built-in kinds in four sections, with a title and a caption each.</summary>
public sealed class RulesViewModelGroupsTests
{
    public static TheoryData<FindingKind> BuiltInKinds => [.. FindingKinds.BuiltInOrder];

    [Fact]
    public void Groups_SixteenRowsInFourSectionsInDisplayOrder()
    {
        var harness = new RulesHarness();

        IReadOnlyList<BuiltInRuleGroupViewModel> groups = harness.ViewModel.BuiltInGroups;

        Assert.Equal(["Liên hệ", "Giấy tờ tùy thân", "Tài chính", "Khác"], groups.Select(group => group.Title));
        Assert.Equal(["2 loại", "7 loại", "2 loại", "5 loại"], groups.Select(group => group.CountText));
        Assert.Equal(
            [FindingCategory.Contact, FindingCategory.Identity, FindingCategory.Finance, FindingCategory.Other],
            groups.Select(group => group.Category));
        Assert.Equal(16, groups.Sum(group => group.Rows.Count));
        Assert.Equal(FindingKinds.BuiltInOrder, groups.SelectMany(group => group.Rows).Select(row => row.Kind));
        Assert.All(groups, group => Assert.All(group.Rows, row => Assert.Equal(group.Category, FindingKinds.CategoryOf(row.Kind))));
    }

    [Fact]
    public void Groups_SectionsHoldTheSameRowsAsTheFlatList()
    {
        var harness = new RulesHarness();

        Assert.Equal(harness.ViewModel.BuiltInRules, harness.ViewModel.BuiltInGroups.SelectMany(group => group.Rows));
    }

    [Fact]
    public void Groups_ProfileOfVersion010WithoutTheNewKinds_ShowsOnlyThePresentSections()
    {
        Profile old = OldProfileData.Version010("Cũ");
        var harness = new RulesHarness(old);

        Assert.Equal(["Liên hệ", "Giấy tờ tùy thân"], harness.ViewModel.BuiltInGroups.Select(group => group.Title));
        Assert.Equal(["2 loại", "2 loại"], harness.ViewModel.BuiltInGroups.Select(group => group.CountText));
    }

    [Theory]
    [MemberData(nameof(BuiltInKinds))]
    public void Rows_EveryBuiltInKind_HasATitleACaptionAndExamplesForAllMethods(FindingKind kind)
    {
        var harness = new RulesHarness();

        BuiltInRuleRowViewModel row = harness.BuiltInRow(kind);

        Assert.False(string.IsNullOrWhiteSpace(row.Title));
        Assert.False(string.IsNullOrWhiteSpace(row.Caption));
        Assert.NotEqual("Quy tắc riêng", row.Title);
        Assert.Equal(6, row.Methods.Count);
        Assert.Contains("*", row.Methods.Single(method => method.Method == RedactionMethod.MaskAll).Text, StringComparison.Ordinal);
        Assert.Contains("*", row.Methods.Single(method => method.Method == RedactionMethod.MaskPartial).Text, StringComparison.Ordinal);
        Assert.Contains("[", row.Methods.Single(method => method.Method == RedactionMethod.Label).Text, StringComparison.Ordinal);
        Assert.Contains("_001]", row.Methods.Single(method => method.Method == RedactionMethod.Pseudonym).Text, StringComparison.Ordinal);
        Assert.NotEqual("Dữ liệu giả", row.Methods.Single(method => method.Method == RedactionMethod.Fake).Text);
        Assert.True(row.IsEnabled);
    }

    [Fact]
    public void Rows_TitlesAreDifferent()
    {
        var harness = new RulesHarness();

        string[] titles = [.. harness.ViewModel.BuiltInRules.Select(row => row.Title)];

        Assert.Equal(titles.Length, titles.Distinct().Count());
    }

    [Fact]
    public void Rows_KeywordKinds_SayTheyNeedAKeyword()
    {
        var harness = new RulesHarness();

        Assert.Contains("từ khóa", harness.BuiltInRow(FindingKind.BankAccount).Caption, StringComparison.Ordinal);
        Assert.Contains("từ khóa", harness.BuiltInRow(FindingKind.SocialInsurance).Caption, StringComparison.Ordinal);
        Assert.Contains("từ khóa", harness.BuiltInRow(FindingKind.DriverLicense).Caption, StringComparison.Ordinal);
        Assert.Contains("từ khóa", harness.BuiltInRow(FindingKind.DateOfBirth).Caption, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FindingKind.BankAccount, "Mã giả nhất quán [STK_001]")]
    [InlineData(FindingKind.PaymentCard, "Mã giả nhất quán [THẺ_001]")]
    [InlineData(FindingKind.IpAddress, "Mã giả nhất quán [IP_001]")]
    [InlineData(FindingKind.MacAddress, "Mã giả nhất quán [MAC_001]")]
    [InlineData(FindingKind.Secret, "Thay bằng nhãn [BÍ_MẬT]")]
    [InlineData(FindingKind.TaxCode, "Che toàn bộ **********")]
    [InlineData(FindingKind.DateOfBirth, "Che toàn bộ **/**/****")]
    public void Rows_ShowTheDefaultMethodOfTheNewKinds(FindingKind kind, string expected)
    {
        var harness = new RulesHarness();

        Assert.Equal(expected, harness.BuiltInRow(kind).SelectedMethod!.Text);
    }

    [Fact]
    public async Task Toggle_ANewKind_SavesAtOnceAsync()
    {
        var harness = new RulesHarness();

        harness.BuiltInRow(FindingKind.Secret).IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.False(((BuiltInRule)harness.StoredRule("builtin.secret")).Enabled);
        Assert.Equal(1, harness.Profiles.UpdateCount);
    }

    [Fact]
    public async Task ChangeMethod_ANewKind_SavesAtOnceAndKeepsTheRowAsync()
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel card = harness.BuiltInRow(FindingKind.PaymentCard);

        card.SelectedMethod = card.Methods.Single(method => method.Method == RedactionMethod.MaskPartial);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(RedactionMethod.MaskPartial, harness.StoredRule("builtin.payment-card").Redaction.Method);
        Assert.Same(card, harness.BuiltInRow(FindingKind.PaymentCard));
        Assert.Equal("Che một phần **** **** **** 1234", card.SelectedMethod!.Text);
    }

    [Fact]
    public async Task Edit_KeepsTheSectionsAndTheirRowsAsync()
    {
        var harness = new RulesHarness();
        BuiltInRuleGroupViewModel finance = harness.ViewModel.BuiltInGroups[2];

        harness.BuiltInRow(FindingKind.BankAccount).IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.Same(finance, harness.ViewModel.BuiltInGroups[2]);
    }
}
