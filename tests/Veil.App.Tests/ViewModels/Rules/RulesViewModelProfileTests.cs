using Veil.App.Resources;
using Veil.App.Services;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Dialogs;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Rules;

public sealed class RulesViewModelProfileTests
{
    private static Profile Other() => DefaultProfile.Create("Gửi AI") with { Rules = [.. DefaultProfile.Create("x").Rules, RulesHarness.Keyword("c1", "Tên KH", "A")] };

    [Fact]
    public void New_ShowsTheProfileInUse()
    {
        var harness = new RulesHarness(null, Other());

        RulesViewModel viewModel = harness.ViewModel;

        Assert.Equal(Strings.Profile_Default_Name, viewModel.SelectedProfileName);
        Assert.Equal(["Gửi AI", Strings.Profile_Default_Name], viewModel.Profiles);
        Assert.Equal(FindingKinds.BuiltInOrder, viewModel.BuiltInRules.Select(row => row.Kind));
        Assert.Empty(viewModel.CustomRules);
        Assert.True(viewModel.HasNoCustomRules);
        Assert.True(viewModel.IsDefaultProfile);
        Assert.False(viewModel.HasNotice);
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_IsTheSameWorkAsync()
    {
        var harness = new RulesHarness();

        Task first = harness.ViewModel.InitializeAsync();
        Task second = harness.ViewModel.InitializeAsync();

        await first;
        Assert.Same(first, second);
    }

    [Fact]
    public async Task SelectingAnotherProfile_SelectsItAndShowsItsRulesAsync()
    {
        var harness = new RulesHarness(null, Other());

        harness.ViewModel.SelectedProfileName = "Gửi AI";
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(["Gửi AI"], harness.Profiles.Selected);
        Assert.Equal("Gửi AI", harness.ViewModel.SelectedProfileName);
        Assert.Equal(["c1"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.False(harness.ViewModel.IsDefaultProfile);
        Assert.False(harness.ViewModel.RestoreDefaultCommand.CanExecute(null));
    }

    [Fact]
    public async Task SelectingAProfile_Fails_GoesBackAndShowsErrorAsync()
    {
        var harness = new RulesHarness(null, Other());
        harness.Profiles.SelectError = ProfileErrorCode.Corrupted;

        harness.ViewModel.SelectedProfileName = "Gửi AI";
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(Strings.Profile_Default_Name, harness.ViewModel.SelectedProfileName);
        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.Corrupted), harness.ViewModel.NoticeText);
    }

    [Fact]
    public async Task CreateProfile_AsksForANameAndCreatesItAsync()
    {
        var harness = new RulesHarness();
        harness.Dialogs.OnShow = content =>
        {
            var prompt = Assert.IsType<PromptDialogViewModel>(content);
            Assert.Equal(Strings.Rules_CreateProfile_Title, prompt.Title);
            prompt.Text = "  Bộ mới ";
            prompt.AcceptCommand.Execute(null);
        };

        await harness.ViewModel.CreateProfileCommand.ExecuteAsync(null);

        Assert.Equal(["Create:Bộ mới"], harness.Profiles.Operations);
        Assert.Equal("Bộ mới", harness.ViewModel.SelectedProfileName);
        Assert.Contains("Bộ mới", harness.ViewModel.Profiles);
        Assert.False(harness.ViewModel.IsDefaultProfile);
    }

    [Fact]
    public async Task CreateProfile_NameTaken_ShowsTheMessageInTheDialogAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.OperationError = ProfileErrorCode.NameTaken;
        string? shown = null;
        harness.Dialogs.OnShow = content =>
        {
            var prompt = (PromptDialogViewModel)content;
            prompt.Text = "Mặc định";
            prompt.AcceptCommand.Execute(null);
            shown = prompt.ErrorText;
            prompt.Cancel();
        };

        await harness.ViewModel.CreateProfileCommand.ExecuteAsync(null);

        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.NameTaken), shown);
        Assert.False(harness.ViewModel.HasNotice);
    }

    [Fact]
    public async Task RenameProfile_StartsWithTheCurrentNameAndRenamesAsync()
    {
        var harness = new RulesHarness();
        string? initial = null;
        harness.Dialogs.OnShow = content =>
        {
            var prompt = (PromptDialogViewModel)content;
            initial = prompt.Text;
            prompt.Text = "Tên khác";
            prompt.AcceptCommand.Execute(null);
        };

        await harness.ViewModel.RenameProfileCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Profile_Default_Name, initial);
        Assert.Equal(["Rename:Tên khác"], harness.Profiles.Operations);
        Assert.Equal("Tên khác", harness.ViewModel.SelectedProfileName);
        Assert.False(harness.ViewModel.IsDefaultProfile);
    }

    [Fact]
    public async Task DuplicateProfile_CopiesAndShowsTheCopyAsync()
    {
        var harness = new RulesHarness();

        await harness.ViewModel.DuplicateProfileCommand.ExecuteAsync(null);

        Assert.Equal(["Duplicate"], harness.Profiles.Operations);
        Assert.Equal(Strings.Profile_Default_Name + " (bản sao)", harness.ViewModel.SelectedProfileName);
    }

    [Fact]
    public async Task DuplicateProfile_Fails_ShowsErrorAsync()
    {
        var harness = new RulesHarness();
        harness.Profiles.OperationError = ProfileErrorCode.WriteFailed;

        await harness.ViewModel.DuplicateProfileCommand.ExecuteAsync(null);

        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.WriteFailed), harness.ViewModel.NoticeText);
        Assert.Equal(Strings.Profile_Default_Name, harness.ViewModel.SelectedProfileName);
    }

    [Fact]
    public async Task DeleteProfile_AsksFirstAsync()
    {
        var harness = new RulesHarness(null, Other());
        harness.Dialogs.Answer = false;

        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        Assert.Single(harness.Dialogs.Questions);
        Assert.Contains(Strings.Profile_Default_Name, harness.Dialogs.Questions[0].Message, StringComparison.Ordinal);
        Assert.Empty(harness.Profiles.Operations);

        harness.Dialogs.Answer = true;
        await harness.ViewModel.DeleteProfileCommand.ExecuteAsync(null);

        Assert.Equal(["Delete"], harness.Profiles.Operations);
        Assert.Equal("Gửi AI", harness.ViewModel.SelectedProfileName);
        Assert.Equal(["Gửi AI"], harness.ViewModel.Profiles);
    }

    [Fact]
    public async Task ImportProfile_Cancelled_DoesNothingAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileOpenPath = null;

        await harness.ViewModel.ImportProfileCommand.ExecuteAsync(null);

        Assert.Empty(harness.Profiles.Operations);
        Assert.False(harness.ViewModel.HasNotice);
    }

    [Fact]
    public async Task ImportProfile_ShowsTheNameItWasSavedUnderAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileOpenPath = @"C:\bo\quy-tac.json";
        harness.Profiles.ImportedName = "Quy tắc (2)";

        await harness.ViewModel.ImportProfileCommand.ExecuteAsync(null);

        Assert.Equal([@"Import:C:\bo\quy-tac.json"], harness.Profiles.Operations);
        Assert.Equal("Quy tắc (2)", harness.ViewModel.SelectedProfileName);
        Assert.Equal(RulesNoticeKind.Info, harness.ViewModel.NoticeKind);
        Assert.Contains("Quy tắc (2)", harness.ViewModel.NoticeText, StringComparison.Ordinal);
        Assert.False(harness.ViewModel.CanUndoNotice);
    }

    [Fact]
    public async Task ImportProfile_FileFromAnOlderVersion_SaysHowManyKindsWereAddedAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileOpenPath = @"C:\bo\cu.json";
        harness.Profiles.ImportedName = "Bộ cũ";
        harness.Profiles.ImportAddedKinds = 12;

        await harness.ViewModel.ImportProfileCommand.ExecuteAsync(null);

        Assert.Equal(RulesNoticeKind.Info, harness.ViewModel.NoticeKind);
        Assert.Equal("Đã nhập bộ quy tắc \"Bộ cũ\" và thêm 12 loại dữ liệu mới (bật sẵn).", harness.ViewModel.NoticeText);
    }

    [Fact]
    public async Task ImportProfile_Fails_ShowsErrorAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileOpenPath = @"C:\hong.json";
        harness.Profiles.OperationError = ProfileErrorCode.Corrupted;

        await harness.ViewModel.ImportProfileCommand.ExecuteAsync(null);

        Assert.Equal(RulesNoticeKind.Error, harness.ViewModel.NoticeKind);
        Assert.Equal(ProfileErrorText.For(ProfileErrorCode.Corrupted), harness.ViewModel.NoticeText);
    }

    [Fact]
    public async Task ImportProfile_PickerThrows_ShowsErrorAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.Failure = new InvalidOperationException("picker");

        await harness.ViewModel.ImportProfileCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Rules_Notice_PickerFailed_Text, harness.ViewModel.NoticeText);
        Assert.Empty(harness.Profiles.Operations);
    }

    [Fact]
    public async Task ExportProfile_SuggestsTheProfileNameAsJsonAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileSavePath = @"C:\xuat\bo.json";

        await harness.ViewModel.ExportProfileCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Profile_Default_Name + ".json", harness.Pickers.SavePrompts.Single().SuggestedName);
        Assert.Equal([@"Export:C:\xuat\bo.json"], harness.Profiles.Operations);
        Assert.Equal(RulesNoticeKind.Info, harness.ViewModel.NoticeKind);
        Assert.Contains("bo.json", harness.ViewModel.NoticeText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportProfile_Cancelled_DoesNothingAsync()
    {
        var harness = new RulesHarness();
        harness.Pickers.ProfileSavePath = null;

        await harness.ViewModel.ExportProfileCommand.ExecuteAsync(null);

        Assert.Empty(harness.Profiles.Operations);
    }

    [Fact]
    public async Task RestoreDefault_OnlyForTheDefaultProfile_AndAsksFirstAsync()
    {
        var harness = new RulesHarness(null, Other());
        Assert.True(harness.ViewModel.RestoreDefaultCommand.CanExecute(null));
        harness.Dialogs.Answer = false;

        await harness.ViewModel.RestoreDefaultCommand.ExecuteAsync(null);
        Assert.Empty(harness.Profiles.Operations);

        harness.Dialogs.Answer = true;
        await harness.ViewModel.RestoreDefaultCommand.ExecuteAsync(null);
        Assert.Equal(["RestoreDefault"], harness.Profiles.Operations);

        harness.ViewModel.SelectedProfileName = "Gửi AI";
        await harness.ViewModel.WhenIdleAsync();
        Assert.False(harness.ViewModel.RestoreDefaultCommand.CanExecute(null));
    }

    [Fact]
    public void RestoreDefault_NameIsComparedWithoutCase()
    {
        var harness = new RulesHarness(DefaultProfile.Create(Strings.Profile_Default_Name.ToUpperInvariant()));

        Assert.True(harness.ViewModel.IsDefaultProfile);
    }

    [Fact]
    public void ProfileEditedElsewhere_RowsAreUpdatedInPlaceWithoutSaving()
    {
        var harness = new RulesHarness();
        BuiltInRuleRowViewModel phoneRow = harness.BuiltInRow(FindingKind.Phone);
        Profile edited = harness.Stored with
        {
            Rules =
            [
                ((BuiltInRule)harness.Stored.Rules[0]) with { Enabled = false, Redaction = new RedactionOptions(RedactionMethod.MaskAll, "SĐT") },
                .. harness.Stored.Rules.Skip(1),
                RulesHarness.Keyword("c1", "Tên KH", "A"),
            ],
            Allowlist = [new AllowlistEntry("1900 6868", "hotline")],
        };

        harness.Profiles.Raise(edited, ProfileChangeReason.Edited);

        Assert.Same(phoneRow, harness.BuiltInRow(FindingKind.Phone));
        Assert.False(phoneRow.IsEnabled);
        Assert.Equal(RedactionMethod.MaskAll, phoneRow.SelectedMethod!.Method);
        Assert.Equal(["c1"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.True(harness.ViewModel.HasCustomRules);
        Assert.Equal(["1900 6868"], harness.ViewModel.AllowlistEntries.Select(entry => entry.Value));
        Assert.Equal(0, harness.Profiles.UpdateCount);
    }

    [Fact]
    public void ProfileEditedElsewhere_SameCustomRules_KeepsTheRowObjects()
    {
        var harness = new RulesHarness(RulesHarness.DefaultWith(RulesHarness.Keyword("c1", "Tên KH", "A")));
        CustomRuleRowViewModel row = harness.CustomRow("c1");

        harness.Profiles.Raise(
            harness.Stored with { Rules = [.. harness.Stored.Rules.Take(4), RulesHarness.Keyword("c1", "Tên mới", "A", "B", "C")] },
            ProfileChangeReason.Edited);

        Assert.Same(row, harness.CustomRow("c1"));
        Assert.Equal("Tên mới", row.Name);
        Assert.Equal("A, B, +1", row.Condition);
    }

    [Fact]
    public void ProfileSelectedElsewhere_ShowsItAndKeepsTheComboBoxInSync()
    {
        var harness = new RulesHarness(null, Other());

        harness.Profiles.Raise(Other(), ProfileChangeReason.Selected);

        Assert.Equal("Gửi AI", harness.ViewModel.SelectedProfileName);
        Assert.Equal(["c1"], harness.ViewModel.CustomRules.Select(row => row.RuleId));
        Assert.Empty(harness.Profiles.Selected);
    }

    [Fact]
    public void NamesChanged_RefreshesTheList()
    {
        var harness = new RulesHarness();
        harness.Profiles.AddStored(DefaultProfile.Create("Mới"));
        harness.Profiles.RaiseNamesChanged();

        Assert.Contains("Mới", harness.ViewModel.Profiles);
        Assert.Equal(Strings.Profile_Default_Name, harness.ViewModel.SelectedProfileName);
    }

    [Fact]
    public void Dispose_StopsListening()
    {
        var harness = new RulesHarness(null, Other());

        harness.ViewModel.Dispose();
        harness.Profiles.Raise(Other(), ProfileChangeReason.Selected);

        Assert.Empty(harness.ViewModel.CustomRules);
    }
}
