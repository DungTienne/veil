using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Starting up, adding files, scanning, pausing, cancelling and removing on the clean files page.</summary>
public sealed class CleanFilesViewModelTests : IDisposable
{
    private readonly CleanFilesHarness _harness = new();

    private CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    // ---- start ----

    [Fact]
    public async Task Initialize_NoSettings_SelectsDefaultProfileAndDescribesItAsync()
    {
        await _harness.StartAsync();

        Assert.Equal(["Mặc định"], ViewModel.Profiles);
        Assert.Equal("Mặc định", ViewModel.SelectedProfileName);
        Assert.Equal("Mặc định", ViewModel.ProfileName);
        Assert.Equal(ProfileSummaryFormatterTests.DefaultLines, ViewModel.ProfileLines.Select(line => line.Kind.Text));
        Assert.Equal(ProfileSummaryFormatterTests.DefaultMethods, ViewModel.ProfileLines.Select(line => line.MethodText));
        Assert.Equal(0, ViewModel.CustomRuleCount);
        Assert.False(ViewModel.HasCustomRules);
        Assert.True(ViewModel.IsEmpty);
        Assert.False(ViewModel.IsScanning);
        Assert.Equal("Tạm dừng", ViewModel.PauseResumeText);
    }

    [Fact]
    public async Task Initialize_LastProfileSaved_SelectsItAsync()
    {
        Profile custom = DefaultProfile.Create("Khách hàng") with
        {
            Rules = [.. DefaultProfile.Create("x").Rules, PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát")],
        };
        await _harness.SaveProfileAsync(custom);

        await _harness.StartAsync(lastProfileName: "Khách hàng");

        Assert.Equal(["Khách hàng", "Mặc định"], ViewModel.Profiles);
        Assert.Equal("Khách hàng", ViewModel.SelectedProfileName);
        Assert.Equal("Khách hàng", ViewModel.ScanProfile.Name);
        Assert.Equal(1, ViewModel.CustomRuleCount);
        Assert.Equal("1 quy tắc riêng", ViewModel.CustomRuleCountText);
        Assert.True(ViewModel.HasCustomRules);
        Assert.Empty(_harness.Dialogs.Questions);
    }

    [Fact]
    public async Task Initialize_LastProfileNoLongerExists_FallsBackToDefaultAsync()
    {
        await _harness.StartAsync(lastProfileName: "Đã xóa");

        Assert.Equal("Mặc định", ViewModel.SelectedProfileName);
    }

    [Fact]
    public async Task Initialize_CalledTwice_RunsOnceAsync()
    {
        Task first = ViewModel.InitializeAsync();
        Task second = ViewModel.InitializeAsync();
        await first;

        Assert.Same(first, second);
    }

    // ---- adding files ----

    [Fact]
    public async Task AddPaths_Files_ScansThemAndShowsTheCountsAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.SetContent("a.docx", phones: 2, emails: 1);
        _harness.Handler.SetContent("b.docx", phones: 1, emails: 0);

        await _harness.AddAndScanAsync("a.docx", "b.docx");

        Assert.False(ViewModel.IsEmpty);
        Assert.False(ViewModel.IsScanning);
        Assert.True(ViewModel.IsFinished);
        Assert.All(ViewModel.Files, file => Assert.Equal(FileScanState.Scanned, file.State));
        Assert.Equal("3", ViewModel.Files[0].FindingsText);
        Assert.Equal("1", ViewModel.Files[1].FindingsText);
        Assert.Equal("3", ViewModel.PhoneCountText);
        Assert.Equal("1", ViewModel.EmailCountText);
        Assert.Equal("0", ViewModel.IdCountText);
        Assert.Equal("0", ViewModel.CustomCountText);
        Assert.Equal("4", ViewModel.TotalFindingsText);
        Assert.Equal("2 file · 4,0 KB", ViewModel.BatchTitle);
        Assert.Equal("Đã quét xong", ViewModel.BatchStatusText);
        Assert.Equal("Đã quét 2/2 file", ViewModel.ProgressText);
        Assert.Equal(100, ViewModel.ProgressValue);
        Assert.Null(ViewModel.RemainingText);
        Assert.False(ViewModel.HasReviewHint);
        Assert.Equal(2, ViewModel.ScannedResults.Count);
        Assert.Equal(["a.docx", "b.docx"], ViewModel.ScannedResults.Select(result => Path.GetFileName(result.Path)));
    }

