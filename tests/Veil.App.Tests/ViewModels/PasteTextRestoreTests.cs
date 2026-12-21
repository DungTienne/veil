using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.App.ViewModels.PasteText;
using Veil.App.ViewModels.Restore;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

/// <summary>
/// The paste text page with "allow restore" (plan 24, decision 10 and F19): the switch and its setting, the instruction for the AI, and
/// the area that puts the values back into the answer of an AI. All values are made up.
/// </summary>
public sealed class PasteTextRestoreTests
{
    // One phone and one email twice: [SĐT_001], [EMAIL_001] and a second email [EMAIL_002].
    private const string Original = "Gọi 0912 345 678 hoặc mail an@example.com, cc ketoan@example.com nhé.";

    private static PasteTextViewModel Create(
        FakeSettingsService? settings = null,
        FakeClipboardService? clipboard = null,
        FakeNavigationService? navigation = null) =>
        PasteTextTestData.CreateViewModel(
            clipboard: clipboard,
            navigation: navigation,
            settings: settings ?? new FakeSettingsService(AppSettings.Default));

    private static async Task AnswerAsync(PasteTextViewModel viewModel, string answer)
    {
        viewModel.RestoreArea.AnswerInput = answer;
        await viewModel.WhenRestoredAsync();
    }

    private static string Plain(PasteRestoreViewModel area) => string.Concat(area.Pieces.Select(static piece => piece.Text));

    // ---------------------------------------------------------------- the switch

    [Fact]
    public void Create_WithDefaultSettings_AllowRestoreIsOn()
    {
        PasteTextViewModel viewModel = Create();

        Assert.True(viewModel.AllowRestore);
        Assert.Equal(Strings.PasteText_Restore_Switch_On_Text, viewModel.AllowRestoreHintText);
    }

    [Fact]
    public async Task Create_WithTheSettingOff_StartsOffAsync()
    {
        PasteTextViewModel viewModel = Create(PasteTextTestData.WithoutRestore());

        Assert.False(viewModel.AllowRestore);
        Assert.Equal(Strings.PasteText_Restore_Switch_Off_Text, viewModel.AllowRestoreHintText);
        await viewModel.TypeAsync("CCCD 001095012345");
        Assert.DoesNotContain("[CCCD_001]", viewModel.Replacements());
    }

