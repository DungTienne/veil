using Veil.App.Services;
using Veil.App.ViewModels.Export;
using Veil.Core.Documents;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>The second step of the export screen: starting, the step of every file, the progress and the cancel.</summary>
public sealed class ExportViewModelRunTests : IDisposable
{
    private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(30);

    private ExportHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ExportViewModel> CreateAsync(ExportRunner? runner = null, AppSettings? settings = null)
    {
        _harness = await ExportHarness.CreateAsync(runner: runner, settings: settings);
        return _harness.ViewModel;
    }

    [Fact]
    public async Task Start_ReportsTheStepOfEveryFileAndTheProgressAsync()
    {
        var firstWriting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var goOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var checking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var goOn2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ExportResult> Script(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct)
        {
            progress.Report(new ExportProgress(0, FileExportPhase.Queued));
            progress.Report(new ExportProgress(1, FileExportPhase.Queued));
            progress.Report(new ExportProgress(0, FileExportPhase.Writing));
            firstWriting.SetResult();
            await goOn.Task;
            progress.Report(new ExportProgress(0, FileExportPhase.Verifying));
            checking.SetResult();
            await goOn2.Task;
            FileExportResult first = ExportTestData.Exported(request.Items[0]);
            progress.Report(new ExportProgress(0, FileExportPhase.Done, first));
            FileExportResult second = ExportTestData.Exported(request.Items[1]);
            progress.Report(new ExportProgress(1, FileExportPhase.Done, second));
            return ExportTestData.Result(request, [first, second]);
        }

        ExportViewModel export = await CreateAsync(Script);

        Task start = export.StartCommand.ExecuteAsync(null);
        await firstWriting.Task.WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.True(export.IsRunning);
        Assert.Equal("Đang xuất file", export.PageTitle);
        Assert.Equal(["Đang ghi", "Đang chờ"], export.Rows.Select(row => row.StatusText));
        Assert.True(export.Rows[0].IsWorking);
        Assert.False(export.Rows[1].IsWorking);
        Assert.Equal("Đã xuất 0/2 file", export.ProgressText);
        Assert.Equal(0, export.ProgressValue);
        Assert.False(export.BackCommand.CanExecute(null));
        Assert.False(export.StartCommand.CanExecute(null));

        goOn.SetResult();
        await checking.Task.WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.Equal("Đang kiểm chứng", export.Rows[0].StatusText);

        goOn2.SetResult();
        await start.WaitAsync(_failSafe, TestContext.Current.CancellationToken);
        await export.WhenFinishedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.True(export.IsDone);
        Assert.Equal(["Xong", "Xong"], export.Rows.Select(row => row.StatusText));
        Assert.Equal(100, export.ProgressValue);
        Assert.Equal("Đã xuất 2/2 file", export.ProgressText);
        Assert.Equal("Đã xuất xong", export.PageTitle);
    }

    [Fact]
    public async Task Start_UsesTheOptionsOfTheScreenAsync()
    {
        ExportRequest? seen = null;
        ExportViewModel export = await CreateAsync((request, progress, ct) =>
        {
            seen = request;
            return ExportTestData.Succeed(request, progress, ct);
        });
        export.FileNameSuffix = "_sach";
        export.VerifyAfterExport = false;
        export.RemoveCustomProperties = true;
        export.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.BesideSource);

        await _harness!.RunAsync();

        Assert.NotNull(seen);
        Assert.Equal(OutputFolderMode.BesideSource, seen.Options.OutputFolder);
        Assert.Equal("_sach", seen.Options.FileNameSuffix);
        Assert.False(seen.Options.Verify);
        Assert.True(seen.Options.Metadata.CustomProperties);
        Assert.True(seen.Options.MaxParallelFiles >= 1);

