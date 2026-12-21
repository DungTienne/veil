using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.Tests.ViewModels;

/// <summary>Shared test data and the factory of the view model under test. All values are made up.</summary>
internal static class PasteTextTestData
{
    /// <summary>The sample text of mockups/paste-text.html (without the custom rule).</summary>
    public const string SampleText =
        "Chào anh, em gửi danh sách khách hàng cần gọi lại tuần này:\n\n"
        + "1. Chị Nguyễn Thu Hà - SĐT 0912 345 678, email nguyen.thu.ha@gmail.com. Khách cũ của Công ty TNHH Minh Phát, cần xác minh lại CCCD 001095012345.\n"
        + "2. Anh Trần Minh Quân - +84 987 654 321, phụ trách kế toán bên đối tác (ketoan@minhphat.com.vn).\n\n"
        + "Nếu khách hỏi thì cho số tổng đài 1900 6868 nhé.";

    /// <summary>The sample text after cleaning with the default profile.</summary>
    public const string SampleCleaned =
        "Chào anh, em gửi danh sách khách hàng cần gọi lại tuần này:\n\n"
        + "1. Chị Nguyễn Thu Hà - SĐT [SĐT_001], email [EMAIL_001]. Khách cũ của Công ty TNHH Minh Phát, cần xác minh lại CCCD ************.\n"
        + "2. Anh Trần Minh Quân - [SĐT_002], phụ trách kế toán bên đối tác ([EMAIL_002]).\n\n"
        + "Nếu khách hỏi thì cho số tổng đài 1900 6868 nhé.";

    /// <summary>The default profile with the hotline of the sample text on the allowlist, as in the mockup.</summary>
    public static Profile MockupProfile() =>
        DefaultProfile.Create("Test") with { Allowlist = [new AllowlistEntry("1900 6868")] };

    /// <summary>Creates a view model with a zero debounce, a short notice duration and fakes.</summary>
    public static PasteTextViewModel CreateViewModel(
        FakeClipboardService? clipboard = null,
        FakeNavigationService? navigation = null,
        Profile? profile = null,
        TimeSpan? debounce = null,
        TimeSpan? copiedNoticeDuration = null,
        FakeActiveProfileService? profiles = null,
        FakeSettingsService? settings = null) =>
        new(
            clipboard ?? new FakeClipboardService(),
            navigation ?? new FakeNavigationService(),
            profiles ?? new FakeActiveProfileService(profile ?? DefaultProfile.Create("Test")),
            settings ?? WithoutRestore(),
            NullLogger<PasteTextViewModel>.Instance,
            debounce ?? TimeSpan.Zero,
            copiedNoticeDuration ?? TimeSpan.FromMilliseconds(20));

    /// <summary>The settings of most tests of the page: "allow restore" off, so the rules of the profile decide (the method of each rule shows).</summary>
    public static FakeSettingsService WithoutRestore() => new(AppSettings.Default with { PasteRestoreEnabled = false });

    /// <summary>Types a text into the view model and waits until it has been cleaned and the restore area has caught up.</summary>
    public static async Task TypeAsync(this PasteTextViewModel viewModel, string text)
    {
        viewModel.InputText = text;
        await viewModel.WhenCleanedAsync();
        await viewModel.WhenRestoredAsync();
    }

    /// <summary>Gets the text of the replacements in order.</summary>
    public static string[] Replacements(this PasteTextViewModel viewModel) =>
        [.. viewModel.OutputPieces.Where(piece => piece.IsReplacement).Select(piece => piece.Text)];

    /// <summary>Creates a keyword rule that replaces the keywords with a numbered pseudonym.</summary>
    public static KeywordRule KeywordPseudonymRule(string id, string name, params string[] keywords) =>
        new(id, name, Enabled: true, new RedactionOptions(RedactionMethod.Pseudonym, name.ToUpperInvariant().Replace(' ', '_')), keywords);
}
