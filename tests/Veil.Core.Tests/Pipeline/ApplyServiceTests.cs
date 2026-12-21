using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xls;
using Veil.Core.Tests.Documents.Xlsx;
using Veil.Core.Tests.Metadata;
using Veil.Core.Tests.Profiles;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The export of scanned files: clean copies, hidden information (F10) and the check afterwards (F20). All data is fake.</summary>
public sealed partial class ApplyServiceTests : IDisposable
{
    private const string Phone1 = "0912345678";
    private const string Phone2 = "0987654321";
    private const string Phone3 = "0933445566";
    private const string Email1 = "a.nguyen@example.com";
    private const string Email2 = "tran.b@example.org";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-apply-" + Guid.NewGuid().ToString("N"))).FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // ---- fixtures ----

    private string PathOf(string relative)
    {
        string path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private string CreateDocx(string relative, params string[] paragraphs)
    {
        var builder = new DocxTestFileBuilder();
        builder.Add([.. paragraphs.Select(DocxTestFileBuilder.ParaText)]);
        return builder.Save(PathOf(relative));
    }

    // One header row and three rows of fake phones and emails on every sheet.
    private string CreateWorkbook(string relative, int sheetCount = 2)
    {
        var builder = new XlsxTestFileBuilder();
        for (int s = 0; s < sheetCount; s++)
        {
            XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet($"Sheet {s + 1}");
            sheet.AddRow(1, builder.Shared("A1", "Phone"), builder.Shared("B1", "Email"));
            for (int r = 2; r <= 4; r++)
            {
                sheet.AddRow(r, builder.Shared($"A{r}", $"09123456{s}{r}"), builder.Shared($"B{r}", $"user{s}{r}@example.com"));
            }
        }

        return builder.Save(PathOf(relative));
    }

    private string CopyXls(string relative, string fixture)
    {
        string path = PathOf(relative);
        File.Copy(XlsFixtures.Path(fixture), path);
        return path;
    }

    private static Task<ScanJob> ScanAsync(IReadOnlyList<string> paths, Profile? profile = null) =>
        new BatchRunner(RealHandlers()).ScanAsync(paths, profile ?? PipelineTestData.Default(), new BatchOptions(2), null, null, ct: Token);

    private static IDocumentHandler[] RealHandlers() => [new DocxHandler(), new XlsxHandler(), new XlsHandler()];

    private static ApplyService CreateService(ILogger<ApplyService>? logger = null, Random? random = null, IEnumerable<IDocumentHandler>? handlers = null) =>
        new(handlers ?? RealHandlers(), new MetadataCleaner(), logger, random);

    private static ExportOptions Options(
        OutputFolderMode mode = OutputFolderMode.SubfolderBesideSource,
        string? custom = null,
        string suffix = "_cleaned",
        bool verify = true,
        int parallel = 2,
        MetadataOptions? metadata = null) =>
        new(mode, custom, suffix, metadata ?? MetadataOptions.Default, verify, parallel);

    private static ExportRequest ApproveAll(ScanJob job, ExportOptions options) =>
        new(job, [.. job.Files.Select(file => new FileExportItem(file, file.Findings))], options);

    private static Profile FakeProfile()
    {
        Profile profile = PipelineTestData.Default();
        return profile with { Rules = [.. profile.Rules.Select(rule => rule with { Redaction = new RedactionOptions(RedactionMethod.Fake) })] };
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static (string Hash, DateTime Written) Snapshot(string path) => (Hash(path), File.GetLastWriteTimeUtc(path));

    // The text of every part of a package.
    private static string AllText(string path)
    {
        var builder = new StringBuilder();
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            builder.Append(reader.ReadToEnd()).Append('\n');
        }

        return builder.ToString();
    }

    private static List<string> ZipEntries(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    private static string Entry(string path, string name)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex("<w:t[^>]*>([^<]*)</w:t>")]
    private static partial Regex WordTextPattern();

    // The text of the runs of a docx in order, one entry per run (the fixtures have one run per paragraph).
    private static List<string> RunTexts(string path) =>
        [.. WordTextPattern().Matches(Entry(path, "word/document.xml")).Select(match => match.Groups[1].Value)];

    private IEnumerable<string> TemporaryFiles() => Directory.EnumerateFiles(_folder, "~veil-*", SearchOption.AllDirectories);

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    // Takes the source type of a real handler but lets a test hook into the write, or write nothing but a copy of the source.
    private sealed class HookHandler(
        IDocumentHandler inner,
        Func<Stream, CancellationToken, Task>? beforeApply = null,
        bool copySourceOnly = false) : IDocumentHandler
    {
        public DocumentType Type => inner.Type;

        public IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct) => inner.ExtractAsync(source, ct);

        public async Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct)
        {
            if (beforeApply is not null)
            {
                await beforeApply(output, ct);
            }

            if (copySourceOnly)
            {
                await using var input = new FileStream(source.FilePath!, FileMode.Open, FileAccess.Read, FileShare.Read);
                await input.CopyToAsync(output, ct);
                return;
            }

            await inner.ApplyAsync(source, output, edits, ct);
        }
    }

    // ---- the batch ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportAsync_BirthDateCellInXlsx_IsCleanedAndPassesTheCheckAfterwardsAsync(bool fake)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet("Sheet 1");
        sheet.AddRow(1, builder.Shared("A1", "Name"), builder.Shared("B1", "Ngày sinh"), builder.Shared("C1", "Ngày ký"));
        sheet.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", "32874", XlsxTestFileBuilder.StyleDateBuiltIn), XlsxTestFileBuilder.Number("C2", "35065", XlsxTestFileBuilder.StyleDateBuiltIn));
        string path = builder.Save(PathOf(@"in\people.xlsx"));
        ScanJob job = await ScanAsync([path], fake ? FakeProfile() : null);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        FileExportResult file = Assert.Single(result.Files);
        Assert.Equal(FileExportStatus.Exported, file.Status);
        Assert.Equal(1, file.ReplacementsByKind[FindingKind.DateOfBirth]);
        Assert.Equal(VerificationStatus.Clean, file.Verification.Status);
        Assert.Empty(file.Verification.Remaining);

        // The birth date is gone from the output, the other date column is the same number as before.
        string sheetXml = Entry(file.OutputPath!, "xl/worksheets/sheet1.xml");
        Assert.DoesNotContain("32874", sheetXml, StringComparison.Ordinal);
        Assert.Contains("35065", sheetXml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_DocxXlsxAndXlsInOneBatch_WritesCleanCopiesInTheSubfolderAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1} hoặc {Email1}", "Không có gì ở đây", $"Số khác {Phone2}");
        string xlsx = CreateWorkbook(@"in\book.xlsx");
        string xls = CopyXls(@"in\basic.xls", "basic.xls");
        ScanJob job = await ScanAsync([docx, xlsx, xls]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        string subfolder = Path.Combine(_folder, "in", "Veil_cleaned");
        Assert.Equal(
            [Path.Combine(subfolder, "letter_cleaned.docx"), Path.Combine(subfolder, "book_cleaned.xlsx"), Path.Combine(subfolder, "basic_cleaned.xlsx")],
            result.Files.Select(file => file.OutputPath));
        Assert.Equal([docx, xlsx, xls], result.Files.Select(file => file.SourcePath));
        Assert.Equal([DocumentType.Docx, DocumentType.Xlsx, DocumentType.Xls], result.Files.Select(file => file.Type));
        for (int i = 0; i < result.Files.Count; i++)
        {
            FileExportResult file = result.Files[i];
            Assert.Equal(FileExportStatus.Exported, file.Status);
            Assert.Null(file.Error);
            Assert.True(File.Exists(file.OutputPath));
            Assert.Equal(job.Files[i].Findings.Count, file.ReplacementCount);
            Assert.Equal(file.ReplacementCount, file.ReplacementsByKind.Values.Sum());
            Assert.Equal(0, file.SkippedCount);
            Assert.Equal(VerificationStatus.Clean, file.Verification.Status);
            Assert.Empty(file.Verification.Remaining);
            Assert.Equal(0, file.Verification.SkippedFound);
            Assert.NotNull(file.Metadata);
            Assert.Equal(new FileInfo(file.OutputPath!).Length, file.OutputSize);
            Assert.False(File.GetAttributes(file.OutputPath!).HasFlag(FileAttributes.Hidden));
        }

        Assert.NotNull(result.Files[0].DocxReport);
        Assert.Null(result.Files[0].XlsxReport);
        Assert.NotNull(result.Files[1].XlsxReport);
        Assert.Null(result.Files[1].DocxReport);
        Assert.NotNull(result.Files[2].XlsLost);
        Assert.True(result.Files[2].XlsLost!.IsKnown);
        Assert.Equal(result.Files.Sum(file => file.ReplacementCount), result.TotalReplacements);
        Assert.True(result.DistinctValuesByKind[FindingKind.Phone] > 0);
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_Batch_NeverChangesTheSourceFilesAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1} hoặc {Email1}");
        string xlsx = CreateWorkbook(@"in\book.xlsx");
        string xls = CopyXls(@"in\basic.xls", "basic.xls");
        ScanJob job = await ScanAsync([docx, xlsx, xls]);
        var before = new[] { docx, xlsx, xls }.ToDictionary(path => path, Snapshot);
        int filesBefore = Directory.EnumerateFiles(Path.Combine(_folder, "in")).Count();

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(OutputFolderMode.BesideSource)), null, Token);

        Assert.All(result.Files, file => Assert.Equal(FileExportStatus.Exported, file.Status));
        foreach ((string path, (string hash, DateTime written)) in before)
        {
            Assert.Equal(hash, Hash(path));
            Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        }

        // Only new files appeared next to the sources.
        Assert.Equal(filesBefore + 3, Directory.EnumerateFiles(Path.Combine(_folder, "in")).Count());
    }

    [Fact]
    public async Task ExportAsync_ApprovedValues_AreInNoPartOfTheCleanCopiesAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1} hoặc {Email1}", $"Số khác {Phone2}");
        string xlsx = CreateWorkbook(@"in\book.xlsx");
        string xls = CopyXls(@"in\basic.xls", "basic.xls");
        ScanJob job = await ScanAsync([docx, xlsx, xls]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        for (int i = 0; i < job.Files.Count; i++)
        {
            Assert.Equal(FileExportStatus.Exported, result.Files[i].Status);
            string everything = AllText(result.Files[i].OutputPath!);
            Assert.NotEmpty(job.Files[i].Findings);
            foreach (Finding finding in job.Files[i].Findings)
            {
                Assert.DoesNotContain(finding.Value, everything, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task ExportAsync_Progress_ReportsQueuedWritingVerifyingAndDoneInOrderAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        string xlsx = CreateWorkbook(@"in\book.xlsx");
        ScanJob job = await ScanAsync([docx, xlsx]);
        var reports = new List<ExportProgress>();
        var progress = new SyncProgress<ExportProgress>(report =>
        {
            lock (reports)
            {
                reports.Add(report);
            }
        });

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(parallel: 1)), progress, Token);

        for (int index = 0; index < 2; index++)
        {
            List<ExportProgress> mine = [.. reports.Where(report => report.FileIndex == index)];
            Assert.Equal([FileExportPhase.Queued, FileExportPhase.Writing, FileExportPhase.Verifying, FileExportPhase.Done], mine.Select(report => report.Phase));
            Assert.Same(result.Files[index], mine[^1].Result);
            Assert.All(mine.Take(3), report => Assert.Null(report.Result));
        }
    }

    // ---- names and folders ----

    [Fact]
    public async Task ExportAsync_TargetAlreadyExists_AddsANumberAndKeepsTheExistingFileAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        string existing = Path.Combine(_folder, "in", "Veil_cleaned", "letter_cleaned.docx");
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        await File.WriteAllTextAsync(existing, "keep me", Token);
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Equal(Path.Combine(Path.GetDirectoryName(existing)!, "letter_cleaned (2).docx"), result.Files[0].OutputPath);
        Assert.Equal("keep me", await File.ReadAllTextAsync(existing, Token));
    }

    [Fact]
    public async Task ExportAsync_ExportingTwice_NeverOverwritesTheFirstExportAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        ScanJob job = await ScanAsync([docx]);
        ApplyService service = CreateService();

        ExportResult first = await service.ExportAsync(ApproveAll(job, Options()), null, Token);
        string firstHash = Hash(first.Files[0].OutputPath!);
        ExportResult second = await service.ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.EndsWith("letter_cleaned (2).docx", second.Files[0].OutputPath, StringComparison.Ordinal);
        Assert.Equal(firstHash, Hash(first.Files[0].OutputPath!));
    }

    [Fact]
    public async Task ExportAsync_TwoSourcesWithTheSameNameIntoOneFolder_NumberTheSecondInFileOrderAsync()
    {
        string first = CreateDocx(@"a\report.docx", "Bản A", $"Gọi {Phone1}");
        string second = CreateDocx(@"b\report.docx", "Bản B", $"Gọi {Phone2}");
        string custom = Path.Combine(_folder, "out");
        ScanJob job = await ScanAsync([first, second]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(OutputFolderMode.Custom, custom, parallel: 4)), null, Token);

        Assert.Equal(Path.Combine(custom, "report_cleaned.docx"), result.Files[0].OutputPath);
        Assert.Equal(Path.Combine(custom, "report_cleaned (2).docx"), result.Files[1].OutputPath);
        Assert.Contains("Bản A", AllText(result.Files[0].OutputPath!), StringComparison.Ordinal);
        Assert.Contains("Bản B", AllText(result.Files[1].OutputPath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_BesideSourceMode_WritesNextToTheSourceWithoutASubfolderAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(OutputFolderMode.BesideSource, suffix: "_sach")), null, Token);

        Assert.Equal(Path.Combine(_folder, "in", "letter_sach.docx"), result.Files[0].OutputPath);
        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    [Fact]
    public async Task ExportAsync_NameThatWouldBeTheSource_IsRefusedAndTheOtherFilesStillExportAsync()
    {
        // With no suffix a .docx would be written over its source; an .xls becomes .xlsx so it does not clash.
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        string xls = CopyXls(@"in\basic.xls", "basic.xls");
        ScanJob job = await ScanAsync([docx, xls]);
        (string Hash, DateTime Written) before = Snapshot(docx);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(OutputFolderMode.BesideSource, suffix: string.Empty)), null, Token);

        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        Assert.Equal(FileErrorCode.OutputSameAsSource, result.Files[0].Error);
        Assert.Null(result.Files[0].OutputPath);
        Assert.Equal(FileExportStatus.Exported, result.Files[1].Status);
        Assert.Equal(Path.Combine(_folder, "in", "basic.xlsx"), result.Files[1].OutputPath);
        Assert.Equal(before, Snapshot(docx));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_FolderThatCannotBeCreated_FailsTheFileWithOutputNotWritableAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        string blocker = Path.Combine(_folder, "in", "Veil_cleaned");
        await File.WriteAllTextAsync(blocker, "I am a file, not a folder", Token);
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        Assert.Equal(FileErrorCode.OutputNotWritable, result.Files[0].Error);
        Assert.Null(result.Files[0].OutputPath);
        Assert.Equal("I am a file, not a folder", await File.ReadAllTextAsync(blocker, Token));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_NameTakenWhileTheFileIsWritten_MovesUnderTheNextNumberAndKeepsTheOtherFileAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        ScanJob job = await ScanAsync([docx]);
        string subfolder = Path.Combine(_folder, "in", "Veil_cleaned");
        string squatter = Path.Combine(subfolder, "letter_cleaned.docx");
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hooked = new HookHandler(
            new DocxHandler(),
            async (_, ct) =>
            {
                writing.SetResult();
                await release.Task.WaitAsync(ct);
            });
        ApplyService service = CreateService(handlers: [hooked, new XlsxHandler(), new XlsHandler()]);

        Task<ExportResult> export = service.ExportAsync(ApproveAll(job, Options()), null, Token);
        await writing.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        // While the temporary file is being written it is hidden, next to its final place, and has the real extension.
        string temp = Assert.Single(Directory.EnumerateFiles(subfolder, "~veil-*.docx"));
        Assert.True(File.GetAttributes(temp).HasFlag(FileAttributes.Hidden));
        await File.WriteAllTextAsync(squatter, "someone else", Token);
        release.SetResult();
        ExportResult result = await export;

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        Assert.Equal(Path.Combine(subfolder, "letter_cleaned (2).docx"), result.Files[0].OutputPath);
        Assert.Equal("someone else", await File.ReadAllTextAsync(squatter, Token));
        Assert.Empty(TemporaryFiles());
    }

    // ---- replacements ----

    [Fact]
    public async Task ExportAsync_Pseudonyms_FollowFileOrderThenPositionWhateverTheApprovedOrderOrParallelismAsync()
    {
        string a = CreateDocx(@"in\a.docx", Phone1, Email1, Phone2);
        string b = CreateDocx(@"in\b.docx", Phone3, Phone1, Email2, Email1);
        ScanJob job = await ScanAsync([a, b]);
        ExportRequest ordered = ApproveAll(job, Options(OutputFolderMode.Custom, Path.Combine(_folder, "out1"), parallel: 1));
        ExportRequest shuffled = ApproveAll(job, Options(OutputFolderMode.Custom, Path.Combine(_folder, "out2"), parallel: 4)) with
        {
            Items = [.. job.Files.Select(file => new FileExportItem(file, [.. file.Findings.Reverse()]))],
        };
        ApplyService service = CreateService();

        ExportResult first = await service.ExportAsync(ordered, null, Token);
        ExportResult second = await service.ExportAsync(shuffled, null, Token);

        foreach (ExportResult result in new[] { first, second })
        {
            Assert.Equal(["[SĐT_001]", "[EMAIL_001]", "[SĐT_002]"], RunTexts(result.Files[0].OutputPath!));

            // The same phone and the same email in the second file get the same pseudonyms as in the first.
            Assert.Equal(["[SĐT_003]", "[SĐT_001]", "[EMAIL_002]", "[EMAIL_001]"], RunTexts(result.Files[1].OutputPath!));
            Assert.Equal(2, result.Files[0].ReplacementsByKind[FindingKind.Phone]);
            Assert.Equal(1, result.Files[0].ReplacementsByKind[FindingKind.Email]);
            Assert.Equal(2, result.Files[1].ReplacementsByKind[FindingKind.Phone]);
            Assert.Equal(2, result.Files[1].ReplacementsByKind[FindingKind.Email]);
            Assert.Equal(7, result.TotalReplacements);
            Assert.Equal(3, result.DistinctValuesByKind[FindingKind.Phone]);
            Assert.Equal(2, result.DistinctValuesByKind[FindingKind.Email]);
        }
    }

    [Fact]
    public async Task ExportAsync_SameValueWrittenInDifferentWays_CountsAsOneDistinctValueAsync()
    {
        string docx = CreateDocx(@"in\a.docx", "0912 345 678", "+84 912 345 678", Phone2);
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Equal(["[SĐT_001]", "[SĐT_001]", "[SĐT_002]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(3, result.TotalReplacements);
        Assert.Equal(2, result.DistinctValuesByKind[FindingKind.Phone]);
    }

    [Fact]
    public async Task ExportAsync_FakeValuesWithTheSameSeed_AreTheSameAndAreSkippedByTheCheckAsync()
    {
        string docx = CreateDocx(@"in\a.docx", $"Gọi {Phone1} hoặc {Email1}", $"Số khác {Phone2}");
        string xlsx = CreateWorkbook(@"in\b.xlsx", sheetCount: 1);
        ScanJob job = await ScanAsync([docx, xlsx], FakeProfile());

        async Task<ExportResult> RunAsync(string folder, int seed) =>
            await CreateService(random: new Random(seed)).ExportAsync(
                ApproveAll(job, Options(OutputFolderMode.Custom, Path.Combine(_folder, folder))), null, Token);

        ExportResult one = await RunAsync("out1", 7);
        ExportResult same = await RunAsync("out2", 7);
        ExportResult other = await RunAsync("out3", 8);

        Assert.Equal(Entry(one.Files[0].OutputPath!, "word/document.xml"), Entry(same.Files[0].OutputPath!, "word/document.xml"));
        Assert.Equal(Entry(one.Files[1].OutputPath!, "xl/sharedStrings.xml"), Entry(same.Files[1].OutputPath!, "xl/sharedStrings.xml"));
        Assert.NotEqual(Entry(one.Files[0].OutputPath!, "word/document.xml"), Entry(other.Files[0].OutputPath!, "word/document.xml"));
        Assert.DoesNotContain(Phone1, AllText(one.Files[0].OutputPath!), StringComparison.Ordinal);

        // A fake phone is still a phone; the check must not report it.
        Assert.All(one.Files, file => Assert.Equal(VerificationStatus.Clean, file.Verification.Status));
    }

    // ---- verification (F20) ----

    [Fact]
    public async Task ExportAsync_ValueTheUserKept_IsCountedAsSkippedFoundAndIsNotAWarningAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}", $"Email {Email1}", $"Giữ số {Phone2}");
        ScanJob job = await ScanAsync([docx]);
        FileScanResult file = job.Files[0];
        var request = new ExportRequest(job, [new FileExportItem(file, [.. file.Findings.Where(finding => finding.Value != Phone2)])], Options());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(2, exported.ReplacementCount);
        Assert.Equal(1, exported.SkippedCount);
        Assert.Equal(VerificationStatus.Clean, exported.Verification.Status);
        Assert.Empty(exported.Verification.Remaining);
        Assert.Equal(1, exported.Verification.SkippedFound);
        string text = AllText(exported.OutputPath!);
        Assert.Contains(Phone2, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Phone1, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_NothingApproved_ExportsACopyAndTheKeptValuesAreAllSkippedFoundAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}", $"Email {Email1}");
        ScanJob job = await ScanAsync([docx]);
        var request = new ExportRequest(job, [new FileExportItem(job.Files[0], [])], Options());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(0, exported.ReplacementCount);
        Assert.Empty(exported.ReplacementsByKind);
        Assert.Equal(2, exported.SkippedCount);
        Assert.Equal(VerificationStatus.Clean, exported.Verification.Status);
        Assert.Equal(2, exported.Verification.SkippedFound);
        Assert.Equal(0, result.TotalReplacements);
        Assert.Empty(result.DistinctValuesByKind);
    }

    [Fact]
    public async Task ExportAsync_ValueThatIsStillInTheCopy_IsRemainingWithTheLocationOfTheFinalFileAsync()
    {
        // A handler that writes the source unchanged stands for a bug that leaves data behind: the check must catch it.
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}", $"Email {Email1}");
        ScanJob job = await ScanAsync([docx]);
        var copying = new HookHandler(new DocxHandler(), copySourceOnly: true);
        ApplyService service = CreateService(handlers: [copying, new XlsxHandler(), new XlsHandler()]);

        ExportResult result = await service.ExportAsync(ApproveAll(job, Options()), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(VerificationStatus.Remaining, exported.Verification.Status);
        Assert.Equal([Phone1, Email1], exported.Verification.Remaining.Select(finding => finding.Value));
        Assert.Equal(0, exported.Verification.SkippedFound);
        Assert.All(exported.Verification.Remaining, finding =>
        {
            Assert.Equal(exported.OutputPath, finding.Location.DocumentId);
            Assert.IsType<DocxLocation>(finding.Location);
        });
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_VerifyOff_DoesNotScanTheCopiesAsync()
    {
        string docx = CreateDocx(@"in\letter.docx", $"Liên hệ {Phone1}");
        ScanJob job = await ScanAsync([docx]);
        var copying = new HookHandler(new DocxHandler(), copySourceOnly: true);
        ApplyService service = CreateService(handlers: [copying, new XlsxHandler(), new XlsHandler()]);

        ExportResult result = await service.ExportAsync(ApproveAll(job, Options(verify: false)), null, Token);

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        Assert.Equal(VerificationStatus.NotRun, result.Files[0].Verification.Status);
        Assert.Empty(result.Files[0].Verification.Remaining);
        Assert.Equal(0, result.Files[0].Verification.SkippedFound);
    }

    [Fact]
    public async Task ExportAsync_WorkbookChecksSheetsInParallel_GivesTheSameVerificationAsOneSheetAtATimeAsync()
    {
        // Nine sheets with their own values. By sheet number: 0, 3, 6 are approved, 1, 4, 7 are kept by the user, and
        // 2, 5, 8 are unknown to the export, so their values stay in the copy and are reported as leftovers.
        string xlsx = CreateWorkbook(@"in\book.xlsx", sheetCount: 9);
        ScanJob job = await ScanAsync([xlsx]);
        FileScanResult scanned = job.Files[0];
        int SheetOf(Finding finding) => ((XlsxLocation)finding.Location).SheetIndex;
        FileScanResult known = scanned with { Findings = [.. scanned.Findings.Where(finding => SheetOf(finding) % 3 != 2)] };
        var items = new List<FileExportItem> { new(known, [.. known.Findings.Where(finding => SheetOf(finding) % 3 == 0)]) };

        async Task<FileExportResult> ExportAsync(string folder, int sheets)
        {
            ExportOptions options = Options(OutputFolderMode.Custom, Path.Combine(_folder, folder)) with { MaxParallelSheets = sheets };
            ExportResult result = await CreateService().ExportAsync(new ExportRequest(job, items, options), null, Token);
            return Assert.Single(result.Files);
        }

        FileExportResult sequential = await ExportAsync("out-seq", sheets: 1);
        FileExportResult parallel = await ExportAsync("out-par", sheets: 4);

        Assert.Equal(FileExportStatus.Exported, sequential.Status);
        Assert.Equal(FileExportStatus.Exported, parallel.Status);
        Assert.Equal(VerificationStatus.Remaining, sequential.Verification.Status);
        Assert.Equal(VerificationStatus.Remaining, parallel.Verification.Status);
        Assert.Equal(sequential.Verification.SkippedFound, parallel.Verification.SkippedFound);
        Assert.Equal(6 * 3, sequential.Verification.SkippedFound);
        Assert.Equal(6 * 3, sequential.Verification.Remaining.Count);

        // The leftovers come in sheet order, then in the order of the cells, exactly as one pass over the workbook gives them.
        static List<(FindingKind Kind, string Value, int Sheet, string? Cell)> Places(Verification verification) =>
        [
            .. verification.Remaining.Select(finding =>
            {
                var location = (XlsxLocation)finding.Location;
                return (finding.Kind, finding.Value, location.SheetIndex, location.CellReference);
            }),
        ];

        List<(FindingKind Kind, string Value, int Sheet, string? Cell)> expected = Places(sequential.Verification);
        Assert.Equal(expected, Places(parallel.Verification));
        Assert.Equal([2, 5, 8], expected.Select(place => place.Sheet).Distinct());
        Assert.Equal(expected.Select(place => place.Sheet).Order(), expected.Select(place => place.Sheet));
        Assert.All(parallel.Verification.Remaining, finding => Assert.Equal(parallel.OutputPath, finding.Location.DocumentId));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_WorkbookChecksSheetsInParallel_StillFindsNothingInACleanExportAsync()
    {
        string xlsx = CreateWorkbook(@"in\book.xlsx", sheetCount: 6);
        ScanJob job = await ScanAsync([xlsx]);
        ExportOptions options = Options(parallel: 1) with { MaxParallelSheets = 3 };

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, options), null, Token);

        FileExportResult exported = Assert.Single(result.Files);
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(VerificationStatus.Clean, exported.Verification.Status);
        Assert.Empty(exported.Verification.Remaining);
        Assert.Equal(0, exported.Verification.SkippedFound);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task ExportAsync_CancelledWhenTheCheckStarts_CancelsTheFileAndLeavesNoTemporaryFileAsync(int sheets)
    {
        string xlsx = CreateWorkbook(@"in\book.xlsx", sheetCount: 6);
        ScanJob job = await ScanAsync([xlsx]);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<ExportProgress>(report =>
        {
            if (report.Phase == FileExportPhase.Verifying)
            {
                cts.Cancel();
            }
        });
        ExportOptions options = Options(parallel: 1) with { MaxParallelSheets = sheets };

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, options), progress, cts.Token);

        FileExportResult file = Assert.Single(result.Files);
        Assert.Equal(FileExportStatus.Cancelled, file.Status);
        Assert.Equal(FileErrorCode.Cancelled, file.Error);
        Assert.Null(file.OutputPath);
        Assert.Empty(TemporaryFiles());
        Assert.False(File.Exists(Path.Combine(_folder, "in", "Veil_cleaned", "book_cleaned.xlsx")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ExportAsync_LessThanOneParallelSheet_ThrowsBeforeWritingAnythingAsync(int sheets)
    {
        string xlsx = CreateWorkbook(@"in\book.xlsx");
        ScanJob job = await ScanAsync([xlsx]);
        ExportOptions options = Options() with { MaxParallelSheets = sheets };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().ExportAsync(ApproveAll(job, options), null, Token));

        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    // ---- hidden information (F10) ----

    [Fact]
    public async Task ExportAsync_MetadataOptionsOn_RemovesAuthorsAndThePreviewPictureAsync()
    {
        string docx = MetadataDocxFixture.Create(PathOf(@"in\fixture.docx"), $"Gọi {Phone1}");
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.NotNull(exported.Metadata);
        Assert.True(exported.Metadata.Total > 0);
        MetadataDocxFixture.CoreValues core = MetadataDocxFixture.ReadCore(exported.OutputPath!);
        Assert.True(string.IsNullOrEmpty(core.Creator));
        Assert.True(string.IsNullOrEmpty(core.LastModifiedBy));
        string text = AllText(exported.OutputPath!);
        Assert.DoesNotContain(MetadataDocxFixture.AuthorAn, text, StringComparison.Ordinal);
        Assert.DoesNotContain(MetadataDocxFixture.ThumbnailMarker, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Phone1, text, StringComparison.Ordinal);

        // The source keeps its hidden information: only the copy was cleaned.
        Assert.Equal(MetadataDocxFixture.AuthorAn, MetadataDocxFixture.ReadCore(docx).Creator);
    }

    [Fact]
    public async Task ExportAsync_MetadataSwitchOff_StillRemovesThePreviewPictureButKeepsTheAuthorAsync()
    {
        string docx = MetadataDocxFixture.Create(PathOf(@"in\fixture.docx"), $"Gọi {Phone1}");
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(metadata: new MetadataOptions(Enabled: false))), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(MetadataDocxFixture.AuthorAn, MetadataDocxFixture.ReadCore(exported.OutputPath!).Creator);
        Assert.DoesNotContain(MetadataDocxFixture.ThumbnailMarker, AllText(exported.OutputPath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_WorkbookWithUnhide_ShowsRowsAndColumnsWhileWritingAndReportsThemAsync()
    {
        string xlsx = MetadataXlsxFixture.Create(PathOf(@"in\fixture.xlsx"), $"Gọi {Phone1}");
        string hashBefore = Hash(xlsx);
        ScanJob job = await ScanAsync([xlsx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(metadata: MetadataOptions.Default with { UnhideSheets = true })), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.NotNull(exported.Metadata);

        // Two sheets, then one column and two rows of the Data sheet and one row of the second sheet shown by the writer.
        Assert.Equal(2 + 4, exported.Metadata.Count(MetadataCategory.HiddenSheets));
        Assert.Equal(4, exported.XlsxReport!.ShownRowsAndColumns);
        string[] worksheets = [.. ZipEntries(exported.OutputPath!).Where(name => name.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal))];
        Assert.NotEmpty(worksheets);
        Assert.All(worksheets, name => Assert.DoesNotContain("hidden=", Entry(exported.OutputPath!, name), StringComparison.Ordinal));
        Assert.DoesNotContain(ZipEntries(exported.OutputPath!), name => name.Contains("printerSettings", StringComparison.Ordinal));
        Assert.DoesNotContain(MetadataXlsxFixture.NoteText, AllText(exported.OutputPath!), StringComparison.Ordinal);
        Assert.DoesNotContain(Phone1, AllText(exported.OutputPath!), StringComparison.Ordinal);
        Assert.Equal(hashBefore, Hash(xlsx));
    }

    [Fact]
    public async Task ExportAsync_WorkbookMetadataSwitchOff_LeavesTheSheetsAsTheyAreAsync()
    {
        string xlsx = MetadataXlsxFixture.Create(PathOf(@"in\fixture.xlsx"), $"Gọi {Phone1}");
        ScanJob job = await ScanAsync([xlsx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(metadata: new MetadataOptions(Enabled: false, UnhideSheets: true))), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.Equal(0, exported.XlsxReport!.ShownRowsAndColumns);
        Assert.Equal(0, exported.Metadata!.Count(MetadataCategory.HiddenSheets));
        Assert.Contains("hidden=\"1\"", Entry(exported.OutputPath!, "xl/worksheets/sheet1.xml"), StringComparison.Ordinal);
        Assert.Contains(ZipEntries(exported.OutputPath!), name => name.Contains("printerSettings", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportAsync_XlsWithUnhide_ShowsTheHiddenRowsAndColumnsOfTheCopyAsync()
    {
        string xls = CopyXls(@"in\basic.xls", "basic.xls");
        ScanJob job = await ScanAsync([xls]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(metadata: MetadataOptions.Default with { UnhideSheets = true })), null, Token);

        FileExportResult exported = result.Files[0];
        Assert.Equal(FileExportStatus.Exported, exported.Status);
        Assert.True(exported.Metadata!.Count(MetadataCategory.HiddenSheets) >= 3, "Two hidden sheets, a row and a column are expected.");
        string[] worksheets = [.. ZipEntries(exported.OutputPath!).Where(name => name.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal))];
        Assert.All(worksheets, name => Assert.DoesNotContain("hidden=", Entry(exported.OutputPath!, name), StringComparison.Ordinal));
    }

    // ---- problems with single files ----

    [Fact]
    public async Task ExportAsync_SourceTouchedAfterTheScan_FailsThatFileOnlyAndKeepsItsNumbersAsync()
    {
        string changed = CreateDocx(@"in\a.docx", Phone1);
        string fine = CreateDocx(@"in\b.docx", Phone2);
        string gone = CreateDocx(@"in\c.docx", Phone3);
        ScanJob job = await ScanAsync([changed, fine, gone]);
        File.SetLastWriteTimeUtc(changed, File.GetLastWriteTimeUtc(changed).AddMinutes(2));
        File.Delete(gone);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Equal(FileErrorCode.SourceChanged, result.Files[0].Error);
        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        Assert.Equal(FileExportStatus.Exported, result.Files[1].Status);
        Assert.Equal(FileErrorCode.NotFound, result.Files[2].Error);
        Assert.Equal(FileExportStatus.Failed, result.Files[2].Status);
        Assert.All([result.Files[0], result.Files[2]], file =>
        {
            Assert.Null(file.OutputPath);
            Assert.Equal(0, file.ReplacementCount);
            Assert.Empty(file.ReplacementsByKind);
        });

        // Numbers were assigned before anything was written, so the file that failed keeps its number.
        Assert.Equal(["[SĐT_002]"], RunTexts(result.Files[1].OutputPath!));
        Assert.Equal(1, result.TotalReplacements);
        Assert.Equal(1, result.DistinctValuesByKind[FindingKind.Phone]);
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_FilesThatWereNotScanned_AreSkippedWithTheirScanErrorAsync()
    {
        string good = CreateDocx(@"in\good.docx", Phone1);
        string missing = PathOf(@"in\missing.docx");
        string garbage = PathOf(@"in\garbage.docx");
        await File.WriteAllBytesAsync(garbage, [1, 2, 3, 4, 5, 6, 7, 8], Token);
        string text = PathOf(@"in\notes.txt");
        await File.WriteAllTextAsync(text, Phone1, Token);
        ScanJob job = await ScanAsync([good, missing, garbage, text]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        for (int i = 1; i < 4; i++)
        {
            Assert.NotEqual(FileScanState.Scanned, job.Files[i].Status);
            Assert.Equal(FileExportStatus.Skipped, result.Files[i].Status);
            Assert.Equal(job.Files[i].Error, result.Files[i].Error);
            Assert.Null(result.Files[i].OutputPath);
            Assert.Equal(job.Files[i].Path, result.Files[i].SourcePath);
        }

        Assert.Null(result.Files[3].Type);
        Assert.Equal(FileErrorCode.UnsupportedFormat, result.Files[3].Error);
    }

    [Fact]
    public async Task ExportAsync_HandlerThatFailsWhileWriting_DeletesTheTemporaryFileAndTheOthersExportAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        string xlsx = CreateWorkbook(@"in\b.xlsx");
        ScanJob job = await ScanAsync([docx, xlsx]);
        var logger = new CapturingLogger<ApplyService>();
        var failing = new HookHandler(
            new DocxHandler(),
            async (output, ct) =>
            {
                await output.WriteAsync(new byte[1000], ct);
                throw new InvalidOperationException($"secret {Phone1} {Email1}");
            });
        ApplyService service = CreateService(logger, handlers: [failing, new XlsxHandler(), new XlsHandler()]);

        ExportResult result = await service.ExportAsync(ApproveAll(job, Options(parallel: 1)), null, Token);

        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        Assert.Equal(FileErrorCode.Corrupted, result.Files[0].Error);
        Assert.Null(result.Files[0].OutputPath);
        Assert.Equal(FileExportStatus.Exported, result.Files[1].Status);
        Assert.Empty(TemporaryFiles());
        Assert.False(File.Exists(Path.Combine(_folder, "in", "Veil_cleaned", "a_cleaned.docx")));
        (LogLevel _, string message) = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains(nameof(InvalidOperationException), message, StringComparison.Ordinal);
        Assert.Contains("a.docx", message, StringComparison.Ordinal);
        Assert.DoesNotContain(Phone1, message, StringComparison.Ordinal);
        Assert.DoesNotContain(Email1, message, StringComparison.Ordinal);
    }

    // ---- cancelling ----

    [Fact]
    public async Task ExportAsync_CancelledBetweenFiles_KeepsTheFinishedFileAndCancelsTheRestAsync()
    {
        string[] sources = [.. Enumerable.Range(0, 4).Select(i => CreateDocx($@"in\f{i}.docx", Phone1))];
        ScanJob job = await ScanAsync(sources);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var done = new List<int>();
        var progress = new SyncProgress<ExportProgress>(report =>
        {
            if (report.Phase == FileExportPhase.Done)
            {
                lock (done)
                {
                    done.Add(report.FileIndex);
                }

                if (report.FileIndex == 0)
                {
                    cts.Cancel();
                }
            }
        });

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options(parallel: 1)), progress, cts.Token);

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        Assert.True(File.Exists(result.Files[0].OutputPath));
        Assert.All(result.Files.Skip(1), file =>
        {
            Assert.Equal(FileExportStatus.Cancelled, file.Status);
            Assert.Equal(FileErrorCode.Cancelled, file.Error);
            Assert.Null(file.OutputPath);
        });
        Assert.Equal([0, 1, 2, 3], done.Order());
        Assert.Single(Directory.EnumerateFiles(Path.Combine(_folder, "in", "Veil_cleaned")));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_CancelledWhileAFileIsBeingWritten_RemovesItsTemporaryFileAsync()
    {
        string xlsx = CreateWorkbook(@"in\a.xlsx");
        string docx = CreateDocx(@"in\b.docx", Phone1);
        ScanJob job = await ScanAsync([xlsx, docx]);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hanging = new HookHandler(
            new DocxHandler(),
            async (output, ct) =>
            {
                await output.WriteAsync(new byte[1000], ct);
                writing.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
            });
        ApplyService service = CreateService(handlers: [hanging, new XlsxHandler(), new XlsHandler()]);

        Task<ExportResult> export = service.ExportAsync(ApproveAll(job, Options(parallel: 1)), null, cts.Token);
        await writing.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Single(TemporaryFiles());
        await cts.CancelAsync();
        ExportResult result = await export;

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        Assert.True(File.Exists(result.Files[0].OutputPath));
        Assert.Equal(FileExportStatus.Cancelled, result.Files[1].Status);
        Assert.Equal(FileErrorCode.Cancelled, result.Files[1].Error);
        Assert.Empty(TemporaryFiles());
        Assert.False(File.Exists(Path.Combine(_folder, "in", "Veil_cleaned", "b_cleaned.docx")));
    }

    [Fact]
    public async Task ExportAsync_AlreadyCancelled_ReturnsEveryFileCancelledAndWritesNothingAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, cts.Token);

        Assert.Equal(FileExportStatus.Cancelled, result.Files[0].Status);
        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    // ---- requests that are wrong ----

    [Fact]
    public async Task ExportAsync_ApprovedFindingThatIsNotInTheScan_ThrowsBeforeWritingAnythingAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);
        Finding stranger = job.Files[0].Findings[0] with { Start = 5 };
        var request = new ExportRequest(job, [new FileExportItem(job.Files[0], [stranger])], Options());

        ArgumentException ex = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().ExportAsync(request, null, Token));

        Assert.DoesNotContain(Phone1, ex.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    [Fact]
    public async Task ExportAsync_FindingOfARuleThatIsNotInTheProfile_ThrowsBeforeWritingAnythingAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);
        FileScanResult tampered = job.Files[0] with { Findings = [job.Files[0].Findings[0] with { RuleId = "no.such.rule" }] };
        var request = new ExportRequest(job, [new FileExportItem(tampered, tampered.Findings)], Options());

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().ExportAsync(request, null, Token));

        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    [Fact]
    public async Task ExportAsync_ZeroParallelFiles_ThrowsAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().ExportAsync(ApproveAll(job, Options(parallel: 0)), null, Token));
    }

    [Fact]
    public async Task ExportAsync_NoItems_ReturnsAnEmptyResultAsync()
    {
        ScanJob job = await ScanAsync([]);

        ExportResult result = await CreateService().ExportAsync(new ExportRequest(job, [], Options()), null, Token);

        Assert.Empty(result.Files);
        Assert.Equal(0, result.TotalReplacements);
        Assert.Empty(result.DistinctValuesByKind);
    }

    [Fact]
    public void FromSettings_TakesTheUsableValuesOfTheSettings()
    {
        var settings = new AppSettings(
            OutputFolder: OutputFolderMode.Custom,
            CustomOutputFolder: @"D:\out",
            FileNameSuffix: "bad/name",
            VerifyAfterExport: false,
            MaxParallelFiles: 3);

        ExportOptions options = ExportOptions.FromSettings(settings, cpuCount: 16);

        Assert.Equal(OutputFolderMode.Custom, options.OutputFolder);
        Assert.Equal(@"D:\out", options.CustomOutputFolder);
        Assert.Equal(AppSettings.DefaultFileNameSuffix, options.FileNameSuffix);
        Assert.Same(settings.Metadata, options.Metadata);
        Assert.False(options.Verify);
        Assert.Equal(3, options.MaxParallelFiles);
        Assert.Equal(4, ExportOptions.FromSettings(AppSettings.Default, cpuCount: 16).MaxParallelFiles);
        Assert.Equal(BatchOptions.DefaultMaxParallelSheets, options.MaxParallelSheets);
    }

    // ---- nothing leaks ----

    [Fact]
    public async Task ExportAsync_ResultsRequestsAndLogs_NeverPrintAValueOrAReplacementAsync()
    {
        string docx = CreateDocx(@"in\a.docx", $"Gọi {Phone1} hoặc {Email1}", Phone2);
        string xlsx = CreateWorkbook(@"in\b.xlsx", sheetCount: 1);
        ScanJob job = await ScanAsync([docx, xlsx]);
        var logger = new CapturingLogger<ApplyService>();
        var reports = new List<ExportProgress>();
        var progress = new SyncProgress<ExportProgress>(report =>
        {
            lock (reports)
            {
                reports.Add(report);
            }
        });

        // The first file keeps its values in the copy, so the result holds findings that remain.
        var copying = new HookHandler(new DocxHandler(), copySourceOnly: true);
        ApplyService service = CreateService(logger, handlers: [copying, new XlsxHandler(), new XlsHandler()]);
        ExportRequest request = ApproveAll(job, Options(parallel: 1));
        ExportResult result = await service.ExportAsync(request, progress, Token);

        Assert.Equal(VerificationStatus.Remaining, result.Files[0].Verification.Status);
        List<string> printed =
        [
            request.ToString(),
            .. request.Items.Select(item => item.ToString()),
            result.ToString(),
            .. result.Files.Select(file => file.ToString()),
            .. result.Files.Select(file => file.Verification.ToString()),
            .. reports.Select(report => report.ToString()),
            .. logger.Entries.Select(entry => entry.Message),
        ];
        string[] secrets = [.. job.Files.SelectMany(file => file.Findings).Select(finding => finding.Value).Distinct(), "[SĐT_", "[EMAIL_"];
        Assert.NotEmpty(secrets);
        Assert.All(printed, text => Assert.All(secrets, secret => Assert.DoesNotContain(secret, text, StringComparison.Ordinal)));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Information && entry.Message.Contains("a_cleaned.docx", StringComparison.Ordinal));
        Assert.Contains(logger.Entries, entry => entry.Message.StartsWith("Export finished", StringComparison.Ordinal));
    }
}