        // The scan, the files and the approved places are the ones of the review.
        Assert.Same(_harness.Request.Job, seen.Job);
        Assert.Equal(_harness.Request.Items, seen.Items);
    }

    [Fact]
    public async Task Start_BlankSuffix_IsReplacedByTheDefaultOneAsync()
    {
        ExportRequest? seen = null;
        ExportViewModel export = await CreateAsync((request, progress, ct) =>
        {
            seen = request;
            return ExportTestData.Succeed(request, progress, ct);
        });
        export.FileNameSuffix = " ";

        await _harness!.RunAsync();

        Assert.Equal("_cleaned", seen!.Options.FileNameSuffix);
    }

    [Fact]
    public async Task Start_ShowsFailedAndCancelledFilesWithTheirReasonAsync()
    {
        ExportViewModel export = await CreateAsync((request, progress, ct) =>
        {
            FileExportResult[] files =
            [
                ExportTestData.NotExported(request.Items[0], FileExportStatus.Failed, FileErrorCode.OutputNotWritable),
                ExportTestData.NotExported(request.Items[1], FileExportStatus.Cancelled, FileErrorCode.Cancelled),
            ];
            progress.Report(new ExportProgress(0, FileExportPhase.Done, files[0]));
            return Task.FromResult(ExportTestData.Result(request, files));
        });

        await _harness!.RunAsync();

        Assert.Equal("Lỗi: " + new ReportText().FileError(FileErrorCode.OutputNotWritable), export.Rows[0].StatusText);
        Assert.True(export.Rows[0].IsFailed);
        Assert.Equal("Đã hủy", export.Rows[1].StatusText);
        Assert.True(export.Rows[1].IsCancelled);
        Assert.False(export.Rows[0].CanOpen);
    }

    [Fact]
    public async Task Cancel_KeepsTheFinishedFilesAndEndsInTheResultAsync()
    {
        var firstDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ExportResult> Script(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct)
        {
            FileExportResult first = ExportTestData.Exported(request.Items[0]);
            progress.Report(new ExportProgress(0, FileExportPhase.Done, first));
            progress.Report(new ExportProgress(1, FileExportPhase.Writing));
            firstDone.SetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            FileExportResult second = ExportTestData.NotExported(request.Items[1], FileExportStatus.Cancelled, FileErrorCode.Cancelled);
            return ExportTestData.Result(request, [first, second]);
        }

        ExportViewModel export = await CreateAsync(Script);
        Task start = export.StartCommand.ExecuteAsync(null);
        await firstDone.Task.WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.True(export.CancelCommand.CanExecute(null));
        export.CancelCommand.Execute(null);

        Assert.True(export.IsCancelling);
        Assert.Equal("Đang hủy…", export.ProgressText);
        Assert.False(export.CancelCommand.CanExecute(null));

        await start.WaitAsync(_failSafe, TestContext.Current.CancellationToken);
        await export.WhenFinishedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.True(export.IsDone);
        Assert.False(export.IsCancelling);
        Assert.Equal(ExportRowOutcome.Exported, export.Rows[0].Outcome);
        Assert.Equal(ExportRowOutcome.Cancelled, export.Rows[1].Outcome);
        Assert.Equal("Đã hủy: 1/2 file đã được xuất", export.ResultTitle);
        Assert.True(export.HasIssues);
        Assert.Equal("Đã quét lại 1 file mới: không còn dữ liệu nhạy cảm. 1 file chưa được xuất vì bạn đã hủy.", export.ResultSubtitle);
    }

    [Fact]
    public async Task Start_RunnerThrows_ShowsTheOptionsAgainWithAMessageAsync()
    {
        ExportViewModel export = await CreateAsync((_, _, _) => throw new InvalidOperationException("boom"));

        await export.StartCommand.ExecuteAsync(null);

        Assert.True(export.IsOptions);
        Assert.True(export.HasError);
        Assert.Equal("Không xuất được. Hãy kiểm tra lại file và thư mục đích rồi thử lại.", export.ErrorText);
        Assert.All(export.Rows, row => Assert.Equal(ExportRowOutcome.Pending, row.Outcome));
        Assert.True(export.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Start_ErrorIsClearedByTheNextStartAsync()
    {
        int calls = 0;
        ExportViewModel export = await CreateAsync((request, progress, ct) =>
        {
            if (calls++ == 0)
            {
                throw new InvalidOperationException("boom");
            }

            return ExportTestData.Succeed(request, progress, ct);
        });

        await export.StartCommand.ExecuteAsync(null);
        Assert.True(export.HasError);

        await _harness!.RunAsync();

        Assert.False(export.HasError);
        Assert.True(export.IsDone);
    }

    [Fact]
    public async Task Start_ProgressOfAnUnknownFile_IsIgnoredAsync()
    {
        ExportViewModel export = await CreateAsync((request, progress, ct) =>
        {
            progress.Report(new ExportProgress(99, FileExportPhase.Writing));
            return ExportTestData.Succeed(request, progress, ct);
        });

        await _harness!.RunAsync();

        Assert.True(export.IsDone);
    }

    [Fact]
    public async Task Dispose_WhileRunning_CancelsTheExportAsync()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelled = false;
        async Task<ExportResult> Script(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct)
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => cancelled = ct.IsCancellationRequested, TaskScheduler.Default);
            return ExportTestData.Result(request, [.. request.Items.Select(item => ExportTestData.NotExported(item, FileExportStatus.Cancelled, FileErrorCode.Cancelled))]);
        }

        ExportViewModel export = await CreateAsync(Script);
        Task start = export.StartCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        export.Dispose();
        await start.WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.True(cancelled);
        Assert.False(export.IsDone);
    }
}
