using System.IO.Compression;
using System.Text;
using Veil.App.Services;
using Veil.App.ViewModels.Export;
using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>The last step of the export screen: the numbers, what the check found per file, the report, opening files and the recent files.</summary>
public sealed class ExportViewModelDoneTests : IDisposable
{
    private ExportHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private async Task<ExportViewModel> RunAsync(
        Func<ExportRequest, IReadOnlyList<FileExportResult>> results,
        AppSettings? settings = null,
        IReadOnlyList<FileScanResult>? files = null,
        IReadOnlyList<InvalidRule>? invalidRules = null,
        TimeSpan? duration = null,
        TimeProvider? clock = null)
    {
        _harness = await ExportHarness.CreateAsync(
            files,
            settings,
            clock: clock,
            invalidRules: invalidRules,
            runner: (request, progress, ct) =>
            {
                IReadOnlyList<FileExportResult> list = results(request);
                for (int i = 0; i < list.Count; i++)
                {
                    progress.Report(new ExportProgress(i, FileExportPhase.Done, list[i]));
                }

                return Task.FromResult(ExportTestData.Result(request, list, duration));
            });
        await _harness.RunAsync();
        return _harness.ViewModel;
    }

    private static MetadataReport Meta(int authors = 0, int comments = 0, int thumbnail = 0)
    {
        Dictionary<MetadataCategory, int> counts = Enum.GetValues<MetadataCategory>().ToDictionary(category => category, _ => 0);
        counts[MetadataCategory.Authors] = authors;
        counts[MetadataCategory.Comments] = comments;
        counts[MetadataCategory.Thumbnail] = thumbnail;
        return new MetadataReport(counts);
    }

    private static Verification Remaining(params Finding[] findings) => new(VerificationStatus.Remaining, findings, SkippedFound: 0);

    [Fact]
    public async Task Done_ShowsTheNumbersOfTheHeroAsync()
    {
        ExportViewModel export = await RunAsync(
            request =>
            [
                ExportTestData.Exported(request.Items[0], metadata: Meta(authors: 2, comments: 3)),
                ExportTestData.Exported(request.Items[1], metadata: Meta(thumbnail: 1)),
            ],
            duration: TimeSpan.FromSeconds(14));

        int distinct = export.Result!.DistinctValuesByKind.Values.Sum();

        Assert.True(export.IsDone);
        Assert.Equal("2", export.ExportedCountText);
        Assert.Equal(distinct.ToString(System.Globalization.CultureInfo.InvariantCulture), export.ProcessedValueCountText);
        Assert.Equal("6", export.HiddenInfoCountText);
        Assert.Equal("14 giây", export.DurationText);
        Assert.Equal("2 file đã được làm sạch và kiểm chứng", export.ResultTitle);
        Assert.Equal("Đã quét lại 2 file mới: không còn dữ liệu nhạy cảm.", export.ResultSubtitle);
        Assert.False(export.HasIssues);
        Assert.False(export.HasRemainingRows);
        Assert.Equal("Đã xuất xong", export.PageTitle);
    }

    [Fact]
    public async Task Done_VerificationOffFiles_SayTheyWereNotCheckedAsync()
    {
        ExportViewModel export = await RunAsync(
            request => [.. request.Items.Select(item => ExportTestData.Exported(item, verification: Verification.NotRun))],
            AppSettings.Default with { VerifyAfterExport = false });

        Assert.Equal("2 file đã được làm sạch", export.ResultTitle);
        Assert.Equal("Bạn đã tắt kiểm chứng nên Veil chưa quét lại file mới.", export.ResultSubtitle);
        Assert.All(export.Rows, row => Assert.Equal("Không kiểm chứng", row.VerificationText));
        Assert.All(export.Rows, row => Assert.True(row.IsVerifyNotRun));
        Assert.False(export.HasIssues);
    }

