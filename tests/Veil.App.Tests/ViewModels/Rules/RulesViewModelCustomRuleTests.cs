using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RulesViewModelCustomRuleTests
{
    private static RulesHarness WithThreeRules() => new(RulesHarness.DefaultWith(
        RulesHarness.Keyword("c1", "Tên KH", "A", "B"),
        RulesHarness.Pattern("c2", "Mã KH", "KH-####"),
        RulesHarness.Column("c3", "Cột địa chỉ", "Địa chỉ")));

    [Fact]
    public void Rows_FollowTheOrderOfTheProfile()
    {
        RulesHarness harness = WithThreeRules();

        Assert.Equal(["c1", "c2", "c3"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.True(harness.ViewModel.HasCustomRules);
        Assert.False(harness.ViewModel.HasNoCustomRules);
    }

    [Fact]
    public async Task Toggle_SavesAtOnce_AndKeepsTheRestOfTheRuleAsync()
    {
        RulesHarness harness = WithThreeRules();

        harness.CustomRow("c2").IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        var stored = Assert.IsType<PatternRule>(harness.StoredRule("c2"));
        Assert.False(stored.Enabled);
        Assert.Equal("KH-####", stored.Pattern);
        Assert.Equal(1, harness.Profiles.UpdateCount);
    }

    [Fact]
    public async Task Toggle_SaveFails_GoesBackAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;
        CustomRuleRowViewModel row = harness.CustomRow("c1");

        row.IsEnabled = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.True(row.IsEnabled);
        Assert.Equal(1, harness.Profiles.UpdateCount);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
    }

    [Fact]
    public async Task Delete_RemovesAtOnceWithoutAsking_AndOffersUndoAsync()
    {
        RulesHarness harness = WithThreeRules();

        await harness.CustomRow("c2").DeleteCommand.ExecuteAsync(null);

        Assert.Empty(harness.Dialogs.Questions);
        Assert.Equal(["c1", "c3"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.Equal(RulesNoticeKind.RuleDeleted, harness.ViewModel.NoticeKind);
        Assert.Contains("Mã KH", harness.ViewModel.NoticeText, StringComparison.Ordinal);
        Assert.True(harness.ViewModel.CanUndoNotice);
    }

    [Theory]
    [InlineData("c1")]
    [InlineData("c2")]
    [InlineData("c3")]
    public async Task Undo_PutsTheRuleBackWhereItWasAsync(string id)
    {
        RulesHarness harness = WithThreeRules();
        Rule original = harness.StoredRule(id);

        await harness.CustomRow(id).DeleteCommand.ExecuteAsync(null);
        await harness.ViewModel.UndoNoticeCommand.ExecuteAsync(null);

        Assert.Equal(["c1", "c2", "c3"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.Equal(original, harness.StoredRule(id));
        Assert.False(harness.ViewModel.HasNotice);
        Assert.False(harness.ViewModel.CanUndoNotice);
    }

    [Fact]
    public async Task Undo_Twice_DoesNotAddTheRuleTwiceAsync()
    {
        RulesHarness harness = WithThreeRules();
        await harness.CustomRow("c1").DeleteCommand.ExecuteAsync(null);

        await harness.ViewModel.UndoNoticeCommand.ExecuteAsync(null);
        await harness.ViewModel.UndoNoticeCommand.ExecuteAsync(null);

        Assert.Equal(["c1", "c2", "c3"], harness.Stored.Rules.Skip(FindingKinds.BuiltInOrder.Count).Select(rule => rule.Id));
    }

    [Fact]
    public async Task Delete_SaveFails_KeepsTheRowAndShowsErrorAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;

        await harness.CustomRow("c1").DeleteCommand.ExecuteAsync(null);

        Assert.Equal(3, harness.ViewModel.CustomRules.Count);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.False(harness.ViewModel.CanUndoNotice);
    }

    [Fact]
    public async Task Dismiss_HidesTheNoticeAndForgetsTheUndoAsync()
    {
        RulesHarness harness = WithThreeRules();
        await harness.CustomRow("c1").DeleteCommand.ExecuteAsync(null);

        harness.ViewModel.DismissNoticeCommand.Execute(null);
        await harness.ViewModel.UndoNoticeCommand.ExecuteAsync(null);

        Assert.False(harness.ViewModel.HasNotice);
        Assert.Equal(["c2", "c3"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
    }

    [Fact]
    public async Task SelectingAnotherProfile_DropsTheUndoOfTheOldOneAsync()
    {
        RulesHarness harness = WithThreeRules();
        await harness.CustomRow("c1").DeleteCommand.ExecuteAsync(null);

        harness.Profiles.Raise(DefaultProfile.Create("Khác"), Veil.App.Services.ProfileChangeReason.Selected);

        Assert.False(harness.ViewModel.HasNotice);
        Assert.False(harness.ViewModel.CanUndoNotice);
    }

    [Fact]
    public async Task Duplicate_AppendsACopyWithANewIdAndAFreeNameAsync()
    {
        RulesHarness harness = WithThreeRules();

        await harness.CustomRow("c1").DuplicateCommand.ExecuteAsync(null);
        await harness.CustomRow("c1").DuplicateCommand.ExecuteAsync(null);

        List<CustomRuleRowViewModel> rows = [.. harness.ViewModel.CustomRules];
        Assert.Equal(5, rows.Count);
        Assert.Equal("Tên KH (bản sao)", rows[3].Name);
        Assert.Equal("Tên KH (bản sao 2)", rows[4].Name);
        Assert.Equal(5, rows.Select(row => row.RuleId).Distinct().Count());
        Assert.StartsWith(RuleIds.CustomPrefix, rows[3].RuleId, StringComparison.Ordinal);
        Assert.Equal(["A", "B"], ((KeywordRule)rows[3].Rule).Values);
        Assert.Equal(harness.StoredRule("c1").Redaction, rows[3].Rule.Redaction);
    }

    [Fact]
    public async Task Duplicate_NameIsComparedWithoutCaseAsync()
    {
        var harness = new RulesHarness(RulesHarness.DefaultWith(
            RulesHarness.Keyword("c1", "Tên KH", "A"),
            RulesHarness.Keyword("c2", "TÊN KH (BẢN SAO)", "A")));

        await harness.CustomRow("c1").DuplicateCommand.ExecuteAsync(null);

        Assert.Equal("Tên KH (bản sao 2)", harness.ViewModel.CustomRules[2].Name);
    }

    [Fact]
    public async Task AddRule_ShowsTheFormAndAppendsWhatTheUserAcceptsAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Dialogs.OnShow = content =>
        {
            var editor = Assert.IsType<RuleEditorViewModel>(content);
            Assert.False(editor.IsEditing);
            Assert.Equal(Strings.Rules_Editor_Add_Title, editor.Title);
            editor.Name = "Công ty đối tác";
            editor.KeywordsText = "Minh Phát\nHưng Thịnh";
            editor.AcceptCommand.Execute(null);
        };

        await harness.ViewModel.AddCustomRuleCommand.ExecuteAsync(null);

        Assert.Equal(4, harness.ViewModel.CustomRules.Count);
        var added = Assert.IsType<KeywordRule>(harness.Stored.Rules[^1]);
        Assert.Equal("Công ty đối tác", added.Name);
        Assert.Equal(["Minh Phát", "Hưng Thịnh"], added.Values);
        Assert.True(added.Enabled);
        Assert.StartsWith(RuleIds.CustomPrefix, added.Id, StringComparison.Ordinal);
        Assert.Equal(new RedactionOptions(RedactionMethod.Pseudonym, "CONG_TY_DOI_TAC"), added.Redaction);
    }

    [Fact]
    public async Task AddRule_TheFormKnowsTheNamesOfTheOtherCustomRulesAsync()
    {
        RulesHarness harness = WithThreeRules();
        string? error = null;
        harness.Dialogs.OnShow = content =>
        {
            var editor = (RuleEditorViewModel)content;
            editor.Name = "mã kh";
            error = editor.NameError;
            editor.Cancel();
        };

        await harness.ViewModel.AddCustomRuleCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Rules_Editor_NameTaken_Text, error);
    }

    [Fact]
    public async Task AddRule_Cancelled_SavesNothingAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Dialogs.OnShow = content => content.Cancel();

        await harness.ViewModel.AddCustomRuleCommand.ExecuteAsync(null);

        Assert.Equal(0, harness.Profiles.UpdateCount);
        Assert.Equal(3, harness.ViewModel.CustomRules.Count);
    }

    [Fact]
    public async Task AddRule_SaveFails_ShowsErrorAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Profiles.UpdateError = ProfileErrorCode.WriteFailed;
        harness.Dialogs.OnShow = content =>
        {
            var editor = (RuleEditorViewModel)content;
            editor.Name = "Mới";
            editor.KeywordsText = "A";
            editor.AcceptCommand.Execute(null);
        };

        await harness.ViewModel.AddCustomRuleCommand.ExecuteAsync(null);

        Assert.Equal(3, harness.ViewModel.CustomRules.Count);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
    }

    [Fact]
    public async Task EditRule_ReplacesTheRuleInPlace_AndKeepsItsPositionAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Dialogs.OnShow = content =>
        {
            var editor = (RuleEditorViewModel)content;
            Assert.True(editor.IsEditing);
            Assert.Equal(Strings.Rules_Editor_Edit_Title, editor.Title);
            Assert.Equal("Mã KH", editor.Name);
            editor.PatternText = "KH-#####";
            editor.AcceptCommand.Execute(null);
        };

        await harness.CustomRow("c2").EditCommand.ExecuteAsync(null);

        Assert.Equal(["c1", "c2", "c3"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.Equal("KH-#####", ((PatternRule)harness.StoredRule("c2")).Pattern);
        Assert.Equal("KH-#####", harness.CustomRow("c2").Condition);
    }

    [Fact]
    public async Task EditRule_KeepsTheSwitchAsItIsStoredNowAsync()
    {
        RulesHarness harness = WithThreeRules();
        harness.Dialogs.OnShow = content =>
        {
            var editor = (RuleEditorViewModel)content;

            // The user switches the rule off in the table while the form is open.
            harness.CustomRow("c1").IsEnabled = false;
            editor.KeywordsText = "A\nB\nC";
            editor.AcceptCommand.Execute(null);
        };

        await harness.CustomRow("c1").EditCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();

        var stored = Assert.IsType<KeywordRule>(harness.StoredRule("c1"));
        Assert.False(stored.Enabled);
        Assert.Equal(["A", "B", "C"], stored.Values);
    }

    [Fact]
    public async Task EditRule_NamesExcludeTheRuleItselfAsync()
    {
        RulesHarness harness = WithThreeRules();
        string? nameError = "unset";
        harness.Dialogs.OnShow = content =>
        {
            var editor = (RuleEditorViewModel)content;
            editor.Name = "TÊN KH";
            nameError = editor.NameError;
            editor.Cancel();
        };

        await harness.CustomRow("c1").EditCommand.ExecuteAsync(null);

        Assert.Null(nameError);
    }
}
