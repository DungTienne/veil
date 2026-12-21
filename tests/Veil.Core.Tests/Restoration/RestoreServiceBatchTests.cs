using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xls;
using Veil.Core.Tests.Profiles;
using Xunit;

namespace Veil.Core.Tests.Restoration;

/// <summary>The batch behavior of the restore: names, order, errors, cancelling, the keys that fit, and the log. All data is fake.</summary>
public sealed class RestoreServiceBatchTests : RestoreTestBase
{
    private const string Phone = "0912 345 678";
    private const string OtherPhone = "0987 654 321";
    private const string Email = "a.nguyen@example.com";

    private static readonly string[] _allCodes = ["[EMAIL_001]", "[STK_001]", "[SĐT_001]", "[SĐT_002]"];

    private static readonly string[] _firstFileCodes = ["[EMAIL_001]", "[SĐT_001]", "[SĐT_002]"];

    private static PseudonymLookup Lookup(params (string Pseudonym, string Original)[] entries) => RestoreTestLookups.From(entries);

    private static PseudonymLookup StandardLookup() =>
        Lookup(("[SĐT_001]", Phone), ("[SĐT_002]", OtherPhone), ("[EMAIL_001]", Email));

    private string CreateDocx(string relative, params string[] paragraphs)
    {
        var builder = new DocxTestFileBuilder();
        builder.Add([.. paragraphs.Select(DocxTestFileBuilder.ParaText)]);
        return builder.Save(PathOf(relative));
    }

    private static async Task<RestoreAnalysis> AnalyzeAsync(PseudonymLookup lookup, params string[] paths) =>
        await CreateService().AnalyzeAsync(paths, lookup, Parallel, ct: Token);

    // ---- names and the AI file ----