    [Fact]
    public async Task Done_ShowsWhatTheCheckFoundPerFileAsync()
    {
        Finding left = Paragraph("b_cleaned.docx", 3, FindingKind.Email, "x@example.com", before: "Mail:", after: "nhé");
        Finding left2 = Paragraph("b_cleaned.docx", 5, FindingKind.Phone, "0987654321");
        ExportViewModel export = await RunAsync(
            request =>
            [
                ExportTestData.Exported(request.Items[0], verification: new Verification(VerificationStatus.Clean, [], SkippedFound: 2), size: 86L * 1024 * 1024),
                ExportTestData.Exported(request.Items[1], verification: Remaining(left, left2), size: 2200 * 1024),
            ]);

        ExportFileRowViewModel clean = export.Rows[0];
        ExportFileRowViewModel remaining = export.Rows[1];

        Assert.Equal("0 phát hiện còn sót · 2 giá trị bạn đã bỏ qua", clean.VerificationText);
        Assert.True(clean.IsVerifyClean);
        Assert.False(clean.HasRemaining);
        Assert.Equal("86 MB", clean.SizeText);
        Assert.Equal("Còn 2 phát hiện", remaining.VerificationText);
        Assert.True(remaining.IsVerifyRemaining);
        Assert.Equal("Xem 2 phát hiện", remaining.ShowRemainingText);
        Assert.Equal("b_cleaned.docx còn 2 phát hiện.", remaining.RemainingNoticeText);
        Assert.Equal([remaining], export.RemainingRows);
        Assert.True(export.HasRemainingRows);
        Assert.True(export.HasIssues);
        Assert.Equal("2 file đã được làm sạch, 1 file còn phát hiện", export.ResultTitle);
        Assert.Equal("Đã quét lại 2 file mới: 1 file không còn dữ liệu nhạy cảm, 1 file còn phát hiện cần bạn xem.", export.ResultSubtitle);
    }

    [Fact]
    public async Task Done_RemainingAndSkippedValues_AreCountedSeparatelyAsync()
    {
        Finding left = Paragraph("b_cleaned.docx", 3, FindingKind.Email, "x@example.com");
        ExportViewModel export = await RunAsync(request =>
        [
            ExportTestData.Exported(request.Items[0]),
            ExportTestData.Exported(request.Items[1], verification: new Verification(VerificationStatus.Remaining, [left], SkippedFound: 3)),
        ]);

        Assert.Equal("Còn 1 phát hiện · 3 giá trị bạn đã bỏ qua", export.Rows[1].VerificationText);
    }

    [Fact]
    public async Task Done_FileFromXls_ShowsWhereItCameFromAsync()
    {
        FileScanResult[] files = [File("old.xls", [Cell("old.xls", "S", "A1", FindingKind.Phone, "0912 345 678")], sheets: ["S"])];
        ExportViewModel export = await RunAsync(request => [ExportTestData.Exported(request.Items[0], size: 5300L * 1024)], files: files);

        Assert.Equal("5,2 MB · chuyển từ .xls", export.Rows[0].SizeText);
        Assert.Equal("old_cleaned.xlsx", export.Rows[0].FileName);
    }

    [Fact]
    public async Task Done_FailedFile_ShowsTheReasonAndNothingToOpenAsync()
    {
        ExportViewModel export = await RunAsync(request =>
        [
            ExportTestData.Exported(request.Items[0]),
            ExportTestData.NotExported(request.Items[1], FileExportStatus.Failed, FileErrorCode.SourceChanged),
        ]);

        string reason = new ReportText().FileError(FileErrorCode.SourceChanged);
        ExportFileRowViewModel failed = export.Rows[1];

        Assert.Equal(reason, failed.VerificationText);
        Assert.Equal("Lỗi: " + reason, failed.StatusText);
        Assert.True(failed.IsVerifyFailed);
        Assert.False(failed.CanOpen);
        Assert.Equal("1 file đã được làm sạch và kiểm chứng", export.ResultTitle);
        Assert.Equal("Đã quét lại 1 file mới: không còn dữ liệu nhạy cảm. 1 file không xuất được.", export.ResultSubtitle);
        Assert.True(export.HasIssues);
        Assert.Equal(["1"], [export.ExportedCountText]);
    }

    [Fact]
    public async Task Done_NothingExported_SaysSoAsync()
    {
        ExportViewModel export = await RunAsync(request =>
            [.. request.Items.Select(item => ExportTestData.NotExported(item, FileExportStatus.Failed, FileErrorCode.Locked))]);

        Assert.Equal("Không có file nào được xuất", export.ResultTitle);
        Assert.Equal("2 file không xuất được.", export.ResultSubtitle);
        Assert.False(export.HasOutputFolders);
    }

