using Veil.App.ViewModels.Export;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The export as a step of the clean files page: how it is opened, what it takes along, and how it ends.</summary>
public sealed class CleanFilesViewModelExportTests : IDisposable
{
    private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(30);

    private readonly CleanFilesHarness _harness = new();

    private Veil.App.ViewModels.CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    // A real workbook: the export writes real files, so the handler of the scan must be the real one.
    private void CreateWorkbook(string name) =>
        MiniWorkbook.Create(Path.Combine(_harness.FilesFolder, name), ("Sheet1", ["Gọi 0912345678 nhé", "Mail ha@example.com"]));

    private async Task<ReviewViewModel> OpenReviewAsync()
    {
        ViewModel.ReviewCommand.Execute(null);
        ReviewViewModel review = ViewModel.ActiveReview!;
        await review.LoadAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);
        await review.WhenIdleAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);
        return review;
    }

    private async Task<ExportViewModel> OpenExportAsync(ReviewViewModel review)
    {
        review.ContinueCommand.Execute(null);
        return ViewModel.ActiveExport!;
    }

    [Fact]
    public async Task Continue_OpensTheExportOfTheReviewedFilesAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();

        ExportViewModel export = await OpenExportAsync(review);

        Assert.True(ViewModel.IsExporting);
        Assert.True(ViewModel.IsReviewing);
        Assert.Same(review, ViewModel.ActiveReview);
        Assert.True(export.IsOptions);
        Assert.Equal(["a.xlsx"], export.Rows.Select(row => row.SourceFileName));
        Assert.Equal(2, export.Request.Items[0].Approved.Count);
        Assert.Equal(0, export.ExcludedFileCount);
        Assert.False(export.HasExcludedFiles);
    }

    [Fact]
    public async Task OpenRestore_FromTheResult_NavigatesToTheRestorePageAndKeepsTheExportAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();
        ExportViewModel export = await OpenExportAsync(review);

        export.OpenRestoreCommand.Execute(null);

        Assert.Equal([Veil.App.ViewModels.NavKey.Restore], _harness.Navigation.Requests);
        Assert.Same(export, ViewModel.ActiveExport);
        Assert.True(ViewModel.IsExporting);
    }

    [Fact]
    public async Task Continue_UsesTheSettingsAsTheyAreNowAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();

        // Changed on the settings page after the clean files page started.
        await _harness.UpdateSettingsAsync(settings => settings with { FileNameSuffix = "_moi", VerifyAfterExport = false });
        ExportViewModel export = await OpenExportAsync(review);

        Assert.Equal("_moi", export.FileNameSuffix);
        Assert.False(export.VerifyAfterExport);
        Assert.Equal("_moi", export.Request.Options.FileNameSuffix);
    }

    [Fact]
    public async Task Continue_FilesStillScanningOrNotInTheReview_AreCountedAsLeftOutAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("b.docx");
        await _harness.AddAsync("b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        _harness.Handler.SetContent("c.docx", phones: 1, emails: 0);

        ExportViewModel export = await OpenExportAsync(review);

        // b.docx is being scanned; it is not in the request.
        Assert.Equal(1, export.ExcludedFileCount);
        Assert.Equal(["a.xlsx"], export.Rows.Select(row => row.SourceFileName));

        gate.Release();
        await _harness.WaitForScanAsync();

        // b.docx is scanned now but still not in the review.
        export.BackCommand.Execute(null);
        ExportViewModel again = await OpenExportAsync(review);
        Assert.Equal(1, again.ExcludedFileCount);
        Assert.Equal(1, review.PendingFileCount);
    }

    [Fact]
    public async Task Continue_ThePageKeepsTheWarningsAboutRulesForTheReportAsync()
    {
        Profile broken = Veil.Core.Profiles.DefaultProfile.Create("Hỏng") with
        {
            Rules = [.. Veil.Core.Profiles.DefaultProfile.Create("x").Rules, new PatternRule("c1", "Mã lỗi", true, new RedactionOptions(RedactionMethod.MaskAll), "(", IsRegex: true)],
        };
        await _harness.SaveProfileAsync(broken);
        await _harness.StartAsync(lastProfileName: "Hỏng");
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();

        ExportViewModel export = await OpenExportAsync(review);

        Assert.Equal(["c1"], export.Request.Job.InvalidRules.Select(rule => rule.RuleId));
        Assert.Empty(export.Request.Job.TimedOutRuleIds);
    }

    [Fact]
    public async Task Back_ReturnsToTheReviewWithItsDecisionsAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();
        review.FilteredGroups[0].IsChecked = false;
        ExportViewModel export = await OpenExportAsync(review);
        Assert.Single(export.Request.Items[0].Approved);

        export.BackCommand.Execute(null);

        Assert.False(ViewModel.IsExporting);
        Assert.Null(ViewModel.ActiveExport);
        Assert.True(ViewModel.IsReviewing);
        Assert.Same(review, ViewModel.ActiveReview);
        Assert.False(review.FilteredGroups[0].IsChecked);
    }

    [Fact]
    public async Task Finish_AfterTheExport_ClearsTheListAndGoesBackToTheEmptyPageAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        string source = Path.Combine(_harness.FilesFolder, "a.xlsx");
        byte[] before = await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken);
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();
        ExportViewModel export = await OpenExportAsync(review);

        await export.StartCommand.ExecuteAsync(null).WaitAsync(_failSafe, TestContext.Current.CancellationToken);
        await export.WhenFinishedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        string output = Path.Combine(_harness.FilesFolder, "Veil_cleaned", "a_cleaned.xlsx");
        Assert.True(export.IsDone);
        Assert.True(File.Exists(output));
        Assert.Equal("0 phát hiện còn sót", export.Rows[0].VerificationText);
        Assert.Equal(before, await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken));

        export.FinishCommand.Execute(null);
        await ViewModel.WhenExportFinishedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.Empty(ViewModel.Files);
        Assert.True(ViewModel.IsEmpty);
        Assert.False(ViewModel.IsExporting);
        Assert.False(ViewModel.IsReviewing);
        Assert.Null(ViewModel.ActiveExport);
        Assert.Null(ViewModel.ActiveReview);

        // The cleaned file is now the first of the recent files.
        Assert.True(ViewModel.HasRecentFiles);
        Assert.Equal([source], ViewModel.RecentFiles.Select(file => file.Path));
    }

    [Fact]
    public async Task ClearList_DropsTheExportTooAsync()
    {
        await _harness.StartAsync();
        CreateWorkbook("a.xlsx");
        await _harness.AddAndScanAsync("a.xlsx");
        ReviewViewModel review = await OpenReviewAsync();
        await OpenExportAsync(review);

        ViewModel.ClearListCommand.Execute(null);

        Assert.Null(ViewModel.ActiveExport);
        Assert.False(ViewModel.IsExporting);
        Assert.Null(ViewModel.ActiveReview);
    }
}
