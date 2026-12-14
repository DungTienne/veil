using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RulesViewModelBuiltInTests
{
    [Fact]
    public void Rows_ShowTitleCaptionChipAndCurrentMethod()
    {
        var harness = new RulesHarness();

        BuiltInRuleRowViewModel phone = harness.BuiltInRow(FindingKind.Phone);
        BuiltInRuleRowViewModel citizen = harness.BuiltInRow(FindingKind.CitizenId);

        Assert.Equal("Số điện thoại", phone.Title);
        Assert.StartsWith("Di động 03/05/07/08/09", phone.Caption, StringComparison.Ordinal);
        Assert.Equal("SĐT", phone.Chip.Text);
        Assert.Equal("phone", phone.Chip.IconName);
        Assert.True(phone.IsEnabled);
        Assert.Equal("Mã giả nhất quán [SĐT_001]", phone.SelectedMethod!.Text);
        Assert.Equal("Che toàn bộ ************", citizen.SelectedMethod!.Text);
    }

    [Fact]
    public void Methods_AreTheSixMethodsWithExamples()
    {
        var harness = new RulesHarness();

        IReadOnlyList<RedactionMethodOption> methods = harness.BuiltInRow(FindingKind.Email).Methods;

        Assert.Equal(
            [RedactionMethod.Remove, RedactionMethod.MaskAll, RedactionMethod.MaskPartial, RedactionMethod.Label, RedactionMethod.Pseudonym, RedactionMethod.Fake],
            methods.Select(method => method.Method));
        Assert.Equal("Xóa nội dung", methods[0].Text);
        Assert.Equal("Thay bằng nhãn [EMAIL]", methods[3].Text);
        Assert.Equal("Mã giả nhất quán [EMAIL_001]", methods[4].Text);
        Assert.All(methods, method => Assert.Equal(method.Text, method.ToString()));
    }

    [Fact]
    public async Task Toggle_SavesAtOnceAsync()
    {
        var harness = new RulesHarness();

        harness.BuiltInRow(FindingKind.Email).IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.False(((BuiltInRule)harness.StoredRule("builtin.email")).Enabled);
        Assert.True(((BuiltInRule)harness.StoredRule("builtin.phone")).Enabled);
        Assert.Equal(1, harness.Profiles.UpdateCount);
        Assert.False(harness.ViewModel.HasNotice);
    }

    [Fact]
    public async Task ChangeMethod_SavesAtOnceAndKeepsTheLabelAsync()
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel phone = harness.BuiltInRow(FindingKind.Phone);

        phone.SelectedMethod = phone.Methods.Single(method => method.Method == RedactionMethod.MaskPartial);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(new RedactionOptions(RedactionMethod.MaskPartial, "SĐT"), harness.StoredRule("builtin.phone").Redaction);
        Assert.Same(phone, harness.BuiltInRow(FindingKind.Phone));
        Assert.Equal(RedactionMethod.MaskPartial, phone.SelectedMethod!.Method);
    }

    [Theory]
    [InlineData(RedactionMethod.Label, "CCCD")]
    [InlineData(RedactionMethod.Pseudonym, "CCCD")]
    [InlineData(RedactionMethod.Remove, null)]
    public async Task ChangeMethod_LabelMethodsGetTheDefaultLabelWhenTheRuleHasNoneAsync(RedactionMethod method, string? expectedLabel)
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel citizen = harness.BuiltInRow(FindingKind.CitizenId);

        citizen.SelectedMethod = citizen.Methods.Single(option => option.Method == method);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(new RedactionOptions(method, expectedLabel), harness.StoredRule("builtin.citizen-id").Redaction);
    }

    [Fact]
    public async Task ChangeMethod_AfterLabelWasAdded_ExamplesFollowTheStoredLabelAsync()
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel citizen = harness.BuiltInRow(FindingKind.CitizenId);
        citizen.SelectedMethod = citizen.Methods.Single(option => option.Method == RedactionMethod.Pseudonym);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal("Mã giả nhất quán [CCCD_001]", citizen.SelectedMethod!.Text);
    }

    [Fact]
    public async Task Toggle_SaveFails_GoesBackWithoutSavingAgainAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;
        BuiltInRuleRowViewModel phone = harness.BuiltInRow(FindingKind.Phone);

        phone.IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.True(phone.IsEnabled);
        Assert.Equal(1, harness.Profiles.UpdateCount);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.WriteFailed), harness.ViewModel.NoticeText);
        Assert.True(harness.ViewModel.IsErrorNotice);
        Assert.True(((BuiltInRule)harness.StoredRule("builtin.phone")).Enabled);
    }

    [Fact]
    public async Task ChangeMethod_SaveFails_GoesBackWithoutSavingAgainAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;
        BuiltInRuleRowViewModel phone = harness.BuiltInRow(FindingKind.Phone);

        phone.SelectedMethod = phone.Methods.Single(option => option.Method == RedactionMethod.Remove);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(RedactionMethod.Pseudonym, phone.SelectedMethod!.Method);
        Assert.Equal(1, harness.Profiles.UpdateCount);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
    }

    [Fact]
    public async Task Toggle_SaveThrows_GoesBackAndShowsErrorAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.UpdateException = new IOException("disk");
        BuiltInRuleRowViewModel phone = harness.BuiltInRow(FindingKind.Phone);

        phone.IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.True(phone.IsEnabled);
        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.WriteFailed), harness.ViewModel.NoticeText);
    }

    [Fact]
    public async Task Update_ChangesTheStoredRule_NotTheRowSnapshotAsync()
    {
        // The profile was edited elsewhere between the click and the save: the other edit must survive.
        var harness = new RulesHarness(RulesHarness.DefaultWith(RulesHarness.Keyword("c1", "Tên KH", "A")));

        harness.BuiltInRow(FindingKind.Phone).IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.Contains(harness.Stored.Rules, rule => rule.Id == "c1");
    }

    [Fact]
    public void ChangeFromOutside_DoesNotSave()
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel email = harness.BuiltInRow(FindingKind.Email);
        Profile edited = harness.Stored with
        {
            Rules = [.. harness.Stored.Rules.Select(rule => rule.Id == "builtin.email" ? rule with { Enabled = false } : rule)],
        };

        harness.Profiles.Raise(edited, Veil.App.Services.ProfileChangeReason.Edited);

        Assert.False(email.IsEnabled);
        Assert.Equal(0, harness.Profiles.UpdateCount);
    }
}