    [Fact]
    public async Task AddPaths_StepperFollowsTheScanAsync()
    {
        await _harness.StartAsync();
        Assert.True(ViewModel.Step1Current);
        Assert.False(ViewModel.Step1Done);
        Assert.True(ViewModel.Step2Pending);
        Assert.True(ViewModel.Step3Pending);

        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        Assert.True(ViewModel.Step1Done);
        Assert.False(ViewModel.Step1Current);
        Assert.True(ViewModel.Step2Current);
        Assert.False(ViewModel.Step2Done);
        Assert.True(ViewModel.Step3Pending);

        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.True(ViewModel.Step2Done);
        Assert.False(ViewModel.Step2Current);
        Assert.True(ViewModel.Step3Current);
        Assert.False(ViewModel.Step3Pending);
    }

    [Fact]
    public async Task Scan_ParallelFilesSettingChanged_AppliesFromTheNextRoundAsync()
    {
        await _harness.StartAsync(parallelFiles: 1);
        ScriptedDocxHandler.Gate first = _harness.Handler.Block("a.docx");
        ScriptedDocxHandler.Gate second = _harness.Handler.Block("b.docx");
        ScriptedDocxHandler.Gate third = _harness.Handler.Block("c.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(first.Started);
        await _harness.AddAsync("b.docx", "c.docx");

        // Changed on the settings page while the first round runs: the round keeps its one file, the next one gets two.
        await _harness.UpdateSettingsAsync(settings => settings with { MaxParallelFiles = 2 });
        first.Release();

        // With one file at a time the third file could not start before the second one is released.
        await Task.WhenAll(second.Started, third.Started).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        second.Release();
        third.Release();
        await _harness.WaitForScanAsync();

        Assert.All(ViewModel.Files, file => Assert.True(file.IsOk));
    }

    [Fact]
    public async Task AddPaths_DuringAScan_WaitForTheNextRoundAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        await _harness.AddAsync("b.docx");

        Assert.True(_harness.Item("b.docx").IsWaiting);
        Assert.Equal("Đang chờ", _harness.Item("b.docx").StatusText);
        Assert.True(_harness.Item("a.docx").IsScanningState);
        Assert.Equal("Đang quét song song 1 file", ViewModel.BatchStatusText);

        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.All(ViewModel.Files, file => Assert.True(file.IsOk));
        Assert.Equal(["a.docx", "b.docx"], _harness.Handler.Opened);
    }

    [Fact]
    public async Task AddPaths_UnsupportedAndDuplicateFiles_AreLeftOutWithOneNoticeAsync()
    {
        await _harness.StartAsync();
        string[] first = [_harness.CreateFile("a.docx"), _harness.CreateFile("b.pdf"), _harness.CreateFile("c.txt"), _harness.CreateFile("d")];
        await ViewModel.AddPathsAsync([.. first, _harness.CreateFile("f.PDF")]);
        await _harness.WaitForScanAsync();

        // Four files, three kinds of extension.
        Assert.Single(ViewModel.Files);
        Assert.Equal("Đã bỏ qua 4 file không hỗ trợ (.pdf, .txt, không có đuôi)", ViewModel.Notice);
        Assert.True(ViewModel.HasNotice);

        await ViewModel.AddPathsAsync([first[0], _harness.CreateFile("e.pdf")]);

        Assert.Single(ViewModel.Files);
        Assert.Equal("Đã bỏ qua 1 file không hỗ trợ (.pdf) và 1 file đã có trong danh sách", ViewModel.Notice);

        await ViewModel.AddPathsAsync([first[0]]);

        Assert.Equal("Đã bỏ qua 1 file đã có trong danh sách", ViewModel.Notice);

        ViewModel.DismissNoticeCommand.Execute(null);

        Assert.Null(ViewModel.Notice);
        Assert.False(ViewModel.HasNotice);
    }

