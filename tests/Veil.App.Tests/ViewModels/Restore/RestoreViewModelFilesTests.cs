using Veil.App.Resources;
using Veil.App.ViewModels.Restore;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>The files mode of the restore page: collect the files, suggest a key, read, review the bent codes, write, and the result.</summary>
public sealed class RestoreViewModelFilesTests : IDisposable
{
    private RestoreHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private RestoreHarness Create(string? savedPassword = RestoreHarness.Password, AppSettings? settings = null)
    {
        _harness = RestoreHarness.Create(savedPassword, settings);
        return _harness;
    }

    // One key of three codes, and the page started on it.
    private async Task<(RestoreHarness Harness, RestoreViewModel ViewModel)> WithKeyAsync(AppSettings? settings = null)
    {
        RestoreHarness harness = Create(settings: settings);
        await harness.SaveKeyAsync(
            RestoreHarness.NewerTime,
            RestoreHarness.Password,
            ("[SĐT_001]", "0912345678"),
            ("[EMAIL_001]", "an@example.com"),
            ("[SĐT_002]", "0987654321"));
        await harness.InitializeAsync();
        return (harness, harness.ViewModel);
    }

    [Fact]
    public async Task AddPaths_ReadsTheCodesAndShowsHowManyTheKeyHoldsAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001] sáng nay", "Mail [EMAIL_001] và [SĐT_099]");

        await viewModel.AddPathsAsync([path]);

        RestoreFileRowViewModel row = Assert.Single(viewModel.Files);
        Assert.True(row.IsReady);
        Assert.Equal(3, row.CodesFound);
        Assert.Equal(2, row.MatchedCount);
        Assert.True(row.ShowsMatchOk);
        Assert.Equal("Khớp 2 mã", row.MatchText);
        Assert.Equal("1 file từ AI", viewModel.FilesTitleText);
        Assert.Equal("Đã tìm thấy 3 mã: 2 có trong khóa đã chọn, 1 không có trong khóa", viewModel.InventoryText);
        Assert.True(viewModel.ShowFileList);
        Assert.False(viewModel.ShowDropZone);
        Assert.Equal("Khôi phục 1 file", viewModel.RestoreButtonText);
        Assert.True(viewModel.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddPaths_SuggestsTheKeyThatFitsTheFilesBestAsync()
    {
        RestoreHarness harness = Create();
        RecoveryKey fitting = await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"), ("[EMAIL_001]", "an@example.com"));
        RecoveryKey newest = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[CCCD_001]", "012345678901"));
        await harness.InitializeAsync();
        RestoreViewModel viewModel = harness.ViewModel;
        Assert.Equal(newest.Id, viewModel.SelectedKey!.Id);
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]", "Mail [EMAIL_001]");

        await viewModel.AddPathsAsync([path]);

        Assert.Equal(fitting.Id, viewModel.SelectedKey!.Id);
        RestoreKeyViewModel best = viewModel.Keys.Single(key => key.Id == fitting.Id);
        Assert.True(best.IsBestMatch);
        Assert.Equal("Chứa 2 trên 2 mã tìm thấy trong file", best.MatchText);
        Assert.True(best.HasMatch);
        Assert.False(viewModel.Keys.Single(key => key.Id == newest.Id).IsBestMatch);
        Assert.True(viewModel.HasSuggestion);
        Assert.Contains("Lô 18/12/2026 09:05", viewModel.SuggestionText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddPaths_ThenTheUserPicksAnotherKey_TheChoiceIsKeptAndTheMatchesAreCountedAgainAsync()
    {
        RestoreHarness harness = Create();
        RecoveryKey fitting = await harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        RecoveryKey other = await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[CCCD_001]", "012345678901"));
        await harness.InitializeAsync();
        RestoreViewModel viewModel = harness.ViewModel;
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]")]);
        Assert.Equal(fitting.Id, viewModel.SelectedKey!.Id);

        viewModel.SelectKeyCommand.Execute(viewModel.Keys.Single(key => key.Id == other.Id));

        Assert.Equal(other.Id, viewModel.SelectedKey!.Id);
        RestoreFileRowViewModel row = Assert.Single(viewModel.Files);
        Assert.Equal(0, row.MatchedCount);
        Assert.True(row.ShowsMatchNone);
        Assert.True(viewModel.HasKeyWarning);
        Assert.Equal(Strings.Restore_Files_KeyMismatch_Text, viewModel.KeyWarningText);

        // Reading more files must not take the choice away.
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("them.xlsx", "Mail [SĐT_001]")]);
        Assert.Equal(other.Id, viewModel.SelectedKey!.Id);
    }

    [Fact]
    public async Task AddPaths_WithALockedKey_AsksForThePasswordBeforeRestoringAsync()
    {
        RestoreHarness harness = Create(savedPassword: null);
        await harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await harness.InitializeAsync();
        RestoreViewModel viewModel = harness.ViewModel;

        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]")]);

        RestoreFileRowViewModel row = Assert.Single(viewModel.Files);
        Assert.True(row.ShowsKeyMissing);
        Assert.Equal(Strings.Restore_Files_RestoreLocked_Button, viewModel.RestoreButtonText);
        Assert.False(viewModel.RestoreCommand.CanExecute(null));

        viewModel.PromptPassword = RestoreHarness.Password;
        await viewModel.UnlockCommand.ExecuteAsync(null);

        Assert.True(viewModel.RestoreCommand.CanExecute(null));
        Assert.Equal(1, row.MatchedCount);
    }

    [Fact]
    public async Task AddPaths_LeavesOutFilesThatAreNotSupportedAndTellsAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string text = Path.Combine(harness.AiFolder, "ghi-chu.txt");
        await File.WriteAllTextAsync(text, "x", TestContext.Current.CancellationToken);

        await viewModel.AddPathsAsync([text, harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]")]);

        Assert.Single(viewModel.Files);
        Assert.Contains("1 file không được hỗ trợ", viewModel.Notice, StringComparison.Ordinal);
        Assert.False(viewModel.IsNoticeError);
    }

    [Fact]
    public async Task AddPaths_AFileThatIsAlreadyListed_IsNotAddedTwiceAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]");

        await viewModel.AddPathsAsync([path]);
        await viewModel.AddPathsAsync([path]);

        Assert.Single(viewModel.Files);
    }

    [Fact]
    public async Task AddPaths_AFileThatCannotBeRead_IsListedWithItsErrorAndCannotBeRestoredAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string broken = Path.Combine(harness.AiFolder, "hong.xlsx");
        await File.WriteAllTextAsync(broken, "this is not a workbook", TestContext.Current.CancellationToken);

        await viewModel.AddPathsAsync([broken]);

        RestoreFileRowViewModel row = Assert.Single(viewModel.Files);
        Assert.True(row.IsFailed);
        Assert.NotEqual(string.Empty, row.ErrorText);
        Assert.False(viewModel.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task RemoveFile_AndClearFiles_ShrinkTheListAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("a.xlsx", "[SĐT_001]"), harness.WriteAiWorkbook("b.xlsx", "[EMAIL_001]")]);
        Assert.Equal(2, viewModel.Files.Count);

        viewModel.RemoveFileCommand.Execute(viewModel.Files[0]);
        Assert.Single(viewModel.Files);

        viewModel.ClearFilesCommand.Execute(null);
        Assert.Empty(viewModel.Files);
        Assert.True(viewModel.ShowDropZone);
    }

    [Fact]
    public async Task PickFiles_AddsWhatThePickerReturnsAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        harness.Picker.Files = [harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]")];

        await viewModel.PickFilesCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Files);
    }

    [Fact]
    public async Task Restore_WithExactCodesOnly_WritesTheRestoredFileAndShowsTheResultAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook(
            "tom-tat.xlsx",
            "Gọi [SĐT_001] sáng nay",
            "Mail [EMAIL_001] và [SĐT_099]");
        await viewModel.AddPathsAsync([path]);

        await viewModel.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Done, viewModel.Stage);
        Assert.True(viewModel.ShowDone);
        string restored = RestoreHarness.RestoredPath(path);
        Assert.True(File.Exists(restored));
        string text = RestoreHarness.ReadWorkbookText(restored);
        Assert.Contains("0912345678", text, StringComparison.Ordinal);
        Assert.Contains("an@example.com", text, StringComparison.Ordinal);
        Assert.Contains("[SĐT_099]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[SĐT_001]", text, StringComparison.Ordinal);

        // The file of the AI is not touched.
        Assert.DoesNotContain("0912345678", RestoreHarness.ReadWorkbookText(path), StringComparison.Ordinal);

        RestoreResultRowViewModel row = Assert.Single(viewModel.ResultRows);
        Assert.True(row.IsRestored);
        Assert.Equal("tom-tat_restored.xlsx", row.FileName);
        Assert.Equal("2", row.RestoredCountText);
        Assert.Equal("Đã khôi phục 1 file", viewModel.DoneTitleText);
        Assert.Equal("2", viewModel.RestoredTotalText);
        Assert.True(viewModel.HasRestoredFile);

        // The key holds [SĐT_002], which the AI lost; [SĐT_099] is a code the key does not know.
        Assert.Equal("1", viewModel.LostTotalText);
        Assert.Equal(["[SĐT_002]"], viewModel.LostCodes);
        Assert.True(viewModel.HasLostCodes);
        Assert.Equal("1", viewModel.UnknownTotalText);
        Assert.Equal(["[SĐT_099]"], viewModel.UnknownCodes);
        Assert.True(viewModel.HasUnknownCodes);
    }

    [Fact]
    public async Task Restore_WithBentCodes_GoesToTheReviewAndWritesOnlyWhatWasAcceptedAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync(AppSettings.Default with { HideValuesInReview = false });
        string path = harness.WriteAiWorkbook(
            "tom-tat.xlsx",
            "Gọi [SĐT_001] sáng nay",
            "Liên hệ qua SDT_002 hoặc",
            "gửi thư tới [ Email_001 ] trước thứ Năm");
        await viewModel.AddPathsAsync([path]);

        await viewModel.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Review, viewModel.Stage);
        Assert.True(viewModel.ShowReview);
        Assert.False(File.Exists(RestoreHarness.RestoredPath(path)));
        Assert.Equal(2, viewModel.FuzzyItems.Count);
        Assert.Equal(2, viewModel.PendingCount);
        Assert.Equal("Cần xem lại · 2 mã", viewModel.ReviewTitleText);
        Assert.Equal("2 chưa duyệt · 0 sẽ thay · 0 giữ nguyên", viewModel.ReviewCountsText);
        Assert.StartsWith("Đã tự khôi phục 1 mã viết đúng trong 1 file. Còn 2 mã bị AI viết lệch", viewModel.AutoRestoredText, StringComparison.Ordinal);

        RestoreFuzzyItemViewModel phone = viewModel.FuzzyItems.Single(item => item.Pseudonym == "[SĐT_002]");
        RestoreFuzzyItemViewModel mail = viewModel.FuzzyItems.Single(item => item.Pseudonym == "[EMAIL_001]");
        Assert.Equal("SDT_002", phone.MatchedText);
        Assert.Equal("Thiếu ngoặc, thiếu dấu", phone.ReasonText);
        Assert.Equal("0987654321", phone.ProposedText);
        Assert.Contains("tom-tat.xlsx", phone.LocationText, StringComparison.Ordinal);
        Assert.Contains("Sheet1!A2", phone.LocationText, StringComparison.Ordinal);
        Assert.Contains("Liên hệ qua", phone.ContextBefore, StringComparison.Ordinal);
        Assert.Contains("hoặc", phone.ContextAfter, StringComparison.Ordinal);

        viewModel.AcceptItemCommand.Execute(phone);
        viewModel.SkipItemCommand.Execute(mail);
        Assert.True(phone.IsAccepted);
        Assert.True(mail.IsSkipped);
        Assert.Equal("0 chưa duyệt · 1 sẽ thay · 1 giữ nguyên", viewModel.ReviewCountsText);

        await viewModel.FinishCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Done, viewModel.Stage);
        string text = RestoreHarness.ReadWorkbookText(RestoreHarness.RestoredPath(path));
        Assert.Contains("0912345678", text, StringComparison.Ordinal);
        Assert.Contains("0987654321", text, StringComparison.Ordinal);
        Assert.DoesNotContain("an@example.com", text, StringComparison.Ordinal);
        Assert.Contains("[ Email_001 ]", text, StringComparison.Ordinal);
        Assert.Equal("2", viewModel.RestoredTotalText);
        Assert.Equal("2", viewModel.ReviewTotalText);
        Assert.Equal("1 đã thay · 1 giữ nguyên", viewModel.ReviewDetailText);

        // The list of the review is cleared with the screen.
        Assert.Empty(viewModel.FuzzyItems);
    }

    [Fact]
    public async Task Review_UndecidedCodes_AreLeftAsTheAIWroteThemAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc");
        await viewModel.AddPathsAsync([path]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        await viewModel.FinishCommand.ExecuteAsync(null);

        // A file whose only codes were left alone has nothing to write: no restored file is made.
        Assert.Equal(RestoreStage.Done, viewModel.Stage);
        Assert.False(File.Exists(RestoreHarness.RestoredPath(path)));
        RestoreResultRowViewModel row = Assert.Single(viewModel.ResultRows);
        Assert.Equal(RestoreResultKind.Nothing, row.ResultKind);
        Assert.Equal("1", viewModel.ReviewTotalText);
        Assert.Equal("0 đã thay · 1 giữ nguyên", viewModel.ReviewDetailText);
    }

    [Fact]
    public async Task Review_AcceptAll_AndTakingADecisionBack_UpdateTheCountsAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ SDT_002 và [ Email_001 ]")]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        viewModel.AcceptAllCommand.Execute(null);
        Assert.Equal(2, viewModel.AcceptedCount);
        Assert.Equal(0, viewModel.PendingCount);

        // Choosing the same decision again takes it back.
        viewModel.AcceptItemCommand.Execute(viewModel.FuzzyItems[0]);
        Assert.Equal(1, viewModel.AcceptedCount);
        Assert.Equal(1, viewModel.PendingCount);
        Assert.True(viewModel.FuzzyItems[0].IsPending);
    }

    [Fact]
    public async Task Review_HidesTheProposedValuesWhenTheSettingSaysSoAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync(AppSettings.Default with { HideValuesInReview = true });
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc")]);
        await viewModel.RestoreCommand.ExecuteAsync(null);
        RestoreFuzzyItemViewModel item = Assert.Single(viewModel.FuzzyItems);

        Assert.True(viewModel.HideValues);
        Assert.Equal("\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022", item.ProposedText);
        Assert.Equal(Strings.Restore_Review_ShowValues_Button, viewModel.HideValuesText);

        viewModel.ToggleHideValuesCommand.Execute(null);

        Assert.False(viewModel.HideValues);
        Assert.Equal("0987654321", item.ProposedText);
        Assert.Equal(Strings.Restore_Review_HideValues_Button, viewModel.HideValuesText);
    }

    [Fact]
    public async Task Review_Back_WritesNothingAndReturnsToTheFilesAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc");
        await viewModel.AddPathsAsync([path]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        viewModel.BackToInputCommand.Execute(null);

        Assert.Equal(RestoreStage.Input, viewModel.Stage);
        Assert.Empty(viewModel.FuzzyItems);
        Assert.False(File.Exists(RestoreHarness.RestoredPath(path)));
        Assert.Single(viewModel.Files);
        Assert.True(viewModel.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task Restore_AFileWithNoCodes_WritesNothingAndSaysSoAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("khong-ma.xlsx", "Không có gì ở đây");
        await viewModel.AddPathsAsync([path]);
        Assert.Equal(Strings.Restore_Files_NoCodes_Text, viewModel.InventoryText);

        await viewModel.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Done, viewModel.Stage);
        Assert.False(File.Exists(RestoreHarness.RestoredPath(path)));
        RestoreResultRowViewModel row = Assert.Single(viewModel.ResultRows);
        Assert.Equal(RestoreResultKind.Nothing, row.ResultKind);
        Assert.Equal(Strings.Restore_Result_Nothing_Text, row.StatusText);
        Assert.False(viewModel.HasRestoredFile);
        Assert.Equal(Strings.Restore_Done_NoneTitle_Text, viewModel.DoneTitleText);
    }

    [Fact]
    public async Task Restore_WhenTheFileChangedAfterTheAnalysis_FailsThatFileWithAnErrorAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc");
        await viewModel.AddPathsAsync([path]);
        await viewModel.RestoreCommand.ExecuteAsync(null);
        Assert.Equal(RestoreStage.Review, viewModel.Stage);

        // The AI file is replaced while the user reviews.
        harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc một đoạn dài hơn nhiều để đổi kích thước");
        viewModel.AcceptAllCommand.Execute(null);
        await viewModel.FinishCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Done, viewModel.Stage);
        RestoreResultRowViewModel row = Assert.Single(viewModel.ResultRows);
        Assert.True(row.IsFailed);
        Assert.Equal("Lỗi: " + Strings.Report_Error_SourceChanged_Text, row.StatusText);
        Assert.False(viewModel.HasRestoredFile);
        Assert.False(File.Exists(RestoreHarness.RestoredPath(path)));
    }

    [Fact]
    public async Task Done_OpenFileAndFolder_UseTheShellAndReportAFailureAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string path = harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]");
        await viewModel.AddPathsAsync([path]);
        await viewModel.RestoreCommand.ExecuteAsync(null);
        RestoreResultRowViewModel row = Assert.Single(viewModel.ResultRows);

        viewModel.OpenFileCommand.Execute(row);
        viewModel.OpenFolderCommand.Execute(row);
        viewModel.OpenOutputFolderCommand.Execute(null);

        Assert.Equal([RestoreHarness.RestoredPath(path)], harness.Shell.OpenedFiles);
        Assert.Equal([RestoreHarness.RestoredPath(path), RestoreHarness.RestoredPath(path)], harness.Shell.ShownFiles);
        Assert.False(viewModel.HasNotice);

        harness.Shell.Succeeds = false;
        viewModel.OpenFileCommand.Execute(row);

        Assert.True(viewModel.IsNoticeError);
        Assert.Equal(Strings.Restore_Open_Failed_Text, viewModel.Notice);
    }

    [Fact]
    public async Task Done_TryAnotherKey_KeepsTheFilesAndNewRestore_ClearsThemAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Gọi [SĐT_001]")]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        viewModel.TryAnotherKeyCommand.Execute(null);

        Assert.Equal(RestoreStage.Input, viewModel.Stage);
        Assert.Single(viewModel.Files);
        Assert.Empty(viewModel.ResultRows);

        await viewModel.RestoreCommand.ExecuteAsync(null);
        viewModel.NewRestoreCommand.Execute(null);

        Assert.Equal(RestoreStage.Input, viewModel.Stage);
        Assert.Empty(viewModel.Files);
        Assert.True(viewModel.ShowDropZone);
    }

    [Fact]
    public async Task Restore_ManyFiles_UseOneKeyAndKeepTheOrderOfTheFilesAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        string first = harness.WriteAiWorkbook("a.xlsx", "Gọi [SĐT_001]");
        string second = harness.WriteAiWorkbook("b.xlsx", "Mail [EMAIL_001]");
        await viewModel.AddPathsAsync([first, second]);

        await viewModel.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(["a_restored.xlsx", "b_restored.xlsx"], viewModel.ResultRows.Select(row => row.FileName));
        Assert.Equal("Đã khôi phục 2 file", viewModel.DoneTitleText);
        Assert.Equal("2", viewModel.RestoredTotalText);
    }

    [Fact]
    public async Task Restore_WhileFilesAreWritten_TheModeAndKeyCannotChangeAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc")]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(RestoreStage.Review, viewModel.Stage);
        Assert.False(viewModel.CanChangeKey);
        Assert.False(viewModel.SwitchToTextCommand.CanExecute(null));
        Assert.False(viewModel.ShowModeBar);
    }

    [Fact]
    public async Task Logs_NeverContainValues_ByDesignOfTheViewModelStringsAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await WithKeyAsync();
        await viewModel.AddPathsAsync([harness.WriteAiWorkbook("tom-tat.xlsx", "Liên hệ qua SDT_002 hoặc")]);
        await viewModel.RestoreCommand.ExecuteAsync(null);

        RestoreFuzzyItemViewModel item = Assert.Single(viewModel.FuzzyItems);

        Assert.DoesNotContain("0987654321", item.ToString(), StringComparison.Ordinal);
    }
}