    [Fact]
    public async Task On_TurnsEveryValueIntoANumberedCodeAsync()
    {
        PasteTextViewModel viewModel = Create();

        // The default profile hides a citizen id behind asterisks; with allow restore on it becomes a code like every other value.
        await viewModel.TypeAsync("Gọi 0912 345 678, CCCD 001095012345");

        Assert.Equal(["[SĐT_001]", "[CCCD_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task Toggle_CleansTheCurrentTextAgainAtOnceAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("CCCD 001095012345");
        Assert.Equal(["[CCCD_001]"], viewModel.Replacements());

        viewModel.AllowRestore = false;
        await viewModel.WhenCleanedAsync();
        Assert.Equal(["************"], viewModel.Replacements());

        viewModel.AllowRestore = true;
        await viewModel.WhenCleanedAsync();
        Assert.Equal(["[CCCD_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task Toggle_IsSavedAsTheDefaultOfTheNextStartAsync()
    {
        var settings = new FakeSettingsService(AppSettings.Default);
        PasteTextViewModel viewModel = Create(settings);

        viewModel.AllowRestore = false;
        await viewModel.WhenSettingSavedAsync();
        Assert.False(settings.Current.PasteRestoreEnabled);

        viewModel.AllowRestore = true;
        await viewModel.WhenSettingSavedAsync();
        Assert.True(settings.Current.PasteRestoreEnabled);
        Assert.Equal(2, settings.UpdateCalls);
    }

    [Fact]
    public async Task Initialize_DoesNotSaveTheSettingBackAsync()
    {
        var settings = new FakeSettingsService(AppSettings.Default with { PasteRestoreEnabled = false });
        PasteTextViewModel viewModel = Create(settings);

        await viewModel.InitializeAsync();

        Assert.False(viewModel.AllowRestore);
        Assert.Equal(0, settings.UpdateCalls);
    }

    [Fact]
    public async Task SettingChangedElsewhere_ThePageFollowsAndCleansAgainWithoutSavingAsync()
    {
        var settings = new FakeSettingsService(AppSettings.Default);
        PasteTextViewModel viewModel = Create(settings);
        await viewModel.TypeAsync("CCCD 001095012345");
        Assert.Equal(["[CCCD_001]"], viewModel.Replacements());

        // For example "restore the defaults" on the settings page, or the setting read late.
        await settings.UpdateAsync(current => current with { PasteRestoreEnabled = false }, TestContext.Current.CancellationToken);
        await viewModel.WhenCleanedAsync();

        Assert.False(viewModel.AllowRestore);
        Assert.Equal(["************"], viewModel.Replacements());
        Assert.Equal(1, settings.UpdateCalls);
    }

    [Fact]
    public async Task Toggle_WhenSavingFails_StillChangesThePageAsync()
    {
        var settings = new FakeSettingsService(AppSettings.Default) { FailsToSave = true };
        PasteTextViewModel viewModel = Create(settings);
        await viewModel.TypeAsync("CCCD 001095012345");

        viewModel.AllowRestore = false;
        await viewModel.WhenSettingSavedAsync();
        await viewModel.WhenCleanedAsync();

        Assert.False(viewModel.AllowRestore);
        Assert.Equal(["************"], viewModel.Replacements());
        Assert.True(settings.Current.PasteRestoreEnabled);
    }

    [Fact]
    public async Task Toggle_KeepsTheCodesOfTheSessionAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        viewModel.AllowRestore = false;
        await viewModel.WhenCleanedAsync();
        await viewModel.WhenRestoredAsync();

        await AnswerAsync(viewModel, "Gọi lại [SĐT_001] nhé");

        Assert.Equal("Gọi lại 0912 345 678 nhé", Plain(viewModel.RestoreArea));
    }

    // ---------------------------------------------------------------- the instruction for the AI

    [Fact]
    public async Task CopyAiPrompt_PutsTheInstructionOnTheClipboardAndShowsTheNoticeAsync()
    {
        var clipboard = new FakeClipboardService();
        PasteTextViewModel viewModel = Create(clipboard: clipboard);

        await viewModel.CopyAiPromptCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Recovery_AiPrompt_Text, clipboard.Text);
        Assert.Equal(Strings.Recovery_AiPrompt_Text, viewModel.AiPromptText);
        Assert.Contains("[SĐT_001]", viewModel.AiPromptText, StringComparison.Ordinal);
        Assert.True(viewModel.IsPromptCopiedNoticeVisible);
        await viewModel.WhenPromptNoticeHiddenAsync();
        Assert.False(viewModel.IsPromptCopiedNoticeVisible);
    }

    [Fact]
    public async Task CopyAiPrompt_WhenTheClipboardFails_ShowsNoNoticeAsync()
    {
        var clipboard = new FakeClipboardService { Fails = true };
        PasteTextViewModel viewModel = Create(clipboard: clipboard);

        await viewModel.CopyAiPromptCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsPromptCopiedNoticeVisible);
    }

    // ---------------------------------------------------------------- the restore area

    [Fact]
    public async Task RestoreArea_WithoutCodes_SaysThereIsNothingToRestoreAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(string.Empty);

        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.True(area.HasNoCodes);
        Assert.False(area.HasCodes);
        Assert.Equal(Strings.PasteText_Restore_NoCodes_Text, area.NoCodesText);

        await AnswerAsync(viewModel, "Gọi [SĐT_001]");
        Assert.True(area.HasNoCodes);
        Assert.Equal(0, area.RestoredCount);
        Assert.Equal(0, area.UnknownCount);
        Assert.Equal("Gọi [SĐT_001]", Plain(area));
    }

    [Fact]
    public async Task RestoreArea_WithoutCodesAndTheSwitchOff_NamesTheSwitchAsync()
    {
        PasteTextViewModel viewModel = Create(PasteTextTestData.WithoutRestore());
        await viewModel.TypeAsync(string.Empty);

        Assert.True(viewModel.RestoreArea.HasNoCodes);
        Assert.Equal(Strings.PasteText_Restore_NoCodesOff_Text, viewModel.RestoreArea.NoCodesText);

        viewModel.AllowRestore = true;
        Assert.Equal(Strings.PasteText_Restore_NoCodes_Text, viewModel.RestoreArea.NoCodesText);
    }

    [Fact]
    public async Task RestoreArea_AfterCleaning_CountsTheCodesOfTheSessionAsync()
    {
        PasteTextViewModel viewModel = Create();

        await viewModel.TypeAsync(Original);

        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.True(area.HasCodes);
        Assert.False(area.HasNoCodes);
        Assert.Equal(3, area.CodeCount);
        Assert.Equal("Dùng 3 mã của phiên này", area.CodesText);
    }

    [Fact]
    public async Task RestoreArea_ExactCodes_GoBackToTheValuesAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(Original);

        await AnswerAsync(viewModel, "Đã gọi [SĐT_001] và gửi tới [EMAIL_001], cc [EMAIL_002].");

        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.True(area.HasOutput);
        Assert.Equal("Đã gọi 0912 345 678 và gửi tới an@example.com, cc ketoan@example.com.", Plain(area));
        Assert.Equal(3, area.RestoredCount);
        Assert.Equal("Đã thay 3 mã", area.RestoredText);
        Assert.Equal(0, area.PendingCount);
        Assert.Equal(0, area.UnknownCount);
        Assert.False(area.HasItems);
        Assert.Equal(
            ["0912 345 678", "an@example.com", "ketoan@example.com"],
            area.Pieces.Where(static piece => piece.IsReplacement).Select(static piece => piece.Text));
    }