    [Fact]
    public async Task AddPaths_NothingToReport_ClearsTheOldNoticeAsync()
    {
        await _harness.StartAsync();
        await ViewModel.AddPathsAsync([_harness.CreateFile("x.pdf")]);
        Assert.NotNull(ViewModel.Notice);

        await _harness.AddAndScanAsync("a.docx");

        Assert.Null(ViewModel.Notice);
    }

    [Fact]
    public async Task AddPaths_EmptyList_DoesNothingAsync()
    {
        await _harness.StartAsync();

        await ViewModel.AddPathsAsync([]);

        Assert.True(ViewModel.IsEmpty);
        Assert.False(ViewModel.IsScanning);
    }

    [Fact]
    public async Task PickFolder_FolderWithSubfolders_AddsSupportedFilesOnlyAsync()
    {
        await _harness.StartAsync();
        _harness.CreateFile(Path.Combine("batch", "a.docx"));
        _harness.CreateFile(Path.Combine("batch", "sub", "b.docx"));
        _harness.CreateFile(Path.Combine("batch", "~$a.docx"));
        _harness.CreateFile(Path.Combine("batch", "notes.pdf"));
        _harness.CreateFile(Path.Combine("batch", AppSettings.OutputSubfolderName, "old.docx"));
        _harness.Picker.Folder = Path.Combine(_harness.FilesFolder, "batch");

        await ViewModel.PickFolderCommand.ExecuteAsync(null);
        await _harness.WaitForScanAsync();

        Assert.Equal(["a.docx", "b.docx"], ViewModel.Files.Select(file => file.FileName));

        // Files found inside a folder are not counted as unsupported.
        Assert.Null(ViewModel.Notice);
    }

    [Fact]
    public async Task PickFolder_Cancelled_AddsNothingAsync()
    {
        await _harness.StartAsync();
        _harness.Picker.Folder = null;

        await ViewModel.PickFolderCommand.ExecuteAsync(null);

        Assert.True(ViewModel.IsEmpty);
    }

    [Fact]
    public async Task PickFiles_PickedFiles_AreAddedAndScannedAsync()
    {
        await _harness.StartAsync();
        _harness.Picker.Files = [_harness.CreateFile("a.docx"), _harness.CreateFile("b.docx")];

        await ViewModel.PickFilesCommand.ExecuteAsync(null);
        await _harness.WaitForScanAsync();

        Assert.Equal(2, ViewModel.Files.Count);
        Assert.True(ViewModel.IsFinished);
    }

    [Fact]
    public async Task PickFiles_PickerFails_AddsNothingAndDoesNotThrowAsync()
    {
        await _harness.StartAsync();
        _harness.Picker.Failure = new InvalidOperationException("No window");

        await ViewModel.PickFilesCommand.ExecuteAsync(null);
        await ViewModel.PickFolderCommand.ExecuteAsync(null);

        Assert.True(ViewModel.IsEmpty);
    }

    [Fact]
    public async Task Scan_WithAUiContext_PostsTheProgressReportsToItAsync()
    {
        var context = new RecordingContext();
        using var viewModel = new CleanFilesViewModel(
            _harness.Runner,
            _harness.ActiveProfile,
            _harness.SettingsService,
            _harness.Picker,
            _harness.Dialogs,
            _harness.Navigation,
            _harness.ReviewFactory,
            _harness.ExportFactory,
            _harness.Clock,
            NullLogger<CleanFilesViewModel>.Instance,
            context);
        await _harness.Settings.SaveAsync(AppSettings.Default with { MaxParallelFiles = 1 }, TestContext.Current.CancellationToken);

        await viewModel.AddPathsAsync([_harness.CreateFile("a.docx")]);
        await viewModel.WhenScanFinishedAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(context.PostCount >= 3, "Queued, scanning and the final report are posted.");
        Assert.True(viewModel.IsFinished);
        Assert.Equal("1", viewModel.TotalFindingsText);
    }

    private sealed class RecordingContext : SynchronizationContext
    {
        private int _postCount;

