using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

// The redaction overrides of single values (review screen), with the helpers of ApplyServiceTests. All data is fake.
public sealed partial class ApplyServiceTests
{
    private static ValueGroupKey GroupOf(ScanJob job, string value) =>
        ValueGroupKey.For(job.Files.SelectMany(file => file.Findings).First(finding => finding.Value == value));

    [Fact]
    public async Task ExportAsync_OverrideForOneValue_ChangesOnlyThatValueAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Phone2, Phone1, Email1);
        ScanJob job = await ScanAsync([docx]);
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, Phone1)] = new(RedactionMethod.MaskAll) };

        ExportRequest request = ApproveAll(job, Options()) with { Overrides = overrides };
        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        // The first phone no longer takes a pseudonym number, so the second one becomes number 1.
        Assert.Equal(["**********", "[SĐT_001]", "**********", "[EMAIL_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(VerificationStatus.Clean, result.Files[0].Verification.Status);
    }

    [Fact]
    public async Task ExportAsync_OverrideWithoutLabel_UsesTheLabelOfTheRuleAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Email1);
        ScanJob job = await ScanAsync([docx]);
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, Email1)] = new(RedactionMethod.Label) };

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()) with { Overrides = overrides }, null, Token);

        Assert.Equal(["[SĐT_001]", "[EMAIL]"], RunTexts(result.Files[0].OutputPath!));
    }

    [Fact]
    public async Task ExportAsync_NullOrEmptyOverrides_ExportsLikeWithoutThemAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Phone2, Email1);
        ScanJob job = await ScanAsync([docx]);
        ExportRequest plain = ApproveAll(job, Options(OutputFolderMode.Custom, Path.Combine(_folder, "o1")));
        ExportRequest empty = ApproveAll(job, Options(OutputFolderMode.Custom, Path.Combine(_folder, "o2"))) with { Overrides = new Dictionary<ValueGroupKey, RedactionOptions>() };

        ExportResult first = await CreateService().ExportAsync(plain, null, Token);
        ExportResult second = await CreateService().ExportAsync(empty, null, Token);

        Assert.Equal(["[SĐT_001]", "[SĐT_002]", "[EMAIL_001]"], RunTexts(first.Files[0].OutputPath!));
        Assert.Equal(RunTexts(first.Files[0].OutputPath!), RunTexts(second.Files[0].OutputPath!));
    }

    [Fact]
    public async Task ExportAsync_OverrideForAValueThatIsNotApproved_ChangesNothingAsync()
    {
        string docx = CreateDocx(@"in\a.docx", Phone1, Phone2);
        ScanJob job = await ScanAsync([docx]);
        FileScanResult file = job.Files[0];
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, Phone1)] = new(RedactionMethod.Remove) };
        var request = new ExportRequest(job, [new FileExportItem(file, [.. file.Findings.Where(finding => finding.Value == Phone2)])], Options(), overrides);

        ExportResult result = await CreateService().ExportAsync(request, null, Token);

        Assert.Equal([Phone1, "[SĐT_001]"], RunTexts(result.Files[0].OutputPath!));
    }

    [Fact]
    public async Task ExportAsync_OverrideOnWorkbook_ChangesTheOutputOfThatValueOnlyAsync()
    {
        string xlsx = CreateWorkbook(@"in\book.xlsx", sheetCount: 1);
        ScanJob job = await ScanAsync([xlsx]);
        string firstPhone = job.Files[0].Findings.First(finding => finding.Kind == FindingKind.Phone).Value;
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, firstPhone)] = new(RedactionMethod.MaskAll) };

        ExportResult result = await CreateService().ExportAsync(ApproveAll(job, Options()) with { Overrides = overrides }, null, Token);

        string strings = Entry(result.Files[0].OutputPath!, "xl/sharedStrings.xml");
        Assert.DoesNotContain(firstPhone, strings, StringComparison.Ordinal);
        Assert.Contains("**********", strings, StringComparison.Ordinal);
        Assert.Contains("[SĐT_001]", strings, StringComparison.Ordinal);
        Assert.Contains("[SĐT_002]", strings, StringComparison.Ordinal);
        Assert.DoesNotContain("[SĐT_003]", strings, StringComparison.Ordinal);
        Assert.Equal(FileExportStatus.Exported, result.Files[0].Status);
    }

    // The text each group got in the exported files: every paragraph of the fixtures holds exactly one finding.
    private static Dictionary<ValueGroupKey, string> ExportedTextByGroup(ExportResult result, IReadOnlyList<FileExportItem> items)
    {
        var texts = new Dictionary<ValueGroupKey, string>();
        for (int file = 0; file < items.Count; file++)
        {
            List<string> runs = RunTexts(result.Files[file].OutputPath!);
            int run = 0;
            foreach (Finding finding in items[file].File.Findings)
            {
                if (items[file].Approved.Any(approved => approved.Start == finding.Start && approved.Location == finding.Location))
                {
                    texts.TryAdd(ValueGroupKey.For(finding), runs[run]);
                }

                run++;
            }
        }

        return texts;
    }

    [Fact]
    public async Task ReviewPreviewCompute_AllApproved_EqualsTheTextsOfTheExportAsync()
    {
        string first = CreateDocx(@"in\a.docx", Phone1, Email1, Phone2, Phone1);
        string second = CreateDocx(@"in\b.docx", Email2, Phone3, Email1, Phone2);
        ScanJob job = await ScanAsync([first, second]);
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [GroupOf(job, Email2)] = new(RedactionMethod.Label, "THƯ") };
        ExportRequest request = ApproveAll(job, Options()) with { Overrides = overrides };

        ExportResult result = await CreateService().ExportAsync(request, null, Token);
        IReadOnlyDictionary<ValueGroupKey, string> preview = ReviewPreview.Compute(job.Profile, request.Items, overrides);

        Assert.Equal(ExportedTextByGroup(result, request.Items).OrderBy(pair => pair.Value), preview.OrderBy(pair => pair.Value));
        Assert.Equal("[SĐT_001]", preview[GroupOf(job, Phone1)]);
        Assert.Equal("[EMAIL_001]", preview[GroupOf(job, Email1)]);
        Assert.Equal("[THƯ]", preview[GroupOf(job, Email2)]);
        Assert.Equal("[SĐT_003]", preview[GroupOf(job, Phone3)]);
    }

    [Fact]
    public async Task ReviewPreviewCompute_EarlierValueNotApproved_NumbersAgainLikeTheExportAsync()
    {
        string first = CreateDocx(@"in\a.docx", Phone1, Phone2);
        string second = CreateDocx(@"in\b.docx", Phone3, Phone2);
        ScanJob job = await ScanAsync([first, second]);
        FileExportItem[] items =
        [
            new(job.Files[0], [.. job.Files[0].Findings.Where(finding => finding.Value != Phone1)]),
            new(job.Files[1], job.Files[1].Findings),
        ];
        var request = new ExportRequest(job, items, Options());

        ExportResult result = await CreateService().ExportAsync(request, null, Token);
        IReadOnlyDictionary<ValueGroupKey, string> preview = ReviewPreview.Compute(job.Profile, items);

        Assert.Equal("[SĐT_001]", preview[GroupOf(job, Phone2)]);
        Assert.Equal("[SĐT_002]", preview[GroupOf(job, Phone3)]);
        Assert.False(preview.ContainsKey(GroupOf(job, Phone1)));
        Assert.Equal([Phone1, "[SĐT_001]"], RunTexts(result.Files[0].OutputPath!));
        Assert.Equal(["[SĐT_002]", "[SĐT_001]"], RunTexts(result.Files[1].OutputPath!));
    }

    [Fact]
    public void ExportRequest_ToString_PrintsOnlyTheNumberOfOverrides()
    {
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions>
        {
            [new ValueGroupKey(FindingKind.Phone, "r1", "0912345678")] = new(RedactionMethod.Remove),
        };
        var request = new ExportRequest(new ScanJob(PipelineTestData.Default(), [], [], [], TimeSpan.Zero), [], Options(), overrides);

        string text = request.ToString();

        Assert.DoesNotContain("0912345678", text, StringComparison.Ordinal);
        Assert.Contains("Overrides = 1", text, StringComparison.Ordinal);
    }
}