    [Theory]
    [InlineData(0.2, "1 giây")]
    [InlineData(14, "14 giây")]
    [InlineData(59.4, "59 giây")]
    [InlineData(60, "1 phút")]
    [InlineData(125, "2 phút 5 giây")]
    [InlineData(3600, "1 giờ")]
    [InlineData(3780, "1 giờ 3 phút")]
    public void DurationFormatter_RoundsToSecondsAndPicksTheUnits(double seconds, string expected) =>
        Assert.Equal(expected, ExportDurationFormatter.Format(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task ShowRemaining_ListsTheFindingsWithTheirPlaceAndContextAsync()
    {
        Finding left = Paragraph("b_cleaned.docx", 3, FindingKind.Email, "x@example.com", before: "Mail:", after: "nhé");
        Finding left2 = Cell("a_cleaned.xlsx", "KH", "B7", FindingKind.Phone, "0987654321");
        ExportViewModel export = await RunAsync(request =>
        [
            ExportTestData.Exported(request.Items[0]),
            ExportTestData.Exported(request.Items[1], verification: Remaining(left, left2)),
        ]);

        export.ShowRemainingCommand.Execute(export.Rows[1]);

        Assert.True(export.IsRemainingOpen);
        Assert.Same(export.Rows[1], export.RemainingRow);
        Assert.Equal("2 phát hiện còn sót trong b_cleaned.docx", export.RemainingTitleText);
        Assert.False(export.HasRemainingMore);
        Assert.Equal(["Email", "SĐT"], export.RemainingFindings.Select(item => item.Chip.Text));
        Assert.Equal("KH!B7", export.RemainingFindings[1].LocationText);
        Assert.Equal("x@example.com", export.RemainingFindings[0].ValueText);
        Assert.Equal("Mail: ", export.RemainingFindings[0].BeforeText);
        Assert.Equal(" nhé", export.RemainingFindings[0].AfterText);
        Assert.Equal(["Mail: ", "x@example.com", " nhé"], export.RemainingFindings[0].ContextPieces.Select(piece => piece.Text));

        export.CloseRemainingCommand.Execute(null);

        Assert.False(export.IsRemainingOpen);
        Assert.Empty(export.RemainingFindings);
        Assert.Null(export.RemainingRow);
    }

    [Fact]
    public async Task ShowRemaining_HidesTheValuesBehindBulletsLikeTheReviewAsync()
    {
        Finding left = Paragraph("b_cleaned.docx", 3, FindingKind.Email, "x@example.com", before: "Mail:", after: "nhé");
        ExportViewModel export = await RunAsync(
            request =>
            [
                ExportTestData.Exported(request.Items[0]),
                ExportTestData.Exported(request.Items[1], verification: Remaining(left)),
            ],
            AppSettings.Default with { HideValuesInReview = true });

        export.ShowRemainingCommand.Execute(export.Rows[1]);
        RemainingFindingViewModel finding = export.RemainingFindings[0];

        Assert.True(export.AreRemainingValuesHidden);
        Assert.Equal("•••••••••••••", finding.ValueText);
        Assert.Equal("••••• ", finding.BeforeText);
        Assert.DoesNotContain("example", string.Concat(finding.ContextPieces.Select(piece => piece.Text)), StringComparison.Ordinal);

        export.ToggleHideRemainingValuesCommand.Execute(null);

        Assert.False(export.AreRemainingValuesHidden);
        Assert.Equal("x@example.com", finding.ValueText);

        export.ToggleHideRemainingValuesCommand.Execute(null);

        Assert.Equal("•••••••••••••", finding.ValueText);
    }

    [Fact]
    public async Task ShowRemaining_ManyFindings_ListsTheFirstOnesAndSaysHowManyAreLeftAsync()
    {
        Finding[] many = [.. Enumerable.Range(0, 1005).Select(i => Cell("a_cleaned.xlsx", "S", "A" + (i + 1), FindingKind.Phone, "0987654321"))];
        ExportViewModel export = await RunAsync(request =>
        [
            ExportTestData.Exported(request.Items[0], verification: Remaining(many)),
            ExportTestData.Exported(request.Items[1]),
        ]);

        export.ShowRemainingCommand.Execute(export.Rows[0]);

        Assert.Equal(1000, export.RemainingFindings.Count);
        Assert.Equal("…và 5 phát hiện khác", export.RemainingMoreText);
        Assert.Equal("1.005 phát hiện còn sót trong a_cleaned.xlsx", export.RemainingTitleText);
    }

    [Fact]
    public async Task ShowRemaining_FileWithoutRemainingFindings_DoesNothingAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);

        export.ShowRemainingCommand.Execute(export.Rows[0]);
        export.ShowRemainingCommand.Execute(null);

        Assert.False(export.IsRemainingOpen);
    }

