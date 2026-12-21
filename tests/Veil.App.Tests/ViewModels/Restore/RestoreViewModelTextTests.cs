using Veil.App.Resources;
using Veil.App.ViewModels.Restore;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>The text mode of the restore page (F19): paste the answer of an AI and get the original values back, in memory only.</summary>
public sealed class RestoreViewModelTextTests : IDisposable
{
    private const string Answer = "Gọi [SĐT_001] sáng thứ Ba, mail [EMAIL_001]. Anh Quân: SDT_002 hoặc [ Email_002 ]. Khách mới: [SĐT_099].";

    private RestoreHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<(RestoreHarness Harness, RestoreViewModel ViewModel)> StartAsync(string? savedPassword = RestoreHarness.Password, AppSettings? settings = null)
    {
        _harness = RestoreHarness.Create(savedPassword, settings);
        await _harness.SaveKeyAsync(
            RestoreHarness.NewerTime,
            RestoreHarness.Password,
            ("[SĐT_001]", "0912345678"),
            ("[EMAIL_001]", "an@example.com"),
            ("[SĐT_002]", "0987654321"),
            ("[EMAIL_002]", "ketoan@example.com"));
        await _harness.InitializeAsync();
        _harness.ViewModel.SwitchToTextCommand.Execute(null);
        return (_harness, _harness.ViewModel);
    }

    private static string Plain(RestoreViewModel viewModel) => string.Concat(viewModel.TextPieces.Select(static piece => piece.Text));

    [Fact]
    public async Task SwitchToText_ShowsTheTextPanelAndTheModeBarAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();

