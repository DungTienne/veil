using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class PasteTextViewModelTests
{
    [Fact]
    public async Task InputText_MockupSample_ProducesPiecesAndChipsAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel(profile: PasteTextTestData.MockupProfile());

        await viewModel.TypeAsync(PasteTextTestData.SampleText);

        Assert.True(viewModel.HasOutput);
        Assert.Equal(
            ["[SĐT_001]", "[EMAIL_001]", "************", "[SĐT_002]", "[EMAIL_002]"],
            viewModel.Replacements());
        Assert.Equal(PasteTextTestData.SampleCleaned, string.Concat(viewModel.OutputPieces.Select(piece => piece.Text)));
        Assert.Equal(
            [FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId, FindingKind.Phone, FindingKind.Email],
            viewModel.OutputPieces.Where(piece => piece.IsReplacement).Select(piece => piece.Kind!.Value));
        Assert.All(viewModel.OutputPieces.Where(piece => !piece.IsReplacement), piece => Assert.Null(piece.Kind));
        Assert.Equal(["2 SĐT", "2 email", "1 CCCD"], viewModel.KindChips.Select(chip => chip.Text));
        Assert.Equal(
            [FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId],
            viewModel.KindChips.Select(chip => chip.Kind));
        Assert.Equal("1900 6868 nằm trong danh sách ngoại lệ", viewModel.AllowlistNote);
        Assert.Null(viewModel.RuleWarning);
        Assert.False(viewModel.HasRuleWarning);
    }

    [Fact]
    public async Task InputText_NewKinds_GetChipsInTheOrderOfTheKindsAndTheColorOfTheirCategoryAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        await viewModel.TypeAsync("STK 0123456789012 tại Vietcombank. Khách hàng thanh toán bằng một thẻ khác, số thẻ 4111 1111 1111 1111. Cấu hình máy chủ IP 192.168.1.10 xong, mật khẩu: Abc12345xyz, MST 0100109106.");

        Assert.Equal(["1 MST", "1 STK", "1 số thẻ", "1 IP", "1 bí mật"], viewModel.KindChips.Select(chip => chip.Text));
        Assert.Equal(
            [FindingCategory.Identity, FindingCategory.Finance, FindingCategory.Finance, FindingCategory.Other, FindingCategory.Other],
            viewModel.KindChips.Select(chip => chip.Category));
        Assert.Equal(["receipt", "building_bank", "payment", "globe", "key"], viewModel.KindChips.Select(chip => chip.IconName));
    }

    [Fact]
    public void NewViewModel_HasNoOutputAndCopyIsDisabled()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        Assert.False(viewModel.HasOutput);
        Assert.Empty(viewModel.OutputPieces);
        Assert.Empty(viewModel.KindChips);
        Assert.False(viewModel.CopyCommand.CanExecute(null));
        Assert.False(viewModel.IsCopiedNoticeVisible);
    }

    [Fact]
    public async Task InputText_Empty_ClearsOutputAndDisablesCopyAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        Assert.True(viewModel.CopyCommand.CanExecute(null));

        await viewModel.TypeAsync(string.Empty);

        Assert.False(viewModel.HasOutput);
        Assert.Empty(viewModel.OutputPieces);
        Assert.Empty(viewModel.KindChips);
        Assert.Null(viewModel.AllowlistNote);
        Assert.False(viewModel.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task InputText_OnlyWhitespace_HasNoOutputAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        await viewModel.TypeAsync("   \n  ");

        Assert.False(viewModel.HasOutput);
        Assert.Empty(viewModel.OutputPieces);
    }

    [Fact]
    public async Task InputText_NoSensitiveData_ShowsTextUnchangedWithoutChipsAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        await viewModel.TypeAsync("Xin chào, hẹn gặp lại.");

        Assert.True(viewModel.HasOutput);
        var piece = Assert.Single(viewModel.OutputPieces);
        Assert.Equal("Xin chào, hẹn gặp lại.", piece.Text);
        Assert.False(piece.IsReplacement);
        Assert.Empty(viewModel.KindChips);
    }

    [Fact]
    public async Task StartOver_RestartsNumberingFromOneAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await viewModel.TypeAsync("Gọi 0987 654 321");
        Assert.Equal(["[SĐT_002]"], viewModel.Replacements());

        await viewModel.StartOverCommand.ExecuteAsync(null);

        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
        Assert.Equal("Gọi [SĐT_001]", string.Concat(viewModel.OutputPieces.Select(piece => piece.Text)));
    }

    [Fact]
    public async Task StartOver_WithEmptyInput_StillResetsForTheNextTextAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await viewModel.TypeAsync(string.Empty);

        await viewModel.StartOverCommand.ExecuteAsync(null);
        await viewModel.TypeAsync("Gọi 0987 654 321");

        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task Clear_KeepsPseudonymsOfTheSessionAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();
        await viewModel.TypeAsync("Gọi 0912 345 678");

        viewModel.ClearCommand.Execute(null);
        await viewModel.WhenCleanedAsync();
        Assert.Equal(string.Empty, viewModel.InputText);
        Assert.False(viewModel.HasOutput);

        await viewModel.TypeAsync("Gọi 0987 654 321, rồi 0912 345 678");

        Assert.Equal(["[SĐT_002]", "[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task Copy_WritesCleanedTextToClipboardAndShowsNoticeAsync()
    {
        var clipboard = new FakeClipboardService();
        var viewModel = PasteTextTestData.CreateViewModel(clipboard, profile: PasteTextTestData.MockupProfile());
        await viewModel.TypeAsync(PasteTextTestData.SampleText);

        await viewModel.CopyCommand.ExecuteAsync(null);

        Assert.Equal(PasteTextTestData.SampleCleaned, clipboard.Text);
        Assert.Equal(1, clipboard.SetCount);
        Assert.True(viewModel.IsCopiedNoticeVisible);
    }

    [Fact]
    public async Task Copy_NoticeHidesAfterItsDurationAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel(copiedNoticeDuration: TimeSpan.FromMilliseconds(10));
        await viewModel.TypeAsync("Gọi 0912 345 678");

        await viewModel.CopyCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsCopiedNoticeVisible);
        await viewModel.WhenNoticeHiddenAsync();

        Assert.False(viewModel.IsCopiedNoticeVisible);
    }

    [Fact]
    public async Task Copy_NoticeHidesWhenTheOutputChangesAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel(copiedNoticeDuration: TimeSpan.FromMinutes(5));
        await viewModel.TypeAsync("Gọi 0912 345 678");
        await viewModel.CopyCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsCopiedNoticeVisible);

        await viewModel.TypeAsync("Gọi 0987 654 321");

        Assert.False(viewModel.IsCopiedNoticeVisible);
    }

    [Fact]
    public async Task Copy_ClipboardFails_ShowsNoNoticeAsync()
    {
        var clipboard = new FakeClipboardService { Fails = true };
        var viewModel = PasteTextTestData.CreateViewModel(clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");

        await viewModel.CopyCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsCopiedNoticeVisible);
    }

    [Fact]
    public async Task Paste_PutsClipboardTextIntoInputAndCleansItAsync()
    {
        var clipboard = new FakeClipboardService { Text = "Liên hệ ketoan@minhphat.com.vn" };
        var viewModel = PasteTextTestData.CreateViewModel(clipboard);

        await viewModel.PasteCommand.ExecuteAsync(null);
        await viewModel.WhenCleanedAsync();

        Assert.Equal("Liên hệ ketoan@minhphat.com.vn", viewModel.InputText);
        Assert.Equal(["[EMAIL_001]"], viewModel.Replacements());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Paste_EmptyClipboard_KeepsTheInputAsync(string? clipboardText)
    {
        var clipboard = new FakeClipboardService { Text = clipboardText };
        var viewModel = PasteTextTestData.CreateViewModel(clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");

        await viewModel.PasteCommand.ExecuteAsync(null);

        Assert.Equal("Gọi 0912 345 678", viewModel.InputText);
        Assert.True(viewModel.HasOutput);
    }

    [Fact]
    public async Task Paste_ClipboardFails_KeepsTheInputAsync()
    {
        var clipboard = new FakeClipboardService { Text = "x", Fails = true };
        var viewModel = PasteTextTestData.CreateViewModel(clipboard);
        await viewModel.TypeAsync("Gọi 0912 345 678");

        await viewModel.PasteCommand.ExecuteAsync(null);

        Assert.Equal("Gọi 0912 345 678", viewModel.InputText);
    }

    [Fact]
    public async Task InputText_ChangedQuickly_ShowsOnlyTheLastResultAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        viewModel.InputText = "Gọi";
        viewModel.InputText = "Gọi 0912";
        viewModel.InputText = "Gọi 0912 345 678, email ketoan@minhphat.com.vn";
        await viewModel.WhenCleanedAsync();

        Assert.Equal(["[SĐT_001]", "[EMAIL_001]"], viewModel.Replacements());
        Assert.Equal("Gọi [SĐT_001], email [EMAIL_001]", string.Concat(viewModel.OutputPieces.Select(piece => piece.Text)));
    }

    [Fact]
    public async Task InputText_ChangedToEmptyWhileCleaning_StaysEmptyAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        viewModel.InputText = PasteTextTestData.SampleText;
        var firstRun = viewModel.WhenCleanedAsync();
        viewModel.InputText = string.Empty;
        await firstRun;
        await viewModel.WhenCleanedAsync();

        Assert.False(viewModel.HasOutput);
        Assert.Empty(viewModel.OutputPieces);
    }

    [Fact]
    public async Task CleanNow_DoesNotWaitForTheDebounceAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel(debounce: TimeSpan.FromMinutes(10));
        viewModel.InputText = "Gọi 0912 345 678";
        Assert.False(viewModel.HasOutput);

        await viewModel.CleanNowCommand.ExecuteAsync(null);

        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task InputText_WithDebounce_NothingIsShownBeforeItElapsesAsync()
    {
        var viewModel = PasteTextTestData.CreateViewModel(debounce: TimeSpan.FromMinutes(10));

        viewModel.InputText = "Gọi 0912 345 678";
        await Task.Yield();

        Assert.False(viewModel.HasOutput);
        await viewModel.CleanNowCommand.ExecuteAsync(null);
    }

    [Theory]
    [InlineData("", "0 ký tự")]
    [InlineData("abc", "3 ký tự")]
    [InlineData("Chào anh\nem gửi", "15 ký tự")]
    public void CharacterCountText_CountsCharacters(string text, string expected)
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        viewModel.InputText = text;

        Assert.Equal(expected, viewModel.CharacterCountText);
    }

    [Fact]
    public void CharacterCountText_MockupSample_CountsEveryCharacter()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        viewModel.InputText = PasteTextTestData.SampleText;

        Assert.Equal($"{PasteTextTestData.SampleText.Length} ký tự", viewModel.CharacterCountText);
    }

    [Fact]
    public void OpenRules_NavigatesToTheRulesPage()
    {
        var navigation = new FakeNavigationService();
        var viewModel = PasteTextTestData.CreateViewModel(navigation: navigation);

        viewModel.OpenRulesCommand.Execute(null);

        Assert.Equal([NavKey.Rules], navigation.Requests);
    }

    [Fact]
    public void Profile_IsTheDefaultOneWithASummary()
    {
        var viewModel = PasteTextTestData.CreateViewModel();

        Assert.Equal("Test", viewModel.ProfileName);
        Assert.Equal(ProfileSummaryFormatterTests.DefaultSummary, viewModel.ProfileSummary);
    }

    [Fact]
    public async Task KindChips_CustomRule_IsNamedAfterTheRuleAsync()
    {
        var profile = DefaultProfile.Create("Test") with
        {
            Rules = [.. DefaultProfile.Create("Test").Rules, PasteTextTestData.KeywordPseudonymRule("custom.1", "Tên KH", "Minh Phát")],
        };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync("Công ty Minh Phát gọi 0912 345 678, Minh Phát đã trả lời.");

        Assert.Equal(["1 SĐT", "2 Tên KH"], viewModel.KindChips.Select(chip => chip.Text));
        Assert.True(viewModel.KindChips[1].IsCustom);
        Assert.Equal("tag", viewModel.KindChips[1].IconName);
    }

    [Fact]
    public async Task AllowlistNote_FewValues_ListsThemAsync()
    {
        var profile = DefaultProfile.Create("Test") with { Allowlist = [new AllowlistEntry("0912 345 678")] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync("Tổng đài 0912 345 678, khách 0987 654 321.");

        Assert.Equal("0912 345 678 nằm trong danh sách ngoại lệ", viewModel.AllowlistNote);
        Assert.True(viewModel.HasAllowlistNote);
        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task AllowlistNote_ManyValues_ShowsTheCountAsync()
    {
        string[] allowed = ["0912 345 678", "0987 654 321", "0933 111 222", "0944 333 444", "0955 666 777"];
        var profile = DefaultProfile.Create("Test") with { Allowlist = [.. allowed.Select(value => new AllowlistEntry(value))] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync(string.Join(", ", allowed) + ", " + string.Join(", ", allowed.Take(2)));

        Assert.Equal("5 giá trị nằm trong danh sách ngoại lệ", viewModel.AllowlistNote);
    }

    [Fact]
    public async Task AllowlistNote_ThreeValues_ListsThemAllAsync()
    {
        string[] allowed = ["0912 345 678", "0987 654 321", "0933 111 222"];
        var profile = DefaultProfile.Create("Test") with { Allowlist = [.. allowed.Select(value => new AllowlistEntry(value))] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync(string.Join(", ", allowed));

        Assert.Equal("0912 345 678, 0987 654 321, 0933 111 222 nằm trong danh sách ngoại lệ", viewModel.AllowlistNote);
    }

    [Fact]
    public async Task RuleWarning_InvalidRule_NamesTheRuleAsync()
    {
        var invalid = new PatternRule("custom.bad", "Mã lỗi", Enabled: true, new RedactionOptions(RedactionMethod.MaskAll), "(", IsRegex: true);
        var profile = DefaultProfile.Create("Test") with { Rules = [.. DefaultProfile.Create("Test").Rules, invalid] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync("Gọi 0912 345 678");

        Assert.Equal("Quy tắc không hợp lệ, đã bỏ qua: Mã lỗi.", viewModel.RuleWarning);
        Assert.True(viewModel.HasRuleWarning);
        Assert.Equal(["[SĐT_001]"], viewModel.Replacements());
    }

    [Fact]
    public async Task RuleWarning_RuleTimedOut_NamesTheRuleAsync()
    {
        // Catastrophic backtracking on a long run of "a" followed by "!" exceeds the regex timeout of the scanner.
        var slow = new PatternRule("custom.slow", "Mẫu chậm", Enabled: true, new RedactionOptions(RedactionMethod.MaskAll), "(a+)+$", IsRegex: true);
        var profile = DefaultProfile.Create("Test") with { Rules = [.. DefaultProfile.Create("Test").Rules, slow] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);

        await viewModel.TypeAsync(new string('a', 60) + "!");

        Assert.Equal("Quy tắc chạy quá thời gian, kết quả có thể thiếu: Mẫu chậm.", viewModel.RuleWarning);
    }

    [Fact]
    public async Task RuleWarning_ClearsOnTheNextCleanWithoutProblemsAsync()
    {
        var invalid = new PatternRule("custom.bad", "Mã lỗi", Enabled: true, new RedactionOptions(RedactionMethod.MaskAll), "(", IsRegex: true);
        var profile = DefaultProfile.Create("Test") with { Rules = [.. DefaultProfile.Create("Test").Rules, invalid] };
        var viewModel = PasteTextTestData.CreateViewModel(profile: profile);
        await viewModel.TypeAsync("Gọi 0912 345 678");
        Assert.NotNull(viewModel.RuleWarning);

        await viewModel.TypeAsync(string.Empty);

        Assert.Null(viewModel.RuleWarning);
    }
}