    [Fact]
    public async Task Done_RecentFiles_AreRecordedOnlyForTheFilesThatWereWrittenAsync()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 14, 9, 30, 0, TimeSpan.Zero));
        ExportViewModel export = await RunAsync(
            request =>
            [
                ExportTestData.NotExported(request.Items[0], FileExportStatus.Failed, FileErrorCode.Locked),
                ExportTestData.Exported(request.Items[1]),
            ],
            clock: clock);

        AppSettings saved = await _harness!.LoadSettingsAsync();

        Assert.True(export.IsDone);
        RecentFile recent = Assert.Single(saved.RecentFiles);
        Assert.Equal(PathOf("b.docx"), recent.Path);
        Assert.Equal(clock.Now, recent.CleanedAt);
    }

    [Fact]
    public async Task Done_RecentFiles_PutTheNewFilesOnTopOfTheOldOnesWithoutRepeatingAsync()
    {
        _harness = await ExportHarness.CreateAsync();
        Assert.True(await _harness.SettingsService.UpdateAsync(
            settings => settings.WithRecentFiles([PathOf("old.docx"), PathOf("A.XLSX")], new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)),
            TestContext.Current.CancellationToken));

        await _harness.RunAsync();
        AppSettings saved = await _harness.LoadSettingsAsync();

        Assert.Equal([PathOf("a.xlsx"), PathOf("b.docx"), PathOf("old.docx")], saved.RecentFiles.Select(file => file.Path));
    }

    [Fact]
    public async Task Done_NothingWritten_RecordsNoRecentFilesAsync()
    {
        await RunAsync(request => [.. request.Items.Select(item => ExportTestData.NotExported(item, FileExportStatus.Cancelled, FileErrorCode.Cancelled))]);

        Assert.Empty((await _harness!.LoadSettingsAsync()).RecentFiles);
        Assert.False(System.IO.File.Exists(Path.Combine(_harness.Root, "settings.json")));
    }

    [Fact]
    public async Task OutputFolders_OneFolder_OpensItWithTheFirstFileSelectedAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);
        string folder = Path.GetDirectoryName(ExportTestData.NewPath(export.Rows[0].Item.File))!;

        Assert.Equal([folder], export.OutputFolders);
        Assert.True(export.HasSingleOutputFolder);
        Assert.False(export.HasManyOutputFolders);

        await export.OpenFolderCommand.ExecuteAsync(null);

        Assert.Equal([ExportTestData.NewPath(export.Rows[0].Item.File)], _harness!.Shell.ShownFiles);
        Assert.False(export.HasActionMessage);
    }

    [Fact]
    public async Task OutputFolders_SeveralFolders_AreListedAndEachOneOpensAsync()
    {
        FileScanResult[] files =
        [
            File("one/a.xlsx", [Cell("one/a.xlsx", "S", "A1", FindingKind.Phone, "0912 345 678")], sheets: ["S"]),
            File("two/b.docx", [Paragraph("two/b.docx", 1, FindingKind.Email, "x@example.com")]),
            File("one/c.docx", [Paragraph("one/c.docx", 1, FindingKind.Email, "y@example.com")]),
        ];
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))], files: files);

        Assert.True(export.HasManyOutputFolders);
        Assert.Equal(2, export.OutputFolders.Count);

        await export.OpenFolderCommand.ExecuteAsync(export.OutputFolders[1]);

        Assert.Equal([ExportTestData.NewPath(files[1])], _harness!.Shell.ShownFiles);
    }

    [Fact]
    public async Task OpenFile_OpensTheNewFileAndReportsAFailureAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);

        await export.OpenFileCommand.ExecuteAsync(export.Rows[1]);

        Assert.Equal([ExportTestData.NewPath(export.Rows[1].Item.File)], _harness!.Shell.OpenedFiles);
        Assert.False(export.HasActionMessage);

        _harness.Shell.Succeeds = false;
        await export.OpenFileCommand.ExecuteAsync(export.Rows[0]);

        Assert.True(export.IsActionError);
        Assert.Equal("Không mở được. Hãy mở file hoặc thư mục bằng Explorer.", export.ActionMessage);

        export.DismissActionMessageCommand.Execute(null);

        Assert.False(export.HasActionMessage);
    }

    [Fact]
    public async Task OpenFile_FileThatWasNotWritten_DoesNothingAsync()
    {
        ExportViewModel export = await RunAsync(request =>
            [.. request.Items.Select(item => ExportTestData.NotExported(item, FileExportStatus.Failed, FileErrorCode.Locked))]);

        await export.OpenFileCommand.ExecuteAsync(export.Rows[0]);
        await export.OpenFolderCommand.ExecuteAsync(null);

        Assert.Empty(_harness!.Shell.OpenedFiles);
        Assert.Empty(_harness.Shell.OpenedFolders);
        Assert.Empty(_harness.Shell.ShownFiles);
    }

    [Fact]
    public async Task SaveReport_WritesTheWorkbookWhereThePickerSaysAndKeepsTheRuleWarningsAsync()
    {
        InvalidRule[] invalid = [new InvalidRule("custom.7", CustomRuleError.InvalidRegex)];
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))], invalidRules: invalid);
        string target = Path.Combine(_harness!.Root, "bao-cao.xlsx");
        _harness.Picker.SavePath = target;

        Assert.True(export.SaveReportCommand.CanExecute(null));
        await export.SaveReportCommand.ExecuteAsync(null);

        Assert.True(System.IO.File.Exists(target));
        Assert.Contains(export.Report!.Warnings, warning => warning.Kind == ReportWarningKind.InvalidRule && warning.Subject == "custom.7");
        Assert.Contains("custom.7", ReadAllText(target), StringComparison.Ordinal);
        Assert.Equal("Đã lưu báo cáo: bao-cao.xlsx", export.ActionMessage);
        Assert.False(export.IsActionError);

        (string name, string? folder) = Assert.Single(_harness.Picker.SavePrompts);
        Assert.Matches(@"^Veil_BaoCao_20261214_0930\.xlsx$", name);
        Assert.Equal(Path.GetDirectoryName(ExportTestData.NewPath(export.Rows[0].Item.File)), folder);
    }

    [Fact]
    public async Task SaveReport_TheReportNeverHoldsAValueOfTheFilesAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);
        string target = Path.Combine(_harness!.Root, "bao-cao.xlsx");
        _harness.Picker.SavePath = target;

        await export.SaveReportCommand.ExecuteAsync(null);
        string text = ReadAllText(target);

        Assert.DoesNotContain("0912 345 678", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ha@example.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("001095012345", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveReport_PickerCancelled_WritesNothingAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);
        _harness!.Picker.SavePath = null;

        await export.SaveReportCommand.ExecuteAsync(null);

        Assert.False(export.HasActionMessage);
        Assert.Empty(Directory.GetFiles(_harness.Root, "*.xlsx"));
    }

    [Fact]
    public async Task SaveReport_WriteFails_ShowsAnErrorAsync()
    {
        ExportViewModel export = await RunAsync(request => [.. request.Items.Select(item => ExportTestData.Exported(item))]);
        string blocker = Path.Combine(_harness!.Root, "blocker");
        await System.IO.File.WriteAllTextAsync(blocker, "x", TestContext.Current.CancellationToken);
        _harness.Picker.SavePath = Path.Combine(blocker, "bao-cao.xlsx");

        await export.SaveReportCommand.ExecuteAsync(null);

        Assert.True(export.IsActionError);
        Assert.Equal("Không lưu được báo cáo. Hãy chọn thư mục khác hoặc kiểm tra quyền ghi.", export.ActionMessage);
    }

    [Fact]
    public async Task SaveReport_BeforeTheExportEnds_IsNotAvailableAsync()
    {
        _harness = await ExportHarness.CreateAsync();

        Assert.False(_harness.ViewModel.SaveReportCommand.CanExecute(null));
        Assert.False(_harness.ViewModel.FinishCommand.CanExecute(null));
    }

    [Fact]
    public async Task Finish_RaisesTheEventOnlyWhenDoneAsync()
    {
        _harness = await ExportHarness.CreateAsync();
        ExportViewModel export = _harness.ViewModel;
        int finished = 0;
        export.Finished += (_, _) => finished++;

        Assert.False(export.FinishCommand.CanExecute(null));

        await _harness.RunAsync();

        Assert.True(export.FinishCommand.CanExecute(null));
        export.FinishCommand.Execute(null);
        Assert.Equal(1, finished);
        Assert.False(export.BackCommand.CanExecute(null));
    }

    private static string ReadAllText(string xlsxPath)
    {
        using ZipArchive archive = ZipFile.OpenRead(xlsxPath);
        var text = new StringBuilder();
        foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            text.Append(reader.ReadToEnd());
        }

        return text.ToString();
    }
}