        Assert.True(viewModel.IsTextMode);
        Assert.True(viewModel.ShowText);
        Assert.False(viewModel.ShowDropZone);
        Assert.True(viewModel.ShowModeBar);
        Assert.False(viewModel.HasTextOutput);
        Assert.Equal(Strings.Restore_Text_Empty_Text, viewModel.TextHintText);
    }

    [Fact]
    public async Task TextInput_ReplacesTheExactCodesAndListsTheBentOnesAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();

        viewModel.TextInput = Answer;

        Assert.True(viewModel.HasTextOutput);
        Assert.Equal(2, viewModel.TextRestoredCount);
        Assert.Equal("Đã thay 2 mã", viewModel.TextRestoredText);
        Assert.Equal(2, viewModel.TextPendingCount);
        Assert.Equal("2 mã cần xem lại", viewModel.TextPendingText);
        Assert.Equal(1, viewModel.TextUnknownCount);
        Assert.Equal("1 mã lạ, giữ nguyên", viewModel.TextUnknownText);
        Assert.Equal(2, viewModel.TextItems.Count);
        Assert.Equal("2 mã viết lệch", viewModel.TextReviewTitleText);
        Assert.Equal("2 chưa duyệt · 0 sẽ thay · 0 giữ nguyên", viewModel.TextReviewCountsText);

        Assert.Contains("Gọi 0912345678 sáng thứ Ba, mail an@example.com.", Plain(viewModel), StringComparison.Ordinal);
        Assert.Contains("SDT_002 hoặc [ Email_002 ]", Plain(viewModel), StringComparison.Ordinal);
        Assert.Contains("[SĐT_099]", Plain(viewModel), StringComparison.Ordinal);

        // The restored values are the highlighted runs.
        string[] highlighted = [.. viewModel.TextPieces.Where(static piece => piece.IsReplacement).Select(static piece => piece.Text)];
        Assert.Equal(["0912345678", "an@example.com"], highlighted);
    }

    [Fact]
    public async Task Review_AcceptingABentCode_RestoresItAtOnceAndTakingItBackUndoesItAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();
        viewModel.TextInput = Answer;
        RestoreFuzzyItemViewModel phone = viewModel.TextItems.Single(item => item.Pseudonym == "[SĐT_002]");

        viewModel.AcceptItemCommand.Execute(phone);

        Assert.True(phone.IsAccepted);
        Assert.Equal(3, viewModel.TextRestoredCount);
        Assert.Equal(1, viewModel.TextPendingCount);
        Assert.Contains("Anh Quân: 0987654321 hoặc", Plain(viewModel), StringComparison.Ordinal);
        Assert.Equal("1 chưa duyệt · 1 sẽ thay · 0 giữ nguyên", viewModel.TextReviewCountsText);

        viewModel.AcceptItemCommand.Execute(phone);

        Assert.True(phone.IsPending);
        Assert.Equal(2, viewModel.TextRestoredCount);
        Assert.DoesNotContain("0987654321", Plain(viewModel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_ContextKeepsPunctuationAgainstTheCodeAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();
        viewModel.TextInput = "Gửi tới [ Email_002 ]. Số lạ.";

        RestoreFuzzyItemViewModel item = Assert.Single(viewModel.TextItems);

        Assert.Equal("Gửi tới ", item.ContextBefore);
        Assert.StartsWith(". Số", item.ContextAfter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_SkipAndAcceptAll_FollowTheDecisionsAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();
        viewModel.TextInput = Answer;

        viewModel.SkipItemCommand.Execute(viewModel.TextItems[0]);
        Assert.Equal(2, viewModel.TextRestoredCount);
        Assert.Equal(2, viewModel.TextPendingCount);

        viewModel.AcceptAllTextCommand.Execute(null);

        Assert.Equal(4, viewModel.TextRestoredCount);
        Assert.Equal(0, viewModel.TextPendingCount);
        Assert.False(viewModel.HasTextPending);
        Assert.Contains("ketoan@example.com", Plain(viewModel), StringComparison.Ordinal);
        Assert.Contains("0987654321", Plain(viewModel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HideValues_MasksTheRestoredRunsButCopyGivesTheRealTextAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await StartAsync(settings: AppSettings.Default with { HideValuesInReview = true });
        viewModel.TextInput = "Gọi [SĐT_001] nhé";

        Assert.True(viewModel.HideValues);
        Assert.Equal("Gọi \u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022 nhé", Plain(viewModel));

        await viewModel.CopyTextCommand.ExecuteAsync(null);

        Assert.Equal("Gọi 0912345678 nhé", harness.Clipboard.Text);
        Assert.Equal(Strings.Restore_Text_Copied_Text, viewModel.Notice);

        viewModel.ToggleHideValuesCommand.Execute(null);

        Assert.Equal("Gọi 0912345678 nhé", Plain(viewModel));
    }

    [Fact]
    public async Task Copy_WhenTheClipboardFails_ShowsAnErrorAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await StartAsync();
        viewModel.TextInput = "Gọi [SĐT_001] nhé";
        harness.Clipboard.Fails = true;

        await viewModel.CopyTextCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsNoticeError);
        Assert.Equal(Strings.Restore_Text_CopyFailed_Text, viewModel.Notice);
    }

    [Fact]
    public async Task Paste_TakesTheTextOfTheClipboard_AndClearEmptiesItAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await StartAsync();
        harness.Clipboard.Text = "Mail [EMAIL_001]";

        await viewModel.PasteTextCommand.ExecuteAsync(null);

        Assert.Equal("Mail [EMAIL_001]", viewModel.TextInput);
        Assert.Equal("Mail an@example.com", Plain(viewModel));

        viewModel.ClearTextCommand.Execute(null);

        Assert.Equal(string.Empty, viewModel.TextInput);
        Assert.False(viewModel.HasTextOutput);
        Assert.Empty(viewModel.TextItems);
    }

    [Fact]
    public async Task TextWithoutAnOpenKey_AsksToOpenOneAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync(savedPassword: null);

        viewModel.TextInput = "Gọi [SĐT_001] nhé";

        Assert.False(viewModel.HasOpenKey);
        Assert.False(viewModel.HasTextOutput);
        Assert.Equal(Strings.Restore_Text_NeedKey_Text, viewModel.TextHintText);

        viewModel.PromptPassword = RestoreHarness.Password;
        await viewModel.UnlockCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasOpenKey);
        Assert.True(viewModel.HasTextOutput);
        Assert.Equal("Gọi 0912345678 nhé", Plain(viewModel));
    }

    [Fact]
    public async Task ChangingTheKey_RestoresTheTextAgainWithTheNewKeyAsync()
    {
        _harness = RestoreHarness.Create();
        await _harness.SaveKeyAsync(RestoreHarness.OlderTime, RestoreHarness.Password, ("[SĐT_001]", "0900000001"));
        await _harness.SaveKeyAsync(RestoreHarness.NewerTime, RestoreHarness.Password, ("[SĐT_001]", "0912345678"));
        await _harness.InitializeAsync();
        RestoreViewModel viewModel = _harness.ViewModel;
        viewModel.SwitchToTextCommand.Execute(null);
        viewModel.TextInput = "Gọi [SĐT_001] nhé";
        Assert.Equal("Gọi 0912345678 nhé", Plain(viewModel));

        viewModel.SelectKeyCommand.Execute(viewModel.Keys[1]);

        Assert.Equal("Gọi 0900000001 nhé", Plain(viewModel));
    }

    [Fact]
    public async Task Text_IsNotStoredAnywhereOnDiskAsync()
    {
        (RestoreHarness harness, RestoreViewModel viewModel) = await StartAsync();

        viewModel.TextInput = Answer;

        foreach (string file in Directory.EnumerateFiles(harness.Root, "*", SearchOption.AllDirectories).Where(static path => !path.EndsWith(".veilkey", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("0912345678", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SwitchBackToFiles_KeepsTheTextAsync()
    {
        (_, RestoreViewModel viewModel) = await StartAsync();
        viewModel.TextInput = "Gọi [SĐT_001] nhé";

        viewModel.SwitchToFilesCommand.Execute(null);

        Assert.True(viewModel.IsFilesMode);
        Assert.True(viewModel.ShowDropZone);
        Assert.False(viewModel.ShowText);
        Assert.Equal("Gọi [SĐT_001] nhé", viewModel.TextInput);
    }
}
