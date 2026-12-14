using Veil.App.ViewModels;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The review as a step of the clean files page: when it can be opened, when it is kept and when it is dropped.</summary>
public sealed class CleanFilesViewModelReviewTests : IDisposable
{
    private readonly CleanFilesHarness _harness = new();

    private CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    private async Task<ReviewViewModel> OpenReviewAsync()
    {
        ViewModel.ReviewCommand.Execute(null);
        ReviewViewModel review = ViewModel.ActiveReview!;
        await review.LoadAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await review.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return review;
    }

    [Fact]
    public async Task Review_NothingScannedYet_IsDisabledAsync()
    {
        await _harness.StartAsync();

        Assert.False(ViewModel.CanReview);
        Assert.False(ViewModel.ReviewCommand.CanExecute(null));
        Assert.Null(ViewModel.ActiveReview);
        Assert.False(ViewModel.IsReviewing);
    }

    [Fact]
    public async Task Review_AfterAFileIsScanned_OpensTheReviewOfThatFileAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.SetContent("a.docx", phones: 2, emails: 1);
        await _harness.AddAndScanAsync("a.docx");

        Assert.True(ViewModel.CanReview);
        Assert.True(ViewModel.ReviewCommand.CanExecute(null));

        ReviewViewModel review = await OpenReviewAsync();

        Assert.True(ViewModel.IsReviewing);
        Assert.Equal(["Tất cả file", "a.docx"], review.Files.Select(file => file.FileName));
        Assert.Equal(3, review.AllGroups.Count);
        Assert.Equal(ViewModel.ScanProfile.Name, review.ProfileName);
    }

    [Fact]
    public async Task Review_FileFinishedWhileOthersRun_CanBeReviewedAlreadyAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("b.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        Assert.True(ViewModel.IsScanning);
        Assert.True(ViewModel.CanReview);

        ViewModel.ReviewCommand.Execute(null);
        ReviewViewModel review = ViewModel.ActiveReview!;
        await review.LoadAsync();
        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.Equal(1, review.PendingFileCount);
        Assert.Equal(["Tất cả file", "a.docx"], review.Files.Select(file => file.FileName));

        await review.AddPendingFilesCommand.ExecuteAsync(null);

        Assert.Equal(["Tất cả file", "a.docx", "b.docx"], review.Files.Select(file => file.FileName));
        Assert.Equal(0, review.PendingFileCount);
    }

    [Fact]
    public async Task Review_Back_HidesTheReviewButKeepsItsDecisionsAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ReviewViewModel review = await OpenReviewAsync();
        review.AllGroups[0].IsChecked = false;

        review.BackCommand.Execute(null);

        Assert.False(ViewModel.IsReviewing);
        Assert.Same(review, ViewModel.ActiveReview);

        ViewModel.ReviewCommand.Execute(null);

        Assert.True(ViewModel.IsReviewing);
        Assert.Same(review, ViewModel.ActiveReview);
        Assert.False(review.AllGroups[0].IsChecked);
    }

    [Fact]
    public async Task Review_ReopenedAfterMoreFilesWereScanned_OffersThemAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ReviewViewModel review = await OpenReviewAsync();
        review.BackCommand.Execute(null);

        await _harness.AddAndScanAsync("b.docx");

        Assert.Equal(1, review.PendingFileCount);
    }

    [Fact]
    public async Task ChangeProfile_ScansAgain_DropsTheReviewAsync()
    {
        await _harness.SaveProfileAsync(DefaultProfile.Create("Khác"));
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ReviewViewModel review = await OpenReviewAsync();

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();
        await _harness.WaitForScanAsync();

        Assert.Null(ViewModel.ActiveReview);
        Assert.False(ViewModel.IsReviewing);
        Assert.True(ViewModel.CanReview);

        ViewModel.ReviewCommand.Execute(null);

        Assert.NotSame(review, ViewModel.ActiveReview);
        Assert.Equal("Khác", ViewModel.ActiveReview!.ProfileName);
    }

    [Fact]
    public async Task ChangeProfile_Declined_KeepsTheReviewAsync()
    {
        await _harness.SaveProfileAsync(DefaultProfile.Create("Khác"));
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ReviewViewModel review = await OpenReviewAsync();
        _harness.Dialogs.Answer = false;

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();

        Assert.Same(review, ViewModel.ActiveReview);
    }

    [Fact]
    public async Task RemoveFile_TellsTheReview_AndTheLastOneDropsItAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.SetContent("a.docx", phones: 1, emails: 0);
        _harness.Handler.SetContent("b.docx", phones: 0, emails: 1);
        await _harness.AddAndScanAsync("a.docx", "b.docx");
        ReviewViewModel review = await OpenReviewAsync();
        Assert.Equal(2, review.AllGroups.Count);

        ViewModel.RemoveCommand.Execute(_harness.Item("a.docx"));
        await review.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Same(review, ViewModel.ActiveReview);
        Assert.Equal(["Tất cả file", "b.docx"], review.Files.Select(file => file.FileName));
        Assert.Single(review.AllGroups);

        ViewModel.RemoveCommand.Execute(_harness.Item("b.docx"));

        Assert.Null(ViewModel.ActiveReview);
        Assert.False(ViewModel.IsReviewing);
        Assert.False(ViewModel.CanReview);
    }

    [Fact]
    public async Task ClearList_DropsTheReviewAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        await OpenReviewAsync();

        ViewModel.ClearListCommand.Execute(null);

        Assert.Null(ViewModel.ActiveReview);
        Assert.False(ViewModel.IsReviewing);
    }

    [Fact]
    public async Task AlwaysSkip_UpdatesTheProfileOfThePageWithoutAskingToScanAgainAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.SetContent("a.docx", phones: 1, emails: 0);
        await _harness.AddAndScanAsync("a.docx");
        ReviewViewModel review = await OpenReviewAsync();
        review.SelectedGroup = review.AllGroups[0];
        var changed = new List<string?>();
        ViewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await review.AlwaysSkipCommand.ExecuteAsync(null);

        Assert.Single(ViewModel.ScanProfile.Allowlist);
        Assert.Contains(nameof(CleanFilesViewModel.ScanProfile), changed);
        Assert.False(ViewModel.IsProfileStale);
        Assert.Empty(_harness.Dialogs.Questions);
        Assert.Single(_harness.Handler.Opened);
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Single((await _harness.Profiles.LoadAsync(ViewModel.ScanProfile.Name, TestContext.Current.CancellationToken)).Profile!.Allowlist);
    }
}