    [Fact]
    public async Task RestoreAsync_SameAiFileRestoredAgain_NeverOverwritesAndNumbersTheNameAsync()
    {
        string ai = CreateDocx(@"ai\ket-qua.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        RestoreResult first = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);
        string firstHash = Hash(first.Files[0].OutputPath!);
        RestoreResult second = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);
        RestoreResult third = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        Assert.Equal(PathOf(@"ai\ket-qua_restored.docx"), first.Files[0].OutputPath);
        Assert.Equal(PathOf(@"ai\ket-qua_restored (2).docx"), second.Files[0].OutputPath);
        Assert.Equal(PathOf(@"ai\ket-qua_restored (3).docx"), third.Files[0].OutputPath);
        Assert.Equal(firstHash, Hash(first.Files[0].OutputPath!));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task RestoreAsync_NameTakenByAnotherFile_KeepsThatFileAsItWasAsync()
    {
        string ai = CreateDocx(@"ai\ket-qua.docx", "Gọi [SĐT_001]");
        string taken = PathOf(@"ai\ket-qua_restored.docx");
        File.WriteAllText(taken, "not a document");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        Assert.Equal(PathOf(@"ai\ket-qua_restored (2).docx"), result.Files[0].OutputPath);
        Assert.Equal("not a document", File.ReadAllText(taken));
    }

    [Fact]
    public async Task RestoreAsync_NameAppearsAfterTheAnalysis_IsStillNotOverwrittenAsync()
    {
        string ai = CreateDocx(@"ai\ket-qua.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        // Somebody puts a file there while the restore is waiting for the user: the resolver looks at the disk when it restores.
        File.WriteAllText(PathOf(@"ai\ket-qua_restored.docx"), "other");
        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        Assert.Equal(PathOf(@"ai\ket-qua_restored (2).docx"), result.Files[0].OutputPath);
        Assert.Equal("other", File.ReadAllText(PathOf(@"ai\ket-qua_restored.docx")));
    }

    [Fact]
    public async Task RestoreAsync_TwoAiFilesWithTheSameNameInDifferentFolders_EachGetsItsOwnCopyAsync()
    {
        string first = CreateDocx(@"a\ket-qua.docx", "Gọi [SĐT_001]");
        string second = CreateDocx(@"b\ket-qua.docx", "Gọi [SĐT_002]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([first, second], StandardLookup(), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        Assert.Equal([PathOf(@"a\ket-qua_restored.docx"), PathOf(@"b\ket-qua_restored.docx")], result.Files.Select(file => file.OutputPath));
        Assert.Equal([$"Gọi {Phone}"], await TextsAsync(result.Files[0].OutputPath!));
        Assert.Equal([$"Gọi {OtherPhone}"], await TextsAsync(result.Files[1].OutputPath!));
    }

    [Fact]
    public async Task RestoreAsync_AiFileIsNeverChanged_EvenWhenTheRestoreFailsAsync()
    {
        string ai = CreateDocx(@"ai\ket-qua.docx", "Gọi [SĐT_001]");
        (string Hash, DateTime Written) before = (Hash(ai), File.GetLastWriteTimeUtc(ai));
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.Equal(before, (Hash(ai), File.GetLastWriteTimeUtc(ai)));
    }

    // ---- results ----

    [Fact]
    public async Task AnalyzeAsync_AndRestoreAsync_KeepTheOrderOfThePathsWhateverTheParallelismAsync()
    {
        string[] paths = [.. Enumerable.Range(0, 7).Select(index => CreateDocx($"ai\\f{index}.docx", [.. Enumerable.Range(0, index + 1).Select(n => n % 2 == 0 ? "Gọi [SĐT_001]" : "Gọi sđt_002"), "[SĐT_099]"]))];
        PseudonymLookup lookup = StandardLookup();

        RestoreAnalysis sequential = await CreateService().AnalyzeAsync(paths, lookup, new BatchOptions(1, 1), ct: Token);
        RestoreAnalysis parallel = await CreateService().AnalyzeAsync(paths, lookup, new BatchOptions(4, 4), ct: Token);

        Assert.Equal(paths, parallel.Files.Select(file => file.Path));
        Assert.Equal(Describe(sequential), Describe(parallel));
        RestoreResult restored = await CreateService().RestoreAsync(parallel, RestoreChoices.All, new BatchOptions(4, 4), ct: Token);
        Assert.Equal(paths.Select(path => path.Replace(".docx", "_restored.docx", StringComparison.Ordinal)), restored.Files.Select(file => file.OutputPath));
        Assert.Equal(Enumerable.Range(1, 7).Select(count => (count + 1) / 2), restored.Files.Select(file => file.ExactCount));
        Assert.Equal(Enumerable.Range(1, 7).Select(count => count / 2), restored.Files.Select(file => file.AcceptedFuzzyCount));
    }

    private static string Describe(RestoreAnalysis analysis) =>
        string.Join(
            ";",
            analysis.Files.Select(file => $"{file.Path}:{file.ExactCount}:{string.Join(',', file.Pending.Select(item => item.InputStart))}:{file.Unknown.Count}"))
        + "|" + string.Join(',', analysis.LostPseudonyms);

    [Fact]
    public async Task AnalyzeAsync_CodesNotInAnyFile_AreLostAndSortedAsync()
    {
        string first = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        string second = CreateDocx(@"ai\b.docx", $"Mail [EMAIL_001]");
        PseudonymLookup lookup = Lookup(("[SĐT_001]", Phone), ("[SĐT_002]", OtherPhone), ("[EMAIL_001]", Email), ("[EMAIL_002]", "b@example.org"));

        RestoreAnalysis analysis = await AnalyzeAsync(lookup, first, second);

        Assert.Equal(["[EMAIL_002]", "[SĐT_002]"], analysis.LostPseudonyms);
        Assert.True(analysis.LostIsComplete);
        Assert.Equal(["[SĐT_001]"], analysis.Files[0].FoundPseudonyms);
    }

    [Fact]
    public async Task RestoreAsync_FileWithNoCode_IsNotWrittenAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Không có mã nào ở đây");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.NothingToRestore, file.Status);
        Assert.Null(file.OutputPath);
        Assert.Single(Directory.EnumerateFiles(PathOf("ai")));
    }

    [Fact]
    public async Task RestoreAsync_OnlyBentCodesAndNoneAccepted_IsNotWrittenAndCountsThemAsLeftAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Gọi sđt_001 và [sđt-002]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.NothingToRestore, file.Status);
        Assert.Equal(2, file.SkippedFuzzyCount);
        Assert.Equal(0, file.AcceptedFuzzyCount);
        Assert.Null(file.OutputPath);
    }