        public int PostCount => Volatile.Read(ref _postCount);

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _postCount);
            d(state);
        }
    }

    // ---- results per file ----

    [Fact]
    public async Task Scan_FileFailsWithPassword_ShowsTheErrorAndGoesOnAsync()
    {
        await _harness.StartAsync();
        _harness.Handler.Fail("secret.docx", FileErrorCode.PasswordProtected);

        await _harness.AddAndScanAsync("secret.docx", "ok.docx");

        FileItemViewModel secret = _harness.Item("secret.docx");
        Assert.True(secret.IsError);
        Assert.Equal("File có mật khẩu - bỏ qua", secret.StatusText);
        Assert.Equal("-", secret.FindingsText);
        Assert.True(_harness.Item("ok.docx").IsOk);
        Assert.True(ViewModel.IsFinished);
        Assert.Equal("Đã quét 2/2 file", ViewModel.ProgressText);
        Assert.Equal("1", ViewModel.TotalFindingsText);
        Assert.Single(ViewModel.ScannedResults);
    }

    [Fact]
    public async Task Scan_Workbook_ShowsSheetProgressAndTotalsAsync()
    {
        await _harness.StartAsync();
        string path = Path.Combine(_harness.FilesFolder, "book.xlsx");
        MiniWorkbook.Create(
            path,
            ("Tháng 1", ["Gọi 0912345601 nhé"]),
            ("Tháng 2", ["Mail a@example.com nhé", "Gọi 0912345602 nhé"]),
            ("Trống", []));

        await ViewModel.AddPathsAsync([path]);
        await _harness.WaitForScanAsync();

        FileItemViewModel book = _harness.Item("book.xlsx");
        Assert.True(book.IsOk);
        Assert.Equal("3 sheet", book.SheetText);
        Assert.Equal("3", book.FindingsText);
        Assert.Equal("Đã quét 1/1 file · 3/3 sheet", ViewModel.ProgressText);
        Assert.Equal("2", ViewModel.PhoneCountText);
        Assert.Equal("1", ViewModel.EmailCountText);
        Assert.Equal(100, book.MiniProgress);
    }

    [Fact]
    public async Task Scan_Workbook_CountsKindsByCategoryAsync()
    {
        await _harness.StartAsync();
        string path = Path.Combine(_harness.FilesFolder, "tong.xlsx");
        MiniWorkbook.Create(
            path,
            ("Tháng 1", ["Gọi 0912345601 nhé", "CCCD 079201234567", "Mã số thuế 0100109106"]),
            ("Tháng 2", ["STK 0123456789012 tại Vietcombank", "Thẻ 4111 1111 1111 1111", "Server IP 192.168.1.10", "Biển số 30A-123.45"]));

        await ViewModel.AddPathsAsync([path]);
        await _harness.WaitForScanAsync();

        Assert.Equal("1", ViewModel.PhoneCountText);
        Assert.Equal("0", ViewModel.EmailCountText);
        Assert.Equal("2", ViewModel.IdCountText);
        Assert.Equal("2", ViewModel.FinanceCountText);
        Assert.Equal("2", ViewModel.OtherCountText);
        Assert.Equal("0", ViewModel.CustomCountText);
        Assert.Equal("7", ViewModel.TotalFindingsText);
    }

    [Fact]
    public async Task Scan_ProfileWithBrokenRule_ShowsARuleWarningWithTheRuleNameAsync()
    {
        Profile broken = DefaultProfile.Create("Hỏng") with
        {
            Rules = [.. DefaultProfile.Create("x").Rules, new PatternRule("c1", "Mã lỗi", true, new RedactionOptions(RedactionMethod.MaskAll), "(", IsRegex: true)],
        };
        await _harness.SaveProfileAsync(broken);
        await _harness.StartAsync(lastProfileName: "Hỏng");

        await _harness.AddAndScanAsync("a.docx");

        Assert.True(ViewModel.HasRuleWarning);
        Assert.Equal("Quy tắc không hợp lệ, đã bỏ qua: Mã lỗi.", ViewModel.RuleWarning);
    }

    [Fact]
    public async Task Scan_FinishedFile_WhileOthersRun_ShowsTheReviewHintUntilDismissedAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("b.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        Assert.True(ViewModel.HasReviewHint);
        Assert.Equal("Đã quét 1/2 file", ViewModel.ProgressText);
        Assert.Equal(50, ViewModel.ProgressValue);
        Assert.Equal("1", ViewModel.TotalFindingsText);

        ViewModel.DismissReviewHintCommand.Execute(null);
        Assert.False(ViewModel.HasReviewHint);

        gate.Release();
        await _harness.WaitForScanAsync();
        Assert.False(ViewModel.HasReviewHint);
    }

    [Fact]
    public async Task RefreshEstimate_WhileScanning_RecalculatesTheRemainingTimeAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("b.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        Assert.Null(ViewModel.RemainingText);

        _harness.Clock.Advance(TimeSpan.FromSeconds(20));
        ViewModel.RefreshEstimate();

        Assert.Equal("Còn khoảng 20 giây", ViewModel.RemainingText);

        gate.Release();
        await _harness.WaitForScanAsync();
        ViewModel.RefreshEstimate();

        Assert.Null(ViewModel.RemainingText);
    }

    [Fact]
    public async Task RefreshEstimate_NothingScanning_DoesNothingAsync()
    {
        await _harness.StartAsync();

        ViewModel.RefreshEstimate();

        Assert.Null(ViewModel.RemainingText);
        Assert.True(ViewModel.IsEmpty);
    }

    [Fact]
    public async Task Scan_AfterOneFileIsDoneAndTimePassed_ShowsTheRemainingTimeAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("b.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        Assert.Null(ViewModel.RemainingText);

        // The estimate is recalculated at every report; pausing is one.
        _harness.Clock.Advance(TimeSpan.FromSeconds(10));
        ViewModel.PauseResumeCommand.Execute(null);

        Assert.Equal("Còn khoảng 10 giây", ViewModel.RemainingText);
        Assert.True(ViewModel.HasRemainingText);

        ViewModel.PauseResumeCommand.Execute(null);
        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.Null(ViewModel.RemainingText);
    }

    // ---- pause, cancel ----

    [Fact]
    public async Task PauseResume_WhileScanning_TogglesTheStateAndTheScanFinishesAfterResumeAsync()
    {
        await _harness.StartAsync();
        Assert.False(ViewModel.PauseResumeCommand.CanExecute(null));
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        Assert.True(ViewModel.PauseResumeCommand.CanExecute(null));

        ViewModel.PauseResumeCommand.Execute(null);

        Assert.True(ViewModel.IsPaused);
        Assert.Equal("Tiếp tục", ViewModel.PauseResumeText);
        Assert.Equal("Đang tạm dừng", ViewModel.BatchStatusText);
        Assert.Equal("Đang tạm dừng", _harness.Item("a.docx").StatusText);

        gate.Release();
        ViewModel.PauseResumeCommand.Execute(null);

        Assert.False(ViewModel.IsPaused);
        Assert.Equal("Tạm dừng", ViewModel.PauseResumeText);
        await _harness.WaitForScanAsync();
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.False(ViewModel.PauseResumeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancel_KeepsFinishedFilesAndContinueScanRunsOnlyTheCancelledOnesAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("done.docx");
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        await _harness.AddAsync("c.docx");

        await ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.False(ViewModel.IsScanning);
        Assert.True(_harness.Item("done.docx").IsOk);
        Assert.All(["a.docx", "b.docx", "c.docx"], name =>
        {
            Assert.True(_harness.Item(name).IsCancelled);
            Assert.Equal("Đã hủy", _harness.Item(name).StatusText);
        });
        Assert.Equal("Đã hủy quét", ViewModel.BatchStatusText);
        Assert.False(ViewModel.IsFinished);
        Assert.True(ViewModel.CanContinueScan);
        Assert.True(ViewModel.ContinueScanCommand.CanExecute(null));
        Assert.Equal("Đã quét 1/4 file", ViewModel.ProgressText);

        gate.Release();
        ViewModel.ContinueScanCommand.Execute(null);
        await _harness.WaitForScanAsync();

        Assert.True(ViewModel.IsFinished);
        Assert.All(ViewModel.Files, file => Assert.True(file.IsOk));
        Assert.Equal(1, _harness.Handler.Opened.Count(name => name == "done.docx"));
        Assert.False(ViewModel.CanContinueScan);
    }

    [Fact]
    public async Task Cancel_WhilePaused_StillEndsTheScanAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        ViewModel.PauseResumeCommand.Execute(null);

        await ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.False(ViewModel.IsScanning);
        Assert.False(ViewModel.IsPaused);
        Assert.True(_harness.Item("a.docx").IsCancelled);
    }

    // ---- remove ----

    [Fact]
    public async Task Remove_WaitingFileOfARunningScan_IsNeverOpenedAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx", "b.docx", "c.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        FileItemViewModel scanning = _harness.Item("a.docx");
        FileItemViewModel waiting = _harness.Item("b.docx");

        Assert.False(ViewModel.RemoveCommand.CanExecute(scanning));
        Assert.True(ViewModel.RemoveCommand.CanExecute(waiting));
        ViewModel.RemoveCommand.Execute(waiting);

        Assert.True(waiting.IsRemoved);
        Assert.Equal(["a.docx", "c.docx"], ViewModel.Files.Select(file => file.FileName));
        Assert.Equal("2 file · 4,0 KB", ViewModel.BatchTitle);

        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.Equal(["a.docx", "c.docx"], _harness.Handler.Opened);
        Assert.True(ViewModel.IsFinished);
    }

    [Fact]
    public async Task Remove_RemovingScanningFile_DoesNothingAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        ViewModel.RemoveCommand.Execute(_harness.Item("a.docx"));
        ViewModel.RemoveCommand.Execute(null);

        Assert.Single(ViewModel.Files);
        gate.Release();
        await _harness.WaitForScanAsync();
    }

    [Fact]
    public async Task Remove_AllFiles_ReturnsToTheEmptyStateAsync()
    {
        await _harness.StartAsync();
        await ViewModel.AddPathsAsync([_harness.CreateFile("a.docx"), _harness.CreateFile("x.pdf")]);
        await _harness.WaitForScanAsync();
        Assert.NotNull(ViewModel.Notice);

        ViewModel.RemoveCommand.Execute(_harness.Item("a.docx"));

        Assert.True(ViewModel.IsEmpty);
        Assert.True(ViewModel.Step1Current);
        Assert.False(ViewModel.IsFinished);
        Assert.Equal(string.Empty, ViewModel.BatchTitle);
        Assert.Equal(string.Empty, ViewModel.ProgressText);
        Assert.Null(ViewModel.Notice);
        Assert.Equal("0", ViewModel.TotalFindingsText);
        Assert.Empty(ViewModel.ScannedResults);
    }

    [Fact]
    public async Task ClearList_OnlyWhenNothingScans_EmptiesThePageAsync()
    {
        await _harness.StartAsync();
        Assert.False(ViewModel.ClearListCommand.CanExecute(null));
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);
        Assert.False(ViewModel.ClearListCommand.CanExecute(null));

        gate.Release();
        await _harness.WaitForScanAsync();
        Assert.True(ViewModel.ClearListCommand.CanExecute(null));
        ViewModel.ClearListCommand.Execute(null);

        Assert.True(ViewModel.IsEmpty);
        Assert.Empty(ViewModel.Files);
        Assert.False(ViewModel.ClearListCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddPaths_AfterRemovingEverythingFromARunningScan_StartsAgainAsync()
    {
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        ViewModel.ClearListCommand.Execute(null);

        await _harness.AddAndScanAsync("a.docx");

        Assert.True(ViewModel.IsFinished);
        Assert.Equal(2, _harness.Handler.Opened.Count);
    }

    // ---- commands and disposal ----

    [Fact]
    public async Task OpenRules_NavigatesToTheRulesPageAsync()
    {
        await _harness.StartAsync();

        ViewModel.OpenRulesCommand.Execute(null);

        Assert.Equal([NavKey.Rules], _harness.Navigation.Requests);
    }

    [Fact]
    public async Task Dispose_WhileScanning_EndsTheScanAsync()
    {
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        ViewModel.Dispose();
        await _harness.WaitForScanAsync();

        Assert.False(ViewModel.IsScanning);
        Assert.True(_harness.Item("a.docx").IsCancelled);
    }
}