    [Fact]
    public async Task RestoreArea_BentCode_IsListedAndOnlyRestoredWhenAcceptedAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(Original);
        await AnswerAsync(viewModel, "Gọi [SĐT_001] hoặc SDT_001, mail [ Email_001 ].");

        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.Equal(1, area.RestoredCount);
        Assert.Equal(2, area.PendingCount);
        Assert.Equal(2, area.Items.Count);
        Assert.True(area.HasItems);
        Assert.Equal("2 mã viết lệch", area.ReviewTitleText);
        Assert.Equal("2 chưa duyệt · 0 sẽ thay · 0 giữ nguyên", area.ReviewCountsText);
        Assert.Equal("Gọi 0912 345 678 hoặc SDT_001, mail [ Email_001 ].", Plain(area));

        RestoreFuzzyItemViewModel phone = area.Items.Single(item => item.Pseudonym == "[SĐT_001]");
        area.AcceptItemCommand.Execute(phone);

        Assert.True(phone.IsAccepted);
        Assert.Equal("Gọi 0912 345 678 hoặc 0912 345 678, mail [ Email_001 ].", Plain(area));
        Assert.Equal(2, area.RestoredCount);
        Assert.Equal(1, area.PendingCount);
        Assert.Equal("1 chưa duyệt · 1 sẽ thay · 0 giữ nguyên", area.ReviewCountsText);