    [Fact]
    public async Task RestoreAsync_AcceptingABentCodeOfAnotherFile_DoesNotRestoreThisOneAsync()
    {
        string first = CreateDocx(@"ai\a.docx", "Gọi sđt_001");
        string second = CreateDocx(@"ai\b.docx", "Gọi sđt_001");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([first, second], StandardLookup(), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.Only(analysis.Files[1].Pending.Select(item => item.Id)), Parallel, ct: Token);

        Assert.Equal([RestoreFileStatus.NothingToRestore, RestoreFileStatus.Restored], result.Files.Select(file => file.Status));
        Assert.Equal([$"Gọi {Phone}"], await TextsAsync(result.Files[1].OutputPath!));
    }

    // ---- errors ----

    [Fact]
    public async Task AnalyzeAsync_FileThatCannotBeRead_IsReportedAndTheOthersGoOnAsync()
    {
        string good = CreateDocx(@"ai\good.docx", "Gọi [SĐT_001]");
        string unsupported = PathOf(@"ai\ghi-chu.txt");
        File.WriteAllText(unsupported, "[SĐT_001]");
        string missing = PathOf(@"ai\mat.docx");
        string damaged = PathOf(@"ai\hong.docx");
        File.WriteAllText(damaged, "this is not a zip");
        string encrypted = PathOf(@"ai\bi-khoa.xls");
        File.Copy(XlsFixtures.Path("encrypted.xls"), encrypted);

        RestoreAnalysis analysis = await AnalyzeAsync(StandardLookup(), good, unsupported, missing, damaged, encrypted);

        Assert.Equal(
            [null, FileErrorCode.UnsupportedFormat, FileErrorCode.NotFound, FileErrorCode.Corrupted, FileErrorCode.PasswordProtected],
            analysis.Files.Select(file => file.Error));
        Assert.Equal(1, analysis.Files[0].ExactCount);
        Assert.False(analysis.LostIsComplete);
        Assert.Equal(["[EMAIL_001]", "[SĐT_002]"], analysis.LostPseudonyms);

        RestoreResult result = await CreateService().RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.Equal(
            [RestoreFileStatus.Restored, RestoreFileStatus.Skipped, RestoreFileStatus.Skipped, RestoreFileStatus.Skipped, RestoreFileStatus.Skipped],
            result.Files.Select(file => file.Status));
        Assert.Equal(analysis.Files.Select(file => file.Error), result.Files.Select(file => file.Error));
        Assert.All(result.Files.Skip(1), file => Assert.Null(file.OutputPath));
    }

    [Fact]
    public async Task RestoreAsync_AiFileChangedAfterTheAnalysis_FailsThatFileOnlyAsync()
    {
        string changed = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        string fine = CreateDocx(@"ai\b.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([changed, fine], StandardLookup(), Parallel, ct: Token);
        File.SetLastWriteTimeUtc(changed, File.GetLastWriteTimeUtc(changed).AddMinutes(2));

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.Equal([RestoreFileStatus.Failed, RestoreFileStatus.Restored], result.Files.Select(file => file.Status));
        Assert.Equal(FileErrorCode.SourceChanged, result.Files[0].Error);
        Assert.Null(result.Files[0].OutputPath);
        Assert.False(File.Exists(PathOf(@"ai\a_restored.docx")));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task RestoreAsync_AiFileGoneAfterTheAnalysis_FailsTheFileAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);

        File.Delete(ai);
        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.Equal(RestoreFileStatus.Failed, result.Files[0].Status);
        Assert.Equal(FileErrorCode.NotFound, result.Files[0].Error);
        Assert.Null(result.Files[0].OutputPath);
        Assert.Empty(TemporaryFiles());
    }

    // ---- cancelling ----

    [Fact]
    public async Task AnalyzeAsync_CancelledBeforeItStarts_ReturnsEveryFileAsCancelledAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        RestoreAnalysis analysis = await CreateService().AnalyzeAsync([ai, ai], StandardLookup(), Parallel, ct: cts.Token);

