using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Veil.Core.Tests.Detection;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

// Restorable exports (plan 24): every method becomes a pseudonym and the key of the batch comes back. All data is fake.
public sealed partial class ApplyServiceTests
{
    private static ExportOptions RecoveryOptions(OutputFolderMode mode = OutputFolderMode.SubfolderBesideSource, string? custom = null) =>
        Options(mode, custom) with { EnableRecovery = true };

    // The default profile with every rule redacting by the given method (no label, so the default labels apply).
    private static Profile ProfileWith(RedactionMethod method)
    {
        Profile profile = PipelineTestData.Default();
        return profile with { Rules = [.. profile.Rules.Select(rule => rule with { Redaction = new RedactionOptions(method) })] };
    }

    [Fact]
    public async Task ExportAsync_RecoveryOff_ReturnsNoKeyAndKeepsTheMethodsAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1);
        ScanJob job = await ScanAsync([docx], ProfileWith(RedactionMethod.MaskAll));

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()), null, Token);

        Assert.Null(result.RecoveryKey);
        Assert.False(Options().EnableRecovery);
        Assert.Equal(["**********", "*.******@*******.***"], RunTexts(result.Files[0].OutputPath!));
    }

    [Theory]
    [InlineData(RedactionMethod.Remove)]
    [InlineData(RedactionMethod.MaskAll)]
    [InlineData(RedactionMethod.MaskPartial)]
    [InlineData(RedactionMethod.Label)]
    [InlineData(RedactionMethod.Pseudonym)]
    [InlineData(RedactionMethod.Fake)]
    public async Task ExportAsync_RecoveryOn_EveryMethodBecomesAPseudonymAsync(RedactionMethod method)
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1, Phone2, Phone1);
        ScanJob job = await ScanAsync([docx], ProfileWith(method));

        ExportResult result = await CreateService(random: new Random(7)).ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        Assert.Equal(["[SĐT_001]", "[EMAIL_001]", "[SĐT_002]", "[SĐT_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(VerificationStatus.Clean, result.Files[0].Verification.Status);
        RecoveryKey key = Assert.IsType<RecoveryKey>(result.RecoveryKey);
        Assert.Equal(
            new Dictionary<string, string> { ["[SĐT_001]"] = Phone1, ["[EMAIL_001]"] = Email1, ["[SĐT_002]"] = Phone2 }.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            key.Entries.Select(pair => KeyValuePair.Create(pair.Key, pair.Value.Original)).OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.Equal(["a.docx"], key.SourceFileNames);
        Assert.All(key.Entries.Values, entry => Assert.Null(entry.Cell));
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_UsesTheLabelOfTheRuleOrOfTheOverrideAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1);
        Profile profile = PipelineTestData.Default();
        profile = profile with
        {
            Rules = [.. profile.Rules.Select(rule => rule with { Redaction = new RedactionOptions(RedactionMethod.Label, rule is BuiltInRule { Kind: FindingKind.Phone } ? "ĐT" : null) })],
        };
        ScanJob job = await ScanAsync([docx], profile);
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, Email1)] = new(RedactionMethod.Remove, "THƯ") };

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()) with { Overrides = overrides }, null, Token);

        Assert.Equal(["[ĐT_001]", "[THƯ_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(["[THƯ_001]", "[ĐT_001]"], result.RecoveryKey!.Entries.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_SameValueWrittenTwoWays_KeepsTheFirstSpellingAsync()
    {
        string first = CreateDocx(@"in\a.docx", "0912 345 678", Email1);
        string second = CreateDocx(@"in\b.docx", "+84912345678", Email1.ToUpperInvariant());
        ScanJob job = await ScanAsync([first, second]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        RecoveryKey key = result.RecoveryKey!;
        Assert.Equal(["[SĐT_001]", "[EMAIL_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(["[SĐT_001]", "[EMAIL_001]"], RunTexts(result.Files[1].OutputPath!));
        Assert.Equal(2, key.Entries.Count);
        Assert.Equal("0912 345 678", key.Entries["[SĐT_001]"].Original);
        Assert.Equal(Email1, key.Entries["[EMAIL_001]"].Original);
        Assert.Equal(["a.docx", "b.docx"], key.SourceFileNames);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_OneKeyForTheWholeBatchWithAFreshIdAndTimeAsync()
    {
        string first = CreateDocx(@"in\a.docx", Phone1);
        string second = CreateDocx(@"in\b.docx", Phone2);
        ScanJob job = await ScanAsync([first, second]);
        var clock = new DetectionTestData.FixedTimeProvider(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
        var service = new ApplyService(RealHandlers(), new MetadataCleaner(), timeProvider: clock);

        ExportResult one = await service.ExportAsync(ApproveAll(job, RecoveryOptions(OutputFolderMode.Custom, Path.Combine(_folder, "o1"))), null, Token);
        ExportResult two = await service.ExportAsync(ApproveAll(job, RecoveryOptions(OutputFolderMode.Custom, Path.Combine(_folder, "o2"))), null, Token);

        Assert.Equal(["[SĐT_001]", "[SĐT_002]"], one.RecoveryKey!.Entries.Keys);
        Assert.NotEqual(Guid.Empty, one.RecoveryKey.Id);
        Assert.NotEqual(one.RecoveryKey.Id, two.RecoveryKey!.Id);
        Assert.Equal(clock.GetUtcNow(), one.RecoveryKey.CreatedAt);
        Assert.Equal(TimeSpan.Zero, one.RecoveryKey.CreatedAt.Offset);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_FailedFileIsLeftOutOfTheKeyAsync()
    {
        string changed = CreateDocx(@"in\a.docx", Phone1);
        string fine = CreateDocx(@"in\b.docx", Phone2, Phone1);
        ScanJob job = await ScanAsync([changed, fine]);
        File.SetLastWriteTimeUtc(changed, File.GetLastWriteTimeUtc(changed).AddMinutes(2));

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        RecoveryKey key = result.RecoveryKey!;

        // The failed file numbered Phone1 first, so the exported file keeps the numbers 002 and 001 and the key has both.
        Assert.Equal(["[SĐT_002]", "[SĐT_001]"], RunTexts(result.Files[1].OutputPath!));
        Assert.Equal(["b.docx"], key.SourceFileNames);
        Assert.Equal(Phone2, key.Entries["[SĐT_002]"].Original);
        Assert.Equal(Phone1, key.Entries["[SĐT_001]"].Original);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_PseudonymsOnlyInAFailedFileAreNotInTheKeyAsync()
    {
        string changed = CreateDocx(@"in\a.docx", Phone1, Email1);
        string fine = CreateDocx(@"in\b.docx", Phone2);
        ScanJob job = await ScanAsync([changed, fine]);
        File.SetLastWriteTimeUtc(changed, File.GetLastWriteTimeUtc(changed).AddMinutes(2));

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        RecoveryKey key = result.RecoveryKey!;
        Assert.Equal(["[SĐT_002]"], key.Entries.Keys);
        Assert.Equal(["b.docx"], key.SourceFileNames);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_NothingExported_ReturnsNoKeyAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);
        File.SetLastWriteTimeUtc(docx, File.GetLastWriteTimeUtc(docx).AddMinutes(2));

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        Assert.Equal(FileExportStatus.Failed, result.Files[0].Status);
        Assert.Null(result.RecoveryKey);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_NothingApproved_ReturnsNoKeyAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);
        var request = new ExportRequest(job, [new FileExportItem(job.Files[0], [])], RecoveryOptions());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        Assert.Null(result.RecoveryKey);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_ValuesTheUserKeptAreNotInTheKeyAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Phone2);
        ScanJob job = await ScanAsync([docx]);
        FileScanResult file = job.Files[0];
        var request = new ExportRequest(job, [new FileExportItem(file, [.. file.Findings.Where(finding => finding.Value == Phone2)])], RecoveryOptions());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        Assert.Equal([Phone1, "[SĐT_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(Phone2, Assert.Single(result.RecoveryKey!.Entries).Value.Original);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_KeyAndResultDoNotPrintValuesAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1);
        ScanJob job = await ScanAsync([docx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        string text = result.ToString() + result.RecoveryKey;
        Assert.DoesNotContain(Phone1, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Email1, text, StringComparison.Ordinal);
        Assert.DoesNotContain("a.docx", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_WritesNothingExceptTheCleanFilesAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1);
        ScanJob job = await ScanAsync([docx]);

        await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        Assert.DoesNotContain(Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories), path => path.EndsWith(".veilkey", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_SameSeedAndFiles_GiveTheSameEntriesAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1, Phone2);
        ScanJob job = await ScanAsync([docx]);

        ExportResult one = await CreateService(random: new Random(3)).ExportAsync(ApproveAll(job, RecoveryOptions(OutputFolderMode.Custom, Path.Combine(_folder, "o1"))), null, Token);
        ExportResult two = await CreateService(random: new Random(9)).ExportAsync(ApproveAll(job, RecoveryOptions(OutputFolderMode.Custom, Path.Combine(_folder, "o2"))), null, Token);

        Assert.Equal(one.RecoveryKey!.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal), two.RecoveryKey!.Entries.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task ReviewPreviewCompute_ForcePseudonyms_EqualsTheTextsOfARestorableExportAsync()
    {
        string first = CreateDocx(@"in\a.docx", Phone1, Email1, Phone2);
        string second = CreateDocx(@"in\b.docx", Email2, Phone1);
        ScanJob job = await ScanAsync([first, second], ProfileWith(RedactionMethod.MaskAll));
        ExportRequest request = ApproveAll(job, RecoveryOptions());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);
        IReadOnlyDictionary<ValueGroupKey, string> preview = ReviewPreview.Compute(job.Profile, request.Items, forcePseudonyms: true);

        Assert.Equal(ExportedTextByGroup(result, request.Items).OrderBy(pair => pair.Value), preview.OrderBy(pair => pair.Value));
        Assert.Equal("[SĐT_001]", preview[GroupOf(job, Phone1)]);
        Assert.Equal("[EMAIL_002]", preview[GroupOf(job, Email2)]);
    }

    // ---- numeric and date cells of a workbook ----

    private const string Serial1990 = "32874";

    private string CreateNumberAndDateWorkbook(string relative)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet("Data");
        sheet.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Số điện thoại"), builder.Shared("C1", "Ngày sinh"), builder.Shared("D1", "Ghi chú"));
        sheet.AddRow(
            2,
            builder.Shared("A2", "An"),
            XlsxTestFileBuilder.Number("B2", "912345678"),
            XlsxTestFileBuilder.Number("C2", Serial1990 + ".5", XlsxTestFileBuilder.StyleDateBuiltIn),
            builder.Shared("D2", "gọi lại 0912345678 sau 5 giờ"));
        sheet.AddRow(
            3,
            builder.Shared("A3", "Bình"),
            builder.Shared("B3", "0987654321"),
            XlsxTestFileBuilder.Number("C3", "35065", XlsxTestFileBuilder.StyleDateBuiltIn),
            builder.Shared("D3", "ok"));
        return builder.Save(PathOf(relative));
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_WholeNumericAndDateCells_KeepTheirCellKindAndRawValueAsync()
    {
        string xlsx = CreateNumberAndDateWorkbook(@"in\book.xlsx");
        ScanJob job = await ScanAsync([xlsx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
        RecoveryKey key = result.RecoveryKey!;
        KeyValuePair<string, RecoveryEntry> number = Assert.Single(key.Entries, pair => pair.Value.Cell?.Kind == OriginalCellKind.Number);
        Assert.StartsWith("[SĐT_", number.Key, StringComparison.Ordinal);
        Assert.Equal("912345678", number.Value.Cell!.RawValue);
        Assert.Equal("0912345678", number.Value.Original);

        KeyValuePair<string, RecoveryEntry>[] dates = [.. key.Entries.Where(pair => pair.Value.Cell?.Kind == OriginalCellKind.Date).OrderBy(pair => pair.Key, StringComparer.Ordinal)];
        Assert.Equal(["[NGÀY_SINH_001]", "[NGÀY_SINH_002]"], dates.Select(pair => pair.Key));
        Assert.Equal(["01/01/1990", "01/01/1996"], dates.Select(pair => pair.Value.Original));
        Assert.Equal([Serial1990 + ".5", "35065"], dates.Select(pair => pair.Value.Cell!.RawValue));
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_PhoneInTextAndTheSameNumberInANumericCell_ShareOnePseudonymWithTheSpellingOfTheTextAsync()
    {
        string xlsx = CreateNumberAndDateWorkbook(@"in\book.xlsx");
        ScanJob job = await ScanAsync([xlsx]);

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, RecoveryOptions()), null, Token);

        // "912345678" (a number) and "0912345678" (inside a note) are one value; the cell comes first in reading order, but the
        // spelling of the text wins (it keeps the leading zero) and the cell is kept besides (plan 24, decision 13).
        RecoveryKey key = result.RecoveryKey!;
        RecoveryEntry first = key.Entries["[SĐT_001]"];
        Assert.Equal("0912345678", first.Original);
        Assert.Equal(OriginalCellKind.Number, first.Cell!.Kind);
        Assert.Null(key.Entries["[SĐT_002]"].Cell);
    }

    [Fact]
    public async Task ExportAsync_RecoveryOn_PhoneInsideALongerTextCell_HasNoCellKindAsync()
    {
        string xlsx = CreateNumberAndDateWorkbook(@"in\book.xlsx");
        ScanJob job = await ScanAsync([xlsx]);
        FileScanResult file = job.Files[0];
        Finding inNote = Assert.Single(file.Findings, finding => finding.Location is XlsxLocation { CellReference: "D2" });

        Assert.Null(inNote.Cell);
        Assert.All(file.Findings.Where(finding => finding.Location is XlsxLocation { CellReference: "B3" }), finding => Assert.Null(finding.Cell));
    }
}