        // Clicking the same button again takes the choice back.
        area.AcceptItemCommand.Execute(phone);
        Assert.True(phone.IsPending);
        Assert.Equal("Gọi 0912 345 678 hoặc SDT_001, mail [ Email_001 ].", Plain(area));
    }

    [Fact]
    public async Task RestoreArea_SkippingABentCode_KeepsItAsTheAIWroteItAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(Original);
        await AnswerAsync(viewModel, "Mail [ Email_001 ].");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        RestoreFuzzyItemViewModel email = Assert.Single(area.Items);

        area.SkipItemCommand.Execute(email);

        Assert.True(email.IsSkipped);
        Assert.Equal("Mail [ Email_001 ].", Plain(area));
        Assert.Equal(1, area.PendingCount);
        Assert.Equal("0 chưa duyệt · 0 sẽ thay · 1 giữ nguyên", area.ReviewCountsText);
    }

    [Fact]
    public async Task RestoreArea_AcceptAll_RestoresEveryBentCodeAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(Original);
        await AnswerAsync(viewModel, "Gọi sdt_001 hoặc [ Email_001 ], cc EMAIL 002.");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.Equal(3, area.Items.Count);

        area.AcceptAllCommand.Execute(null);

        Assert.Equal("Gọi 0912 345 678 hoặc an@example.com, cc ketoan@example.com.", Plain(area));
        Assert.Equal(3, area.RestoredCount);
        Assert.Equal(0, area.PendingCount);
        Assert.All(area.Items, static item => Assert.True(item.IsAccepted));
    }

    [Fact]
    public async Task RestoreArea_UnknownCode_IsListedAsACodeOnlyAndLeftAloneAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync(Original);

        await AnswerAsync(viewModel, "Số [SĐT_099] chưa rõ, còn [SĐT_001] là của khách.");

        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.Equal(1, area.UnknownCount);
        Assert.Equal("1 mã lạ, giữ nguyên", area.UnknownText);
        Assert.True(area.HasUnknown);
        Assert.Equal("Số [SĐT_099] chưa rõ, còn 0912 345 678 là của khách.", Plain(area));
        Assert.DoesNotContain(area.Items, static item => item.Pseudonym == "[SĐT_099]");
    }

    [Fact]
    public async Task RestoreArea_TheSessionGrows_TheAnswerIsRestoredAgainAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi [SĐT_001], còn [SĐT_002] thì sao?");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.Equal(1, area.RestoredCount);
        Assert.Equal(1, area.UnknownCount);

        // A second phone is cleaned: the answer has a code for it now.
        await viewModel.TypeAsync("Gọi 0912 345 678 và 0987 654 321");

        Assert.Equal(2, area.CodeCount);
        Assert.Equal(2, area.RestoredCount);
        Assert.Equal(0, area.UnknownCount);
        Assert.Equal("Gọi 0912 345 678, còn 0987 654 321 thì sao?", Plain(area));
    }

    [Fact]
    public async Task RestoreArea_TheSessionGrows_TheDecisionsOnBentCodesStandAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi SDT_001 nhé.");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        area.AcceptAllCommand.Execute(null);
        Assert.Equal("Gọi 0912 345 678 nhé.", Plain(area));

        await viewModel.TypeAsync("Gọi 0912 345 678 và 0987 654 321");

        Assert.Equal("Gọi 0912 345 678 nhé.", Plain(area));
        Assert.True(Assert.Single(area.Items).IsAccepted);
    }

    [Fact]
    public async Task RestoreArea_ANewAnswer_StartsWithoutOldDecisionsAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi SDT_001 nhé.");
        viewModel.RestoreArea.AcceptAllCommand.Execute(null);

        await AnswerAsync(viewModel, "Gọi SDT_001 nhé!");

        Assert.True(Assert.Single(viewModel.RestoreArea.Items).IsPending);
        Assert.Equal("Gọi SDT_001 nhé!", Plain(viewModel.RestoreArea));
    }

    [Fact]
    public async Task RestoreArea_HideValues_ShowsBulletsOfTheSameLengthAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi [SĐT_001] nhé");
        PasteRestoreViewModel area = viewModel.RestoreArea;

        area.ToggleHideValuesCommand.Execute(null);

        Assert.True(area.HideValues);
        Assert.Equal("Gọi •••• ••• ••• nhé", Plain(area));
        Assert.Equal(Strings.Restore_Review_ShowValues_Button, area.HideValuesText);

        area.ToggleHideValuesCommand.Execute(null);
        Assert.Equal("Gọi 0912 345 678 nhé", Plain(area));
    }

    [Fact]
    public async Task RestoreArea_HideValues_StartsFromTheSettingAsync()
    {
        PasteTextViewModel viewModel = Create(new FakeSettingsService(AppSettings.Default with { HideValuesInReview = true }));

        Assert.True(viewModel.RestoreArea.HideValues);
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi [SĐT_001]");
        Assert.DoesNotContain("0912", Plain(viewModel.RestoreArea), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreArea_Copy_PutsTheRestoredAnswerOnTheClipboardAsync()
    {
        var clipboard = new FakeClipboardService();
        PasteTextViewModel viewModel = Create(clipboard: clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.False(area.CopyCommand.CanExecute(null));

        await AnswerAsync(viewModel, "Gọi [SĐT_001] nhé");
        Assert.True(area.CopyCommand.CanExecute(null));
        await area.CopyCommand.ExecuteAsync(null);

        Assert.Equal("Gọi 0912 345 678 nhé", clipboard.Text);
        Assert.Equal(Strings.Restore_Text_Copied_Text, area.Notice);
        Assert.False(area.IsNoticeError);

        // Hidden values are only on the screen: the copy still has the real values.
        area.ToggleHideValuesCommand.Execute(null);
        clipboard.Text = null;
        await area.CopyCommand.ExecuteAsync(null);
        Assert.Equal("Gọi 0912 345 678 nhé", clipboard.Text);
    }

    [Fact]
    public async Task RestoreArea_Copy_WhenTheClipboardFails_ShowsAnErrorAsync()
    {
        var clipboard = new FakeClipboardService();
        PasteTextViewModel viewModel = Create(clipboard: clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi [SĐT_001]");

        clipboard.Fails = true;
        await viewModel.RestoreArea.CopyCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Restore_Text_CopyFailed_Text, viewModel.RestoreArea.Notice);
        Assert.True(viewModel.RestoreArea.IsNoticeError);
    }

    [Fact]
    public async Task RestoreArea_Paste_TakesTheAnswerFromTheClipboardAsync()
    {
        var clipboard = new FakeClipboardService { Text = "Gọi [SĐT_001] nhé" };
        PasteTextViewModel viewModel = Create(clipboard: clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");

        await viewModel.RestoreArea.PasteCommand.ExecuteAsync(null);
        await viewModel.WhenRestoredAsync();

        Assert.Equal("Gọi [SĐT_001] nhé", viewModel.RestoreArea.AnswerInput);
        Assert.Equal("Gọi 0912 345 678 nhé", Plain(viewModel.RestoreArea));

        clipboard.Fails = true;
        await viewModel.RestoreArea.PasteCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Restore_Text_PasteFailed_Text, viewModel.RestoreArea.Notice);
        Assert.True(viewModel.RestoreArea.IsNoticeError);
    }

    [Fact]
    public async Task RestoreArea_ClearingTheAnswer_EmptiesTheOutputAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi [SĐT_001] nhé");

        viewModel.RestoreArea.ClearCommand.Execute(null);
        await viewModel.WhenRestoredAsync();

        Assert.False(viewModel.RestoreArea.HasOutput);
        Assert.Empty(viewModel.RestoreArea.Pieces);
        Assert.False(viewModel.RestoreArea.CopyCommand.CanExecute(null));
        Assert.True(viewModel.RestoreArea.HasCodes);
    }

    [Fact]
    public async Task StartOver_ClearsTheRestoreAreaAndForgetsTheCodesAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await AnswerAsync(viewModel, "Gọi SDT_001 và [SĐT_001]");
        PasteRestoreViewModel area = viewModel.RestoreArea;
        Assert.NotEmpty(area.Items);

        await viewModel.StartOverCommand.ExecuteAsync(null);
        await viewModel.WhenRestoredAsync();

        Assert.Equal(string.Empty, area.AnswerInput);
        Assert.False(area.HasOutput);
        Assert.Empty(area.Items);
        Assert.Empty(area.Pieces);
        Assert.False(area.HasItems);
        Assert.Equal(0, area.RestoredCount);

        // The same text is cleaned again after the reset: it has fresh numbering, and the area works with the new session.
        Assert.Equal(1, area.CodeCount);
        await AnswerAsync(viewModel, "[SĐT_001]");
        Assert.Equal("0912 345 678", Plain(area));
    }

    [Fact]
    public async Task StartOver_WithAnEmptyInput_LeavesNoCodesAsync()
    {
        PasteTextViewModel viewModel = Create();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await viewModel.TypeAsync(string.Empty);
        Assert.Equal(1, viewModel.RestoreArea.CodeCount);

        await viewModel.StartOverCommand.ExecuteAsync(null);
        await viewModel.WhenRestoredAsync();

        Assert.Equal(0, viewModel.RestoreArea.CodeCount);
        Assert.True(viewModel.RestoreArea.HasNoCodes);
        await AnswerAsync(viewModel, "[SĐT_001]");
        Assert.Equal(0, viewModel.RestoreArea.RestoredCount);
        Assert.Equal("[SĐT_001]", Plain(viewModel.RestoreArea));
    }

    [Fact]
    public async Task RestoreArea_NeverLogsTheAnswerOrAValueAsync()
    {
        var logger = new ListLogger();
        var viewModel = new PasteTextViewModel(
            new FakeClipboardService(),
            new FakeNavigationService(),
            new FakeActiveProfileService(DefaultProfile.Create("Test")),
            new FakeSettingsService(AppSettings.Default),
            logger,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(20));
        await viewModel.TypeAsync("Gọi 0912 345 678, mail an@example.com");
        await AnswerAsync(viewModel, "Gọi [SĐT_001] hoặc SDT_001, mail [EMAIL_001], [SĐT_099]");
        viewModel.RestoreArea.AcceptAllCommand.Execute(null);

        string log = string.Join('\n', logger.Messages);
        Assert.NotEmpty(logger.Messages);
        Assert.DoesNotContain("0912", log, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", log, StringComparison.Ordinal);
        Assert.DoesNotContain("SDT_001", log, StringComparison.Ordinal);
        Assert.DoesNotContain("SĐT_099", log, StringComparison.Ordinal);
    }

    private sealed class ListLogger : ILogger<PasteTextViewModel>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
            if (exception is not null)
            {
                Messages.Add(exception.ToString());
            }
        }
    }
}