        Assert.All(analysis.Files, file => Assert.Equal(FileErrorCode.Cancelled, file.Error));
        Assert.False(analysis.LostIsComplete);
    }

    [Fact]
    public async Task RestoreAsync_CancelledWhileWriting_LeavesNoFileAndNoTemporaryFileAsync()
    {
        string first = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        string second = CreateDocx(@"ai\b.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([first, second], StandardLookup(), new BatchOptions(1, 1), ct: Token);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<RestoreProgress>(report =>
        {
            if (report.Phase == RestorePhase.Writing)
            {
                cts.Cancel();
            }
        });

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, new BatchOptions(1, 1), progress, cts.Token);

        Assert.Equal([RestoreFileStatus.Cancelled, RestoreFileStatus.Cancelled], result.Files.Select(file => file.Status));
        Assert.All(result.Files, file => Assert.Equal(FileErrorCode.Cancelled, file.Error));
        Assert.All(result.Files, file => Assert.Null(file.OutputPath));
        Assert.Empty(TemporaryFiles());
        Assert.Equal(2, Directory.EnumerateFiles(PathOf("ai")).Count());
    }

    [Fact]
    public async Task RestoreAsync_CancelledBeforeItStarts_ReportsEveryFileAsCancelledAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), Parallel, ct: Token);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: cts.Token);

        Assert.Equal(RestoreFileStatus.Cancelled, result.Files[0].Status);
        Assert.Single(Directory.EnumerateFiles(PathOf("ai")));
    }

    // ---- progress ----

    [Fact]
    public async Task AnalyzeAsync_AndRestoreAsync_ReportEveryFileThroughItsPhasesAsync()
    {
        string ai = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        var reports = new List<RestoreProgress>();
        var progress = new SyncProgress<RestoreProgress>(reports.Add);
        RestoreService service = CreateService();

        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], StandardLookup(), new BatchOptions(1, 1), progress, Token);
        await service.RestoreAsync(analysis, RestoreChoices.All, new BatchOptions(1, 1), progress, Token);

        Assert.Equal(
            [RestorePhase.Queued, RestorePhase.Reading, RestorePhase.Read, RestorePhase.Queued, RestorePhase.Writing, RestorePhase.Done],
            reports.Select(report => report.Phase));
        Assert.Equal(1, reports.Single(report => report.Phase == RestorePhase.Read).Analysis!.ExactCount);
        Assert.Equal(RestoreFileStatus.Restored, reports.Single(report => report.Phase == RestorePhase.Done).Result!.Status);
    }

    // ---- the key that fits ----

    [Fact]
    public async Task InventoryAsync_AndSuggestKeys_RankTheKeysByTheCodesTheyContainAsync()
    {
        string first = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001] hoặc [SĐT_002]", "Mail [EMAIL_001]");
        string second = CreateDocx(@"ai\b.docx", "Lại [SĐT_001]", "Mã [STK_001]");
        RestoreService service = CreateService();
        var keys = new[]
        {
            new RecoveryKeyCandidate(Guid.Parse("00000000-0000-0000-0000-000000000001"), Lookup(("[SĐT_001]", Phone))),
            new RecoveryKeyCandidate(Guid.Parse("00000000-0000-0000-0000-000000000002"), Lookup(("[SĐT_001]", Phone), ("[SĐT_002]", OtherPhone), ("[EMAIL_001]", Email), ("[STK_001]", "123456789"))),
            new RecoveryKeyCandidate(Guid.Parse("00000000-0000-0000-0000-000000000003"), Lookup(("[EMAIL_001]", Email), ("[CCCD_001]", "001201012345"))),
            new RecoveryKeyCandidate(Guid.Parse("00000000-0000-0000-0000-000000000004"), Lookup(("[SĐT_001]", Phone))),
        };

        CodeInventory inventory = await service.InventoryAsync([first, second], Parallel, ct: Token);
        IReadOnlyList<KeySuggestion> suggestions = RestoreService.SuggestKeys(inventory, keys);

        Assert.Equal(_allCodes, inventory.AllCodes.Order(StringComparer.Ordinal));
        Assert.Equal(_firstFileCodes, inventory.Files[0].Codes.Order(StringComparer.Ordinal));

        // The key with the most codes of the files first; the three that match one code keep the order they were given in.
        Assert.Equal([keys[1].Id, keys[0].Id, keys[2].Id, keys[3].Id], suggestions.Select(suggestion => suggestion.KeyId));
        Assert.Equal([4, 1, 1, 1], suggestions.Select(suggestion => suggestion.MatchedCount));
        Assert.All(suggestions, suggestion => Assert.Equal(4, suggestion.TotalCount));
    }

    [Fact]
    public async Task InventoryAsync_FileThatCannotBeRead_HasItsErrorAndNoCodesAsync()
    {
        string good = CreateDocx(@"ai\a.docx", "Gọi [SĐT_001]");
        string damaged = PathOf(@"ai\hong.docx");
        File.WriteAllText(damaged, "this is not a zip");

        CodeInventory inventory = await CreateService().InventoryAsync([good, damaged, PathOf(@"ai\mat.docx")], Parallel, ct: Token);

        Assert.Equal([null, FileErrorCode.Corrupted, FileErrorCode.NotFound], inventory.Files.Select(file => file.Error));
        Assert.Equal(["[SĐT_001]"], inventory.AllCodes);
    }

    // ---- the log ----

    [Fact]
    public async Task Service_Log_HasFileNamesAndCountsButNoValueAsync()
    {
        var logger = new CapturingLogger<RestoreService>();
        string ai = CreateDocx(@"ai\ket-qua.docx", "Gọi [SĐT_001] và sđt_002", "Mail [EMAIL_001]");
        string bad = PathOf(@"ai\hong.docx");
        File.WriteAllText(bad, "not a zip");
        RestoreService service = CreateService(logger);

        RestoreAnalysis analysis = await service.AnalyzeAsync([ai, bad], StandardLookup(), Parallel, ct: Token);
        await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.NotEmpty(logger.Entries);
        string log = string.Join('\n', logger.Entries.Select(entry => entry.Message));
        Assert.Contains("ket-qua.docx", log, StringComparison.Ordinal);
        Assert.Contains("Corrupted", log, StringComparison.Ordinal);
        foreach (string secret in new[] { Phone, OtherPhone, Email, "[SĐT_001]", "sđt_002", "EMAIL_001" })
        {
            Assert.DoesNotContain(secret, log, StringComparison.Ordinal);
        }
    }

    // ---- arguments ----

    [Fact]
    public async Task Arguments_Invalid_ThrowAsync()
    {
        RestoreService service = CreateService();
        PseudonymLookup lookup = StandardLookup();

        await Assert.ThrowsAsync<ArgumentNullException>(() => service.AnalyzeAsync(null!, lookup, Parallel, ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.AnalyzeAsync([], null!, Parallel, ct: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AnalyzeAsync([], lookup, new BatchOptions(0, 1), ct: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AnalyzeAsync([], lookup, new BatchOptions(1, 0), ct: Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.InventoryAsync([], new BatchOptions(0, 1), ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.RestoreAsync(null!, RestoreChoices.None, Parallel, ct: Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.RestoreAsync(new RestoreAnalysis([], [], true, TimeSpan.Zero), null!, Parallel, ct: Token));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RestoreAsync(new RestoreAnalysis([], [], true, TimeSpan.Zero), RestoreChoices.None, Parallel, ct: Token));
        Assert.Throws<ArgumentNullException>(() => RestoreService.SuggestKeys(null!, []));
    }

    [Fact]
    public async Task AnalyzeAsync_NoPaths_ReturnsAnEmptyAnalysisWithEveryCodeLostAsync()
    {
        RestoreAnalysis analysis = await CreateService().AnalyzeAsync([], StandardLookup(), Parallel, ct: Token);

        Assert.Empty(analysis.Files);
        Assert.Equal(3, analysis.LostPseudonyms.Count);
        Assert.True(analysis.LostIsComplete);
    }

    [Fact]
    public void RestoreChoices_OnlyAndAll_AcceptByIdentity()
    {
        var location = new TextLocation("doc", 0);
        var id = new FuzzyItemId(0, location, 5);

        Assert.False(RestoreChoices.None.Accepts(id));
        Assert.True(RestoreChoices.All.Accepts(id));
        Assert.True(RestoreChoices.Only([id]).Accepts(new FuzzyItemId(0, new TextLocation("doc", 0), 5)));
        Assert.False(RestoreChoices.Only([id]).Accepts(new FuzzyItemId(1, location, 5)));
        Assert.False(RestoreChoices.Only([id]).Accepts(new FuzzyItemId(0, location, 6)));
        Assert.Throws<ArgumentNullException>(() => RestoreChoices.Only(null!));
    }

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }
}
