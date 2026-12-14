using Veil.App.Services;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The profile in use changed somewhere else (rules screen, paste text page, review): the page keeps its results and says so.</summary>
public sealed class CleanFilesViewModelStaleTests : IDisposable
{
    private readonly CleanFilesHarness _harness = new();

    private CleanFilesViewModel ViewModel => _harness.ViewModel;

    private ActiveProfileService Service => _harness.ActiveProfile;

    public void Dispose() => _harness.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Profile WithCustomRule(Profile profile) =>
        profile with { Rules = [.. profile.Rules, PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát")] };

    [Fact]
    public async Task Edited_WithResults_KeepsThemAndMarksTheProfileAsStaleAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        Assert.False(ViewModel.IsProfileStale);
        Assert.False(ViewModel.RescanCommand.CanExecute(null));

        await Service.UpdateAsync(WithCustomRule, Token);

        Assert.True(ViewModel.IsProfileStale);
        Assert.True(ViewModel.RescanCommand.CanExecute(null));
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Single(_harness.Handler.Opened);
        Assert.Empty(_harness.Dialogs.Questions);
        Assert.Equal(1, ViewModel.CustomRuleCount);
    }

    [Fact]
    public async Task Edited_NothingScannedYet_IsNotStaleAndFilesAddedLaterUseTheNewProfileAsync()
    {
        await _harness.StartAsync();

        await Service.UpdateAsync(WithCustomRule, Token);
        await _harness.AddAndScanAsync("a.docx");

        Assert.False(ViewModel.IsProfileStale);
        Assert.Single(ViewModel.ScanProfile.Rules.OfType<KeywordRule>());
        Assert.True(_harness.Item("a.docx").IsOk);
    }

    [Fact]
    public async Task Edited_FilesAddedAfterwards_UseTheNewProfileWithoutScanningTheOldOnesAgainAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        await Service.UpdateAsync(WithCustomRule, Token);

        await _harness.AddAndScanAsync("b.docx");

        Assert.True(ViewModel.IsProfileStale);
        Assert.Equal(["a.docx", "b.docx"], _harness.Handler.Opened);
        Assert.Single(ViewModel.ScanProfile.Rules.OfType<KeywordRule>());
    }

    [Fact]
    public async Task Edited_FromTheReview_DoesNotMarkTheScanAsStaleAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");

        await Service.UpdateAsync(
            profile => profile with { Allowlist = [new AllowlistEntry("x")] },
            ProfileChangeOrigin.Review,
            profileName: null,
            Token);

        Assert.False(ViewModel.IsProfileStale);
    }

    [Fact]
    public async Task Rescan_ScansEveryFileAgainWithTheNewProfileAndClearsTheMarkAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.SetContent("a.docx", phones: 1, emails: 0);
        await _harness.AddAndScanAsync("a.docx");
        ViewModel.ReviewCommand.Execute(null);
        ReviewViewModel review = ViewModel.ActiveReview!;
        await Service.UpdateAsync(WithCustomRule, Token);

        await ViewModel.RescanCommand.ExecuteAsync(null);
        await _harness.WaitForScanAsync();

        Assert.False(ViewModel.IsProfileStale);
        Assert.False(ViewModel.RescanCommand.CanExecute(null));
        Assert.Equal(["a.docx", "a.docx"], _harness.Handler.Opened);
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Null(ViewModel.ActiveReview);
        Assert.NotNull(review);
        Assert.Empty(_harness.Dialogs.Questions);
    }

    [Fact]
    public async Task Edited_TheReviewOpenedBefore_KeepsItsProfileUntilRescanAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ViewModel.ReviewCommand.Execute(null);
        ReviewViewModel review = ViewModel.ActiveReview!;

        await Service.UpdateAsync(WithCustomRule, Token);

        Assert.Same(review, ViewModel.ActiveReview);
        Assert.Empty(review.Profile.Rules.OfType<KeywordRule>());
    }

    [Fact]
    public async Task ClearList_ClearsTheStaleMarkAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        await Service.UpdateAsync(WithCustomRule, Token);

        ViewModel.ClearListCommand.Execute(null);
        await ViewModel.WhenRecentLoadedAsync();

        Assert.False(ViewModel.IsProfileStale);
    }

    [Fact]
    public async Task Renamed_ShowsTheNewNameInTheListAsync()
    {
        await _harness.StartAsync();

        await Service.RenameAsync("Công việc", Token);

        Assert.Equal("Công việc", ViewModel.SelectedProfileName);
        Assert.Equal("Công việc", ViewModel.ProfileName);
        Assert.Equal(["Công việc"], ViewModel.Profiles);
        Assert.False(ViewModel.IsProfileStale);
    }

    [Fact]
    public async Task SelectedElsewhere_NoResults_SwitchesWithoutAskingAsync()
    {
        await _harness.StartAsync();
        await Service.CreateAsync("Khác", Token);
        await ViewModel.WhenProfileChangedAsync();

        Assert.Empty(_harness.Dialogs.Questions);
        Assert.Equal("Khác", ViewModel.SelectedProfileName);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.Equal(["Khác", "Mặc định"], ViewModel.Profiles);
        Assert.False(ViewModel.IsProfileStale);
    }

    [Fact]
    public async Task SelectedElsewhere_WithResults_AsksAndScansAgainWhenAcceptedAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");

        await Service.CreateAsync("Khác", Token);
        await ViewModel.WhenProfileChangedAsync();
        await _harness.WaitForScanAsync();

        (_, string message, _, _) = Assert.Single(_harness.Dialogs.Questions);
        Assert.Equal("Quét lại 1 file với bộ quy tắc \"Khác\"? Kết quả quét hiện tại sẽ bị bỏ.", message);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.False(ViewModel.IsProfileStale);
        Assert.Equal(["a.docx", "a.docx"], _harness.Handler.Opened);
    }

    [Fact]
    public async Task SelectedElsewhere_WithResults_Declined_KeepsTheResultsAndMarksThemAsOldAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        _harness.Dialogs.Answer = false;

        await Service.CreateAsync("Khác", Token);
        await ViewModel.WhenProfileChangedAsync();

        // The choice is global, so it stays; the page keeps what it scanned and says that it is old.
        Assert.Single(_harness.Dialogs.Questions);
        Assert.True(ViewModel.IsProfileStale);
        Assert.Equal("Khác", Service.Current.Name);
        Assert.Equal("Khác", ViewModel.SelectedProfileName);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Single(_harness.Handler.Opened);
        Assert.Equal("Khác", (await _harness.Settings.LoadAsync(Token)).LastProfileName);
    }

    [Fact]
    public async Task SelectProfile_FromThePage_IsNotAskedAboutTwiceAsync()
    {
        await _harness.StartAsync();
        await Service.CreateAsync("Khác", Token);
        await ViewModel.WhenProfileChangedAsync();
        await Service.SelectAsync("Mặc định", Token);
        await ViewModel.WhenProfileChangedAsync();
        await _harness.AddAndScanAsync("a.docx");

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();
        await _harness.WaitForScanAsync();

        Assert.Single(_harness.Dialogs.Questions);
        Assert.Equal("Khác", Service.Current.Name);
        Assert.Equal(["a.docx", "a.docx"], _harness.Handler.Opened);
        Assert.False(ViewModel.IsProfileStale);
    }

    [Fact]
    public async Task Dispose_StopsListeningToTheProfileInUseAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ViewModel.Dispose();

        await Service.UpdateAsync(WithCustomRule, Token);

        Assert.False(ViewModel.IsProfileStale);
    }
}
