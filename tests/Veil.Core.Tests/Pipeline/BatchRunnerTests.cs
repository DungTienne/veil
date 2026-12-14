using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xls;
using Veil.Core.Tests.Documents.Xlsx;
using Veil.Core.Tests.Profiles;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The batch scan on generated files full of fake data (and the .xls fixtures).</summary>
public sealed class BatchRunnerTests : IDisposable
{
    private const string FakePhone = "0912345678";
    private const string FakeEmail = "a.nguyen@example.com";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-batch-" + Guid.NewGuid().ToString("N"))).FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    // ---- fixtures ----

    private string PathOf(string name) => Path.Combine(_folder, name);

    private string CreateDocx(string name)
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(
            DocxTestFileBuilder.ParaText($"Liên hệ {FakePhone} hoặc {FakeEmail}"),
            DocxTestFileBuilder.ParaText("Không có gì ở đây"),
            DocxTestFileBuilder.ParaText("Số khác 0987654321"));
        return builder.Save(PathOf(name));
    }

    // Sheets of a header row and three rows of fake phones and emails each; the third sheet is hidden.
    private string CreateWorkbook(string name, int sheetCount = 3)
    {
        var builder = new XlsxTestFileBuilder();
        for (int s = 0; s < sheetCount; s++)
        {
            XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet($"Sheet {s + 1}", s == 2 ? "hidden" : null);
            sheet.AddRow(1, builder.Shared("A1", "Phone"), builder.Shared("B1", "Email"));
            for (int r = 2; r <= 4; r++)
            {
                sheet.AddRow(r, builder.Shared($"A{r}", $"09123456{s}{r}"), builder.Shared($"B{r}", $"user{s}{r}@example.com"));
            }
        }

        return builder.Save(PathOf(name));
    }

    private string CreateWorkbookWithAndWithoutHeader(string name)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Địa chỉ liên hệ"));
        data.AddRow(2, builder.Shared("A2", "An"), builder.Shared("B2", "Số 1 Lê Lợi"));

        // No header can be guessed here (a numeric cell in the first row), so the column rules do nothing.
        XlsxTestFileBuilder.SheetSpec noHeader = builder.AddSheet("NoHeader");
        noHeader.AddRow(1, builder.Shared("A1", "Địa chỉ"), XlsxTestFileBuilder.Number("B1", "1"));
        noHeader.AddRow(2, builder.Shared("A2", "Số 9 Nguyễn Huệ"), builder.Shared("B2", "Nội bộ"));

        // A sheet without any cell text is not "without header".
        builder.AddSheet("Empty");
        return builder.Save(PathOf(name));
    }

    private string CopyXls(string fixture)
    {
        string path = PathOf(fixture);
        File.Copy(XlsFixtures.Path(fixture), path);
        return path;
    }

    private string WriteBytes(string name, byte[] bytes)
    {
        string path = PathOf(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static BatchRunner CreateRunner(ILogger<BatchRunner>? logger = null, params IDocumentHandler[] handlers) =>
        new(handlers.Length == 0 ? [new DocxHandler(), new XlsxHandler(), new XlsHandler()] : handlers, logger);

    private static Task<ScanJob> ScanAsync(
        IReadOnlyList<string> paths,
        Profile? profile = null,
        BatchOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        PauseGate? pause = null,
        CancellationToken? ct = null,
        BatchRunner? runner = null,
        Func<int, bool>? skip = null) =>
        (runner ?? CreateRunner()).ScanAsync(paths, profile ?? PipelineTestData.Default(), options ?? new BatchOptions(2), progress, pause, skip, ct ?? Token);

    private static ColumnRule ColumnRuleFor(string header, bool enabled = true) =>
        new("custom.column", "Column", enabled, new RedactionOptions(RedactionMethod.MaskAll), header);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static XlsxLocation SheetLocation(Finding finding) => Assert.IsType<XlsxLocation>(finding.Location);

    private sealed class CollectingProgress : IProgress<ScanProgress>
    {
        public ConcurrentQueue<ScanProgress> Reports { get; } = new();

        public Action<ScanProgress>? OnReport { get; set; }

        public void Report(ScanProgress value)
        {
            Reports.Enqueue(value);
            OnReport?.Invoke(value);
        }
    }

    // ---- scanning ----

    [Fact]
    public async Task ScanAsync_DocxXlsxAndXlsInOneBatch_ScansEveryFileInInputOrderAsync()
    {
        string docx = CreateDocx("letter.docx");
        string xlsx = CreateWorkbook("book.xlsx");
        string xls = CopyXls("basic.xls");

        ScanJob job = await ScanAsync([docx, xlsx, xls]);

        Assert.Equal([docx, xlsx, xls], job.Files.Select(file => file.Path));
        Assert.All(job.Files, file =>
        {
            Assert.Equal(FileScanState.Scanned, file.Status);
            Assert.Null(file.Error);
            Assert.NotEmpty(file.Findings);
            Assert.NotNull(file.Source);
            Assert.Equal(FileStamp.Read(file.Path), file.Stamp);
            Assert.Equal(file.Findings.Count, file.CountsByKind.Values.Sum());
        });
        Assert.Equal("test", job.Profile.Name);

        FileScanResult docxResult = job.Files[0];
        Assert.Equal([FakePhone, FakeEmail, "0987654321"], docxResult.Findings.Select(finding => finding.Value));
        Assert.Empty(docxResult.Sheets);
        Assert.Null(docxResult.XlsLost);

        FileScanResult xlsxResult = job.Files[1];
        Assert.Equal(["Sheet 1", "Sheet 2", "Sheet 3"], xlsxResult.Sheets);
        Assert.Equal(18, xlsxResult.Findings.Count);
        Assert.Equal(9, xlsxResult.CountsByKind[FindingKind.Phone]);
        Assert.Equal(9, xlsxResult.CountsByKind[FindingKind.Email]);
        Assert.Null(xlsxResult.XlsLost);

        FileScanResult xlsResult = job.Files[2];
        Assert.Equal(["Khách hàng", "Đơn hàng", "Sheet ẩn", "Sheet rất ẩn"], xlsResult.Sheets);
        Assert.NotNull(xlsResult.XlsLost);
        Assert.True(xlsResult.XlsLost.IsKnown);
    }

    [Fact]
    public async Task ScanAsync_Workbook_OrdersFindingsBySheetThenByReadingOrderAsync()
    {
        string xlsx = CreateWorkbook("book.xlsx");

        ScanJob job = await ScanAsync([xlsx], options: new BatchOptions(1, 8));

        List<int> sheetIndexes = [.. job.Files[0].Findings.Select(finding => SheetLocation(finding).SheetIndex)];
        Assert.Equal(sheetIndexes.Order(), sheetIndexes);
        Assert.Equal([0, 1, 2], sheetIndexes.Distinct());

        // Inside a sheet: rows in order, and in a row the phone (column A) before the email (column B).
        List<string?> firstSheetCells = [.. job.Files[0].Findings.Where(finding => SheetLocation(finding).SheetIndex == 0).Select(finding => SheetLocation(finding).CellReference)];
        Assert.Equal(["A2", "B2", "A3", "B3", "A4", "B4"], firstSheetCells);
    }

    [Fact]
    public async Task ScanAsync_RepeatedAndWithDifferentParallelism_GivesTheSameFindingsInTheSameOrderAsync()
    {
        string[] paths =
        [
            CreateDocx("a.docx"),
            CreateWorkbook("b.xlsx"),
            CreateWorkbook("c.xlsx", sheetCount: 6),
            CopyXls("basic.xls"),
            CreateDocx("d.docx"),
            CreateWorkbook("e.xlsx", sheetCount: 2),
        ];

        ScanJob first = await ScanAsync(paths, options: new BatchOptions(1, 1));
        ScanJob second = await ScanAsync(paths, options: new BatchOptions(1, 1));
        ScanJob parallel = await ScanAsync(paths, options: new BatchOptions(4, 8));
        ScanJob parallelAgain = await ScanAsync(paths, options: new BatchOptions(3, 2));

        foreach (ScanJob other in new[] { second, parallel, parallelAgain })
        {
            Assert.Equal(first.Files.Count, other.Files.Count);
            for (int i = 0; i < paths.Length; i++)
            {
                Assert.Equal(first.Files[i].Path, other.Files[i].Path);
                Assert.Equal(first.Files[i].Findings, other.Files[i].Findings);
                Assert.Equal(first.Files[i].AllowedCount, other.Files[i].AllowedCount);
                Assert.Equal(first.Files[i].Sheets, other.Files[i].Sheets);
                Assert.Equal(first.Files[i].CountsByKind.OrderBy(pair => pair.Key), other.Files[i].CountsByKind.OrderBy(pair => pair.Key));
            }
        }
    }

    [Fact]
    public async Task ScanAsync_AllowedValues_AreCountedAndNotReportedAsync()
    {
        string docx = CreateDocx("letter.docx");
        Profile profile = PipelineTestData.Default(new AllowlistEntry("0987654321", "Hotline"));

        ScanJob job = await ScanAsync([docx], profile);

        Assert.Equal(1, job.Files[0].AllowedCount);
        Assert.DoesNotContain(job.Files[0].Findings, finding => finding.Value == "0987654321");
        Assert.Equal(2, job.Files[0].Findings.Count);
    }

    [Fact]
    public async Task ScanAsync_InvalidRule_IsReportedOnTheJobAsync()
    {
        string docx = CreateDocx("letter.docx");
        Profile profile = PipelineTestData.WithRules([PipelineTestData.Regex("custom.broken", "(unclosed")]);

        ScanJob job = await ScanAsync([docx], profile);

        Assert.Equal(["custom.broken"], job.InvalidRules.Select(rule => rule.RuleId));
        Assert.Empty(job.TimedOutRuleIds);
        Assert.Equal(FileScanState.Scanned, job.Files[0].Status);
    }

    [Fact]
    public async Task ScanAsync_NoFiles_GivesAnEmptyJobAsync()
    {
        ScanJob job = await ScanAsync([]);

        Assert.Empty(job.Files);
    }

    // ---- header information ----

    [Fact]
    public async Task ScanAsync_WithAnEnabledColumnRule_ListsTheSheetsWithoutAHeaderAsync()
    {
        string xlsx = CreateWorkbookWithAndWithoutHeader("book.xlsx");
        Profile profile = PipelineTestData.WithRules([ColumnRuleFor("Địa chỉ")]);

        ScanJob job = await ScanAsync([xlsx], profile);

        Assert.Equal(["NoHeader"], job.Files[0].SheetsWithoutHeader);
        Assert.Equal(["Data", "NoHeader", "Empty"], job.Files[0].Sheets);
    }

    [Fact]
    public async Task ScanAsync_WithAnEnabledRowConditionRule_ListsTheSheetsWithoutAHeaderAsync()
    {
        string xlsx = CreateWorkbookWithAndWithoutHeader("book.xlsx");
        var rule = new RowConditionRule("custom.row", "Row", true, new RedactionOptions(RedactionMethod.Remove), "Phân loại", "Nội bộ");
        Profile profile = PipelineTestData.WithRules([rule]);

        ScanJob job = await ScanAsync([xlsx], profile);

        Assert.Equal(["NoHeader"], job.Files[0].SheetsWithoutHeader);
    }

    [Fact]
    public async Task ScanAsync_WithoutAnEnabledColumnOrRowRule_DoesNotComputeSheetsWithoutAHeaderAsync()
    {
        string xlsx = CreateWorkbookWithAndWithoutHeader("book.xlsx");

        ScanJob defaultProfile = await ScanAsync([xlsx]);
        ScanJob disabledRule = await ScanAsync([xlsx], PipelineTestData.WithRules([ColumnRuleFor("Địa chỉ", enabled: false)]));

        Assert.Empty(defaultProfile.Files[0].SheetsWithoutHeader);
        Assert.Empty(disabledRule.Files[0].SheetsWithoutHeader);
    }

    [Fact]
    public async Task ScanAsync_XlsWithAColumnRule_OnlyListsSheetsOfTheFileAsync()
    {
        string xls = CopyXls("basic.xls");
        Profile profile = PipelineTestData.WithRules([ColumnRuleFor("Số điện thoại")]);

        ScanJob job = await ScanAsync([xls], profile);

        Assert.Equal(FileScanState.Scanned, job.Files[0].Status);
        Assert.All(job.Files[0].SheetsWithoutHeader, name => Assert.Contains(name, job.Files[0].Sheets));
    }

    // ---- .xls ----

    [Fact]
    public async Task ScanAsync_XlsWithLostParts_FillsXlsLostAsync()
    {
        string xls = CopyXls("lost-parts.xls");

        ScanJob job = await ScanAsync([xls]);

        FileScanResult result = job.Files[0];
        Assert.Equal(FileScanState.Scanned, result.Status);
        Assert.NotNull(result.XlsLost);
        Assert.True(result.XlsLost.IsKnown);
        Assert.True(result.XlsLost.HasAny);
    }

    // ---- failures ----

    [Fact]
    public async Task ScanAsync_EncryptedXlsAndDamagedFiles_FailWithACodeAndTheOthersAreScannedAsync()
    {
        string good1 = CreateDocx("good1.docx");
        string encrypted = CopyXls("encrypted.xls");
        string brokenXlsx = WriteBytes("broken.xlsx", [.. "this is not a zip"u8]);
        string brokenDocx = WriteBytes("broken.docx", [.. "this is not a zip"u8]);
        string good2 = CreateWorkbook("good2.xlsx");

        ScanJob job = await ScanAsync([good1, encrypted, brokenXlsx, brokenDocx, good2]);

        Assert.Equal(
            [FileScanState.Scanned, FileScanState.Failed, FileScanState.Failed, FileScanState.Failed, FileScanState.Scanned],
            job.Files.Select(file => file.Status));
        Assert.Equal(FileErrorCode.PasswordProtected, job.Files[1].Error);
        Assert.Equal(FileErrorCode.Corrupted, job.Files[2].Error);
        Assert.Equal(FileErrorCode.Corrupted, job.Files[3].Error);
        Assert.Null(job.Files[0].Error);
        Assert.All(new[] { job.Files[1], job.Files[2], job.Files[3] }, file =>
        {
            Assert.Empty(file.Findings);
            Assert.Empty(file.Sheets);
            Assert.Null(file.XlsLost);
            Assert.Empty(file.CountsByKind);
        });
        Assert.NotEmpty(job.Files[0].Findings);
        Assert.NotEmpty(job.Files[4].Findings);
    }

    [Fact]
    public async Task ScanAsync_WorkbookWithADamagedSheet_FailsTheFileWithCorruptedAsync()
    {
        var builder = new XlsxTestFileBuilder();
        for (int s = 0; s < 4; s++)
        {
            XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet($"Sheet {s + 1}");
            sheet.AddRow(1, builder.Shared("A1", $"09123456{s}0"));
            if (s == 1)
            {
                sheet.RawXml = "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\"";
            }
        }

        string broken = builder.Save(PathOf("damaged-sheet.xlsx"));
        string good = CreateWorkbook("good.xlsx");

        ScanJob job = await ScanAsync([broken, good], options: new BatchOptions(2, 1));

        Assert.Equal(FileScanState.Failed, job.Files[0].Status);
        Assert.Equal(FileErrorCode.Corrupted, job.Files[0].Error);
        Assert.Equal(FileScanState.Scanned, job.Files[1].Status);
    }

    [Fact]
    public async Task ScanAsync_UnsupportedExtension_FailsWithUnsupportedFormatAndHasNoSourceAsync()
    {
        string text = WriteBytes("notes.txt", [.. "call 0912345678"u8]);

        ScanJob job = await ScanAsync([text]);

        FileScanResult result = job.Files[0];
        Assert.Equal(FileScanState.Failed, result.Status);
        Assert.Equal(FileErrorCode.UnsupportedFormat, result.Error);
        Assert.Null(result.Source);
        Assert.Null(result.Stamp);
        Assert.Equal(text, result.Path);
    }

    [Theory]
    [InlineData("missing.docx")]
    [InlineData("missing.xlsx")]
    [InlineData("missing.xls")]
    public async Task ScanAsync_MissingFile_FailsWithNotFoundAsync(string name)
    {
        string good = CreateDocx("good.docx");

        ScanJob job = await ScanAsync([PathOf(name), good]);

        Assert.Equal(FileScanState.Failed, job.Files[0].Status);
        Assert.Equal(FileErrorCode.NotFound, job.Files[0].Error);
        Assert.NotNull(job.Files[0].Source);
        Assert.Null(job.Files[0].Stamp);
        Assert.Equal(FileScanState.Scanned, job.Files[1].Status);
    }

    [Fact]
    public async Task ScanAsync_MissingFolder_FailsWithNotFoundAsync()
    {
        ScanJob job = await ScanAsync([Path.Combine(_folder, "no-such-folder", "file.xlsx")]);

        Assert.Equal(FileErrorCode.NotFound, job.Files[0].Error);
    }

    [Fact]
    public async Task ScanAsync_PathThatCannotBeMadeAbsolute_FailsWithNotFoundAsync()
    {
        ScanJob job = await ScanAsync(["   "]);

        Assert.Equal(FileScanState.Failed, job.Files[0].Status);
        Assert.Equal(FileErrorCode.NotFound, job.Files[0].Error);
    }

    [Fact]
    public async Task ScanAsync_NoHandlerForTheType_FailsWithUnsupportedFormatAsync()
    {
        string xlsx = CreateWorkbook("book.xlsx");
        string docx = CreateDocx("letter.docx");
        BatchRunner runner = CreateRunner(logger: null, new DocxHandler());

        ScanJob job = await ScanAsync([xlsx, docx], runner: runner);

        Assert.Equal(FileErrorCode.UnsupportedFormat, job.Files[0].Error);
        Assert.Equal(FileScanState.Scanned, job.Files[1].Status);
    }

    [Fact]
    public async Task ScanAsync_FileOpenForWriting_FailsWithLockedAsync()
    {
        string locked = CreateDocx("locked.docx");
        string good = CreateDocx("good.docx");
        using var writer = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        ScanJob job = await ScanAsync([locked, good]);

        Assert.Equal(FileErrorCode.Locked, job.Files[0].Error);
        Assert.Equal(FileScanState.Scanned, job.Files[1].Status);
    }

    [Fact]
    public async Task ScanAsync_HandlerThrowsIoErrors_MapsThemToLockedAsync()
    {
        string docx = CreateDocx("letter.docx");
        var denied = new FakeHandler(DocumentType.Docx, () => throw new UnauthorizedAccessException("denied"));
        var sharing = new FakeHandler(DocumentType.Docx, () => throw new IOException("busy", unchecked((int)0x80070020)));

        ScanJob deniedJob = await ScanAsync([docx], runner: CreateRunner(null, denied));
        ScanJob sharingJob = await ScanAsync([docx], runner: CreateRunner(null, sharing));

        Assert.Equal(FileErrorCode.Locked, deniedJob.Files[0].Error);
        Assert.Equal(FileErrorCode.Locked, sharingJob.Files[0].Error);
    }

    [Fact]
    public async Task ScanAsync_UnexpectedException_FailsTheFileLogsTheTypeOnlyAndTheOthersContinueAsync()
    {
        string docx = CreateDocx("letter.docx");
        string xlsx = CreateWorkbook("book.xlsx");
        var logger = new CapturingLogger<BatchRunner>();
        var thrower = new FakeHandler(DocumentType.Docx, () => throw new InvalidOperationException($"secret {FakePhone} {FakeEmail}"));
        BatchRunner runner = CreateRunner(logger, thrower, new XlsxHandler());

        ScanJob job = await ScanAsync([docx, xlsx], options: new BatchOptions(1), runner: runner);

        Assert.Equal(FileScanState.Failed, job.Files[0].Status);
        Assert.Equal(FileErrorCode.Corrupted, job.Files[0].Error);
        Assert.Equal(FileScanState.Scanned, job.Files[1].Status);
        var error = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains(nameof(InvalidOperationException), error.Message, StringComparison.Ordinal);
        Assert.Contains("letter.docx", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePhone, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeEmail, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScanAsync_XlsxHandlerThatIsNotTheXlsxHandler_IsReadInOnePassAndSheetsComeFromTheSegmentsAsync()
    {
        string xlsx = PathOf("fake.xlsx");
        await File.WriteAllTextAsync(xlsx, "placeholder", Token);
        string documentId = DocumentSource.FromFile(xlsx).DocumentId;
        List<TextSegment> segments =
        [
            new(new XlsxLocation(documentId, 0, "One", XlsxPart.Cell, "A1"), FakePhone, Context: "Phone"),
            new(new XlsxLocation(documentId, 2, "Three", XlsxPart.Cell, "A1"), "0987654321"),
        ];
        var fake = new FakeHandler(DocumentType.Xlsx, segments);
        Profile profile = PipelineTestData.WithRules([ColumnRuleFor("Phone")]);

        ScanJob job = await ScanAsync([xlsx], profile, runner: CreateRunner(null, fake));

        FileScanResult result = job.Files[0];
        Assert.Equal(FileScanState.Scanned, result.Status);
        Assert.Equal(["One", "Three"], result.Sheets);
        Assert.Equal(["Three"], result.SheetsWithoutHeader);
        Assert.Equal(2, result.Findings.Count);
    }

    // ---- cancellation and pause ----

    [Fact]
    public async Task ScanAsync_CancelledBetweenFiles_KeepsFinishedFilesAndMarksTheRestCancelledWithoutThrowingAsync()
    {
        string[] paths = [.. Enumerable.Range(0, 5).Select(i => CreateDocx($"file{i}.docx"))];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new CollectingProgress
        {
            OnReport = report =>
            {
                if (report is { FileIndex: 1, State: FileScanState.Scanned })
                {
                    cts.Cancel();
                }
            },
        };

        ScanJob job = await ScanAsync(paths, options: new BatchOptions(1), progress: progress, ct: cts.Token);

        Assert.Equal(5, job.Files.Count);
        Assert.Equal([FileScanState.Scanned, FileScanState.Scanned], job.Files.Take(2).Select(file => file.Status));
        Assert.NotEmpty(job.Files[0].Findings);
        Assert.NotEmpty(job.Files[1].Findings);
        Assert.All(job.Files.Skip(2), file =>
        {
            Assert.Equal(FileScanState.Cancelled, file.Status);
            Assert.Equal(FileErrorCode.Cancelled, file.Error);
            Assert.Empty(file.Findings);
        });

        // Every file, cancelled ones included, got a final report.
        Assert.Equal(5, progress.Reports.Count(report => report.Result is not null));
        Assert.Equal(paths, job.Files.Select(file => file.Path));
    }

    [Fact]
    public async Task ScanAsync_CancelledWhileFilesAreInProgress_CancelsThemWithoutFindingsAsync()
    {
        string[] paths = [.. Enumerable.Range(0, 4).Select(i => i % 2 == 0 ? CreateDocx($"file{i}.docx") : CreateWorkbook($"file{i}.xlsx"))];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var pause = new PauseGate();
        pause.Pause();
        int started = 0;
        var progress = new CollectingProgress
        {
            OnReport = report =>
            {
                if (report.State == FileScanState.Scanning && Interlocked.Increment(ref started) == 2)
                {
                    cts.CancelAfter(50);
                }
            },
        };

        ScanJob job = await ScanAsync(paths, options: new BatchOptions(2, 2), progress: progress, pause: pause, ct: cts.Token);

        Assert.All(job.Files, file =>
        {
            Assert.Equal(FileScanState.Cancelled, file.Status);
            Assert.Equal(FileErrorCode.Cancelled, file.Error);
            Assert.Empty(file.Findings);
        });
        Assert.True(pause.IsPaused);
    }

    [Fact]
    public async Task ScanAsync_AlreadyCancelledToken_ReturnsEveryFileCancelledAsync()
    {
        string docx = CreateDocx("letter.docx");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        ScanJob job = await ScanAsync([docx, PathOf("missing.docx")], ct: cts.Token);

        Assert.All(job.Files, file => Assert.Equal(FileScanState.Cancelled, file.Status));
    }

    [Fact]
    public async Task ScanAsync_Paused_MakesNoProgressUntilResumedAsync()
    {
        string[] paths = [CreateDocx("a.docx"), CreateWorkbook("b.xlsx")];
        var pause = new PauseGate();
        pause.Pause();
        var progress = new CollectingProgress();

        Task<ScanJob> scan = ScanAsync(paths, progress: progress, pause: pause);
        await Task.Delay(400, Token);

        Assert.False(scan.IsCompleted);
        Assert.DoesNotContain(progress.Reports, report => report.Result is not null);

        pause.Resume();
        ScanJob job = await scan.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.All(job.Files, file => Assert.Equal(FileScanState.Scanned, file.Status));
    }

    [Fact]
    public async Task ScanAsync_CancelledWhilePaused_ReturnsPromptlyAsync()
    {
        string docx = CreateDocx("letter.docx");
        var pause = new PauseGate();
        pause.Pause();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);

        Task<ScanJob> scan = ScanAsync([docx], pause: pause, ct: cts.Token);
        await Task.Delay(100, Token);
        await cts.CancelAsync();
        ScanJob job = await scan.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(FileScanState.Cancelled, job.Files[0].Status);
    }

    // ---- skipping files that wait ----

    [Fact]
    public async Task ScanAsync_SkippedFile_IsCancelledWithoutBeingReadAndTheOthersAreScannedAsync()
    {
        string first = CreateDocx("first.docx");
        string dropped = CreateDocx("dropped.docx");
        string last = CreateWorkbook("last.xlsx");
        int reads = 0;
        var counting = new FakeHandler(DocumentType.Docx, () => Interlocked.Increment(ref reads));
        BatchRunner runner = CreateRunner(null, counting, new XlsxHandler());
        var progress = new CollectingProgress();

        // Locked for writing: opening it would fail with Locked, so Cancelled shows it was never opened.
        using var writer = new FileStream(dropped, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        ScanJob job = await ScanAsync([first, dropped, last], options: new BatchOptions(1), progress: progress, runner: runner, skip: index => index == 1);

        Assert.Equal(FileScanState.Scanned, job.Files[0].Status);
        Assert.Equal(FileScanState.Cancelled, job.Files[1].Status);
        Assert.Equal(FileErrorCode.Cancelled, job.Files[1].Error);
        Assert.Empty(job.Files[1].Findings);
        Assert.Equal(FileScanState.Scanned, job.Files[2].Status);
        Assert.NotEmpty(job.Files[2].Findings);
        Assert.Equal(1, reads);

        // The skipped file still gets one final report, and never a "scanning" one.
        Assert.Single(progress.Reports, report => report is { FileIndex: 1, Result: not null, State: FileScanState.Cancelled });
        Assert.DoesNotContain(progress.Reports, report => report is { FileIndex: 1, State: FileScanState.Scanning });
    }

    [Fact]
    public async Task ScanAsync_SkipDecidedWhenTheFilesTurnComes_DropsAFileFlaggedWhileAnotherIsRunningAsync()
    {
        string[] paths = [.. Enumerable.Range(0, 3).Select(i => CreateDocx($"file{i}.docx"))];
        bool dropLast = false;
        var progress = new CollectingProgress
        {
            OnReport = report =>
            {
                // The user drops the last file while the first one is still being scanned.
                if (report is { FileIndex: 0, State: FileScanState.Scanning })
                {
                    Volatile.Write(ref dropLast, true);
                }
            },
        };

        ScanJob job = await ScanAsync(paths, options: new BatchOptions(1), progress: progress, skip: index => index == 2 && Volatile.Read(ref dropLast));

        Assert.Equal([FileScanState.Scanned, FileScanState.Scanned, FileScanState.Cancelled], job.Files.Select(file => file.Status));
        Assert.Equal(FileErrorCode.Cancelled, job.Files[2].Error);
    }

    [Fact]
    public async Task ScanAsync_SkipNeverTrue_GivesTheSameResultAsWithoutSkipAsync()
    {
        string[] paths = [CreateDocx("a.docx"), CreateWorkbook("b.xlsx"), CopyXls("basic.xls")];
        var asked = new ConcurrentQueue<int>();

        ScanJob without = await ScanAsync(paths, options: new BatchOptions(1, 1));
        ScanJob with = await ScanAsync(paths, options: new BatchOptions(1, 1), skip: index =>
        {
            asked.Enqueue(index);
            return false;
        });

        Assert.Equal([0, 1, 2], asked.Order());
        Assert.Equal(without.Files.Select(file => file.Status), with.Files.Select(file => file.Status));
        Assert.Equal(without.Files.Select(file => file.Findings.Count), with.Files.Select(file => file.Findings.Count));
        Assert.Equal(without.Files.Select(file => file.Error), with.Files.Select(file => file.Error));
    }

    [Fact]
    public async Task ScanAsync_NullSkip_ScansEveryFileAsync()
    {
        string[] paths = [CreateDocx("a.docx"), CreateDocx("b.docx")];

        ScanJob job = await ScanAsync(paths, skip: null);

        Assert.All(job.Files, file => Assert.Equal(FileScanState.Scanned, file.Status));
    }

    [Fact]
    public async Task ScanAsync_SkipForAFileWithAnUnsupportedType_KeepsTheFailureAsync()
    {
        string pdf = WriteBytes("scan.pdf", [.. "x"u8]);

        ScanJob job = await ScanAsync([pdf], skip: _ => true);

        // A file that cannot be scanned anyway keeps its own error; skip is only asked for files that would be opened.
        Assert.Equal(FileScanState.Failed, job.Files[0].Status);
        Assert.Equal(FileErrorCode.UnsupportedFormat, job.Files[0].Error);
    }

    // ---- progress ----

    [Fact]
    public async Task ScanAsync_Progress_QueuesEveryFileThenReportsSheetsAndOneFinalResultPerFileAsync()
    {
        string docx = CreateDocx("letter.docx");
        string xlsx = CreateWorkbook("book.xlsx");
        string broken = WriteBytes("broken.docx", [.. "nope"u8]);
        var progress = new CollectingProgress();

        ScanJob job = await ScanAsync([docx, xlsx, broken], options: new BatchOptions(2, 2), progress: progress);

        List<ScanProgress> reports = [.. progress.Reports];
        Assert.Equal([FileScanState.Queued, FileScanState.Queued, FileScanState.Queued], reports.Take(3).Select(report => report.State));
        Assert.Equal([0, 1, 2], reports.Take(3).Select(report => report.FileIndex));

        for (int i = 0; i < 3; i++)
        {
            ScanProgress final = Assert.Single(reports, report => report.FileIndex == i && report.Result is not null);
            Assert.Same(job.Files[i], final.Result);
            Assert.Equal(job.Files[i].Status, final.State);
            Assert.Equal(job.Files[i].Findings.Count, final.FindingsSoFar);
            Assert.Contains(reports, report => report.FileIndex == i && report.State == FileScanState.Scanning && report.Result is null);
        }

        List<ScanProgress> sheetReports = [.. reports.Where(report => report is { FileIndex: 1, CurrentSheetName: not null })];
        Assert.Equal(3, sheetReports.Count);
        Assert.All(sheetReports, report => Assert.Equal(3, report.SheetsTotal));
        Assert.Equal(["Sheet 1", "Sheet 2", "Sheet 3"], sheetReports.Select(report => report.CurrentSheetName).Order());
        Assert.Equal([1, 2, 3], sheetReports.Select(report => report.SheetsDone).Order());
        Assert.Equal(18, sheetReports.Max(report => report.FindingsSoFar));
    }

    // ---- guarantees ----

    [Fact]
    public async Task ScanAsync_NeverChangesTheSourceFilesAsync()
    {
        string[] paths =
        [
            CreateDocx("letter.docx"),
            CreateWorkbook("book.xlsx"),
            CopyXls("basic.xls"),
            CopyXls("encrypted.xls"),
            CopyXls("lost-parts.xls"),
            WriteBytes("broken.xlsx", [.. "nope"u8]),
        ];
        Dictionary<string, string> before = paths.ToDictionary(path => path, Hash);
        Dictionary<string, DateTime> writeTimes = paths.ToDictionary(path => path, File.GetLastWriteTimeUtc);

        _ = await ScanAsync(paths, options: new BatchOptions(3, 3));

        foreach (string path in paths)
        {
            Assert.Equal(before[path], Hash(path));
            Assert.Equal(writeTimes[path], File.GetLastWriteTimeUtc(path));
        }

        // Only the sources are in the folder: the scan wrote nothing.
        Assert.Equal(paths.Length, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public async Task ScanAsync_PrintedResults_NeverContainFindingValuesOrProfileContentAsync()
    {
        string docx = CreateDocx("letter.docx");
        string xlsx = CreateWorkbook("book.xlsx");
        var progress = new CollectingProgress();
        Profile profile = PipelineTestData.WithRules(
            [PipelineTestData.Keywords("custom.kw", RedactionMethod.Remove, "KW", "secretkeyword")],
            new AllowlistEntry("allowed-secret-value", "note"));

        ScanJob job = await ScanAsync([docx, xlsx], profile, progress: progress);

        List<string> printed = [job.ToString(), .. job.Files.Select(file => file.ToString()), .. progress.Reports.Select(report => report.ToString())];
        Assert.All(printed, text =>
        {
            Assert.DoesNotContain(FakePhone, text, StringComparison.Ordinal);
            Assert.DoesNotContain(FakeEmail, text, StringComparison.Ordinal);
            Assert.DoesNotContain("0987654321", text, StringComparison.Ordinal);
            Assert.DoesNotContain("example.com", text, StringComparison.Ordinal);
            Assert.DoesNotContain("secretkeyword", text, StringComparison.Ordinal);
            Assert.DoesNotContain("allowed-secret-value", text, StringComparison.Ordinal);
        });
        Assert.Contains("letter.docx", job.Files[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScanAsync_Logging_WritesFileNamesAndCountsButNeverValuesAsync()
    {
        string docx = CreateDocx("letter.docx");
        string xlsx = CreateWorkbook("book.xlsx");
        string encrypted = CopyXls("encrypted.xls");
        var logger = new CapturingLogger<BatchRunner>();

        _ = await ScanAsync([docx, xlsx, encrypted], options: new BatchOptions(1), runner: CreateRunner(logger));

        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Information && entry.Message.StartsWith("Scanning letter.docx", StringComparison.Ordinal));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Information && entry.Message.StartsWith("Scanned book.xlsx: 3 sheets, 18 findings", StringComparison.Ordinal));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("encrypted.xls", StringComparison.Ordinal) && entry.Message.Contains("PasswordProtected", StringComparison.Ordinal));
        Assert.Contains(logger.Entries, entry => entry.Message.StartsWith("Scan finished: 3 files, 2 scanned, 1 failed, 0 cancelled", StringComparison.Ordinal));
        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain(FakePhone, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("example.com", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(_folder, entry.Message, StringComparison.Ordinal);
        });
    }

    // ---- arguments and small types ----

    [Fact]
    public async Task ScanAsync_InvalidArguments_ThrowAsync()
    {
        BatchRunner runner = CreateRunner();
        Profile profile = PipelineTestData.Default();

        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.ScanAsync(null!, profile, new BatchOptions(1), ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.ScanAsync([], null!, new BatchOptions(1), ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.ScanAsync([], profile, null!, ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.ScanAsync([null!], profile, new BatchOptions(1), ct: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => runner.ScanAsync([], profile, new BatchOptions(0), ct: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => runner.ScanAsync([], profile, new BatchOptions(1, 0), ct: Token));
        Assert.Throws<ArgumentNullException>(() => new BatchRunner(null!));
    }

    [Fact]
    public void BatchOptions_DefaultSheetLimit_IsProcessorsMinusOneAtLeastOne()
    {
        var options = new BatchOptions(3);

        Assert.Equal(3, options.MaxParallelFiles);
        Assert.Equal(Math.Max(1, Environment.ProcessorCount - 1), options.MaxParallelSheets);
    }

    [Fact]
    public async Task FileStamp_Read_ChangesWhenTheFileIsEditedAsync()
    {
        string path = CreateDocx("letter.docx");
        FileStamp before = FileStamp.Read(path);

        Assert.Equal(before, FileStamp.Read(path));

        await File.AppendAllTextAsync(path, "x", Token);
        File.SetLastWriteTimeUtc(path, before.LastWriteTimeUtc.AddMinutes(1));

        Assert.NotEqual(before, FileStamp.Read(path));
        Assert.Throws<FileNotFoundException>(() => FileStamp.Read(PathOf("missing.docx")));
    }

    // A handler for the unexpected paths: it throws, or returns fixed segments. It writes nothing.
    private sealed class FakeHandler : IDocumentHandler
    {
        private readonly Action? _throw;
        private readonly List<TextSegment> _segments = [];

        public FakeHandler(DocumentType type, Action action)
        {
            Type = type;
            _throw = action;
        }

        public FakeHandler(DocumentType type, List<TextSegment> segments)
        {
            Type = type;
            _segments = segments;
        }

        public DocumentType Type { get; }

        public async IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            _throw?.Invoke();
            foreach (TextSegment segment in _segments)
            {
                yield return segment;
            }
        }

        public Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
