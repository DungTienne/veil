using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The report of a batch: counts, warnings and places, built from a real scan and export. All data is fake.</summary>
public sealed class ReportBuilderTests : IDisposable
{
    private readonly ReportFlow _flow = new();

    public void Dispose() => _flow.Dispose();

    private static CancellationToken Token => ReportFlow.Token;

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    // ---- counts ----

    [Fact]
    public async Task Build_RealFlow_CountsMatchTheExportResultAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        string xls = _flow.CopyXls(@"in\old.xls", "basic.xls");
        var now = new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);

        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx, xls], timeProvider: new FixedTimeProvider(now));

        JobReport report = run.Report;
        Assert.Equal(now, report.CreatedAt);
        Assert.Equal(run.Job.Profile.Name, report.ProfileName);
        Assert.Equal(run.Job.Duration + run.Result.Duration, report.Duration);
        Assert.Equal(3, report.FileCount);
        Assert.Equal(3, report.ExportedCount);
        Assert.Equal(0, report.FailedCount);
        Assert.Equal(0, report.CancelledCount);
        Assert.Equal(run.Result.TotalReplacements, report.TotalReplacements);
        Assert.Equal(run.Result.TotalReplacements, report.CountsByKind.Values.Sum());
        Assert.Equal(run.Result.DistinctValuesByKind, report.DistinctValuesByKind);
        Assert.Equal(run.Result.DistinctValuesByKind.Values.Sum(), report.TotalDistinctValues);
        Assert.Equal(run.Result.Files.Sum(file => file.Metadata!.Total), report.MetadataRemovedTotal);
        Assert.Equal(run.Result.Files.Select(file => file.SourcePath), report.Files.Select(file => file.SourcePath));
        Assert.Equal(run.Result.Files.Select(file => file.OutputPath), report.Files.Select(file => file.OutputPath));
        for (int i = 0; i < report.Files.Count; i++)
        {
            FileReport file = report.Files[i];
            FileExportResult exported = run.Result.Files[i];
            Assert.Equal(exported.ReplacementCount, file.ReplacementCount);
            Assert.Equal(exported.ReplacementsByKind, file.ReplacementsByKind);
            Assert.Equal(exported.SkippedCount, file.SkippedCount);
            Assert.Equal(run.Job.Files[i].AllowedCount, file.AllowedCount);
            Assert.Equal(exported.Verification.Status, file.VerificationStatus);
            Assert.Equal(exported.Verification.Remaining.Count, file.RemainingCount);
            Assert.Equal(exported.Verification.SkippedFound, file.SkippedFound);
            Assert.Equal(exported.OutputSize, file.OutputSize);
            Assert.Same(exported.Metadata, file.Metadata);
            Assert.Equal(exported.Type, file.Type);
        }

        Assert.Equal([false, false, true], report.Files.Select(file => file.ConvertedFromXls));
    }

    [Fact]
    public async Task Build_FilesThatAreNotExported_AreCountedByHowTheyEndedAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string other = _flow.CreateDocx(@"in\other.docx");
        string missing = _flow.PathOf(@"in\missing.docx");
        ReportFlow.Run run = await ReportFlow.RunAsync([docx, other, missing]);
        FileExportResult[] files = [.. run.Result.Files];
        ExportResult result = run.Result with
        {
            Files = [files[0], files[1] with { Status = FileExportStatus.Cancelled, Error = FileErrorCode.Cancelled, OutputPath = null }, files[2]],
        };

        JobReport report = ReportBuilder.Build(run.Job, run.Request, result);

        Assert.Equal(3, report.FileCount);
        Assert.Equal(1, report.ExportedCount);
        Assert.Equal(1, report.FailedCount);
        Assert.Equal(1, report.CancelledCount);
        Assert.Equal(FileExportStatus.Skipped, report.Files[2].Status);
        Assert.Equal(FileErrorCode.NotFound, report.Files[2].Error);
        Assert.Null(report.Files[2].OutputPath);
        Assert.Equal(report.Files[0].ReplacementsByKind, report.CountsByKind);
    }

    [Fact]
    public async Task Build_ResultWithAnotherNumberOfFiles_ThrowsAsync()
    {
        ReportFlow.Run run = await ReportFlow.RunAsync([_flow.CreateDocx(@"in\letter.docx")]);

        Assert.Throws<ArgumentException>(() => ReportBuilder.Build(run.Job, run.Request, run.Result with { Files = [] }));
    }

    // ---- places ----

    [Fact]
    public async Task Build_Locations_AreOnlyTheApprovedFindingsOfTheExportedFilesAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        string changed = _flow.CreateDocx(@"in\changed.docx");

        // The scan result of the third file stops matching the file, so its export fails although findings are approved.
        ScanJob job = await new BatchRunner(ReportFlow.Handlers()).ScanAsync(
            [docx, xlsx, changed], PipelineTestData.Default(), new BatchOptions(2), null, null, ct: Token);
        await File.AppendAllTextAsync(changed, "changed", Token);
        ReportFlow.Run run = await ReportFlow.ExportAsync(job, file => [.. file.Findings.Take(2)]);

        JobReport report = run.Report;
        Assert.Equal(FileExportStatus.Failed, run.Result.Files[2].Status);
        Assert.Equal(run.Result.Files[0].ReplacementCount + run.Result.Files[1].ReplacementCount, report.Locations.Count);
        Assert.Equal(4, report.Locations.Count);
        Assert.All(report.Locations.Take(2), location => Assert.Equal(run.Result.Files[0].OutputPath, location.File));
        Assert.All(report.Locations.Skip(2), location => Assert.Equal(run.Result.Files[1].OutputPath, location.File));
        Assert.DoesNotContain(report.Locations, location => location.File.Contains("changed", StringComparison.Ordinal));
        Assert.Equal(job.Files[0].Findings.Take(2).Select(finding => finding.Location), report.Locations.Take(2).Select(location => location.Location));
        Assert.Equal(job.Files[1].Findings.Take(2).Select(finding => finding.Location), report.Locations.Skip(2).Select(location => location.Location));
    }

    [Fact]
    public async Task Build_Locations_CarryTheKindTheRuleAndTheMethodOfTheRuleAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");

        ReportFlow.Run run = await ReportFlow.RunAsync([docx]);

        Assert.Equal(run.Job.Files[0].Findings.Count, run.Report.Locations.Count);
        Assert.Contains(run.Report.Locations, location => location is { Kind: FindingKind.Phone, RuleId: "builtin.phone", Method: RedactionMethod.Pseudonym });
        Assert.Contains(run.Report.Locations, location => location is { Kind: FindingKind.CitizenId, RuleId: "builtin.citizen-id", Method: RedactionMethod.MaskAll });
        Assert.All(run.Report.Locations, location => Assert.IsType<DocxLocation>(location.Location));
    }

    [Fact]
    public async Task Build_Locations_ComeInTheSameOrderEveryTimeAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");

        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx]);
        JobReport again = ReportBuilder.Build(run.Job, run.Request, run.Result);
        // The approved list is given in another order; the report follows the scan order.
        var reversed = run.Request with { Items = [.. run.Request.Items.Select(item => item with { Approved = [.. item.Approved.Reverse()] })] };
        JobReport fromReversed = ReportBuilder.Build(run.Job, reversed, run.Result);

        Assert.Equal(run.Report.Locations, again.Locations);
        Assert.Equal(run.Report.Locations, fromReversed.Locations);
    }

    [Fact]
    public async Task Build_ApprovedFindingOfAnUnknownRule_ThrowsAsync()
    {
        ReportFlow.Run run = await ReportFlow.RunAsync([_flow.CreateDocx(@"in\letter.docx")]);
        ScanJob foreign = run.Job with { Profile = run.Job.Profile with { Rules = [] } };

        Assert.Throws<InvalidOperationException>(() => ReportBuilder.Build(foreign, run.Request, run.Result));
    }

    // ---- warnings ----

    [Fact]
    public async Task Build_SheetWithoutHeader_IsAWarningOfTheFileAsync()
    {
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");

        ReportFlow.Run run = await ReportFlow.RunAsync([xlsx], PipelineTestData.WithRules([ReportFlow.AddressColumn()]));

        Assert.Equal(["No Header"], run.Job.Files[0].SheetsWithoutHeader);
        Assert.Equal([new ReportWarning(ReportWarningKind.SheetWithoutHeader, "No Header")], run.Report.Files[0].Warnings);
        Assert.Empty(run.Report.Warnings);
    }

    [Fact]
    public async Task Build_XlsWithLostParts_ListsWhatTheCopyLosesAsync()
    {
        string xls = _flow.CopyXls(@"in\lost.xls", "lost-parts.xls");

        ReportFlow.Run run = await ReportFlow.RunAsync([xls]);

        XlsLostContent lost = run.Result.Files[0].XlsLost!;
        Assert.True(lost.HasAny);
        FileReport file = run.Report.Files[0];
        Assert.True(file.ConvertedFromXls);
        Assert.NotEmpty(file.Warnings);
        Assert.All(file.Warnings, warning => Assert.StartsWith("XlsLost", warning.Kind.ToString(), StringComparison.Ordinal));
        if (lost.Formulas > 0)
        {
            Assert.Contains(new ReportWarning(ReportWarningKind.XlsLostFormulas, Count: lost.Formulas), file.Warnings);
        }

        if (lost.Comments > 0)
        {
            Assert.Contains(new ReportWarning(ReportWarningKind.XlsLostComments, Count: lost.Comments), file.Warnings);
        }

        Assert.Equal(lost.HasMacros, file.Warnings.Any(warning => warning.Kind == ReportWarningKind.XlsLostMacros));
    }

    [Fact]
    public async Task Build_XlsThatCouldNotBeInspected_SaysSoAsync()
    {
        ReportFlow.Run run = await ReportFlow.RunAsync([_flow.CopyXls(@"in\old.xls", "basic.xls")]);
        FileExportResult exported = run.Result.Files[0] with { XlsLost = XlsLostContent.Unknown };

        JobReport report = ReportBuilder.Build(run.Job, run.Request, run.Result with { Files = [exported] });

        Assert.Equal([new ReportWarning(ReportWarningKind.XlsLostUnknown)], report.Files[0].Warnings);
    }

    [Fact]
    public async Task Build_InvalidRuleAndTimedOutRule_AreWarningsOfTheJobAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        Profile profile = PipelineTestData.WithRules([PipelineTestData.Regex("custom.broken", "(unclosed")]);
        ReportFlow.Run run = await ReportFlow.RunAsync([docx], profile);
        ScanJob job = run.Job with { TimedOutRuleIds = ["custom.slow"] };

        JobReport report = ReportBuilder.Build(job, run.Request, run.Result);

        Assert.Equal(
            [
                new ReportWarning(ReportWarningKind.InvalidRule, "custom.broken", RuleError: CustomRuleError.InvalidRegex),
                new ReportWarning(ReportWarningKind.RuleTimedOut, "custom.slow"),
            ],
            report.Warnings);
        Assert.Empty(report.Files[0].Warnings);
    }

    [Fact]
    public async Task Build_WhatTheHandlersDid_IsListedAsWarningsOfTheFileAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx]);
        FileExportResult word = run.Result.Files[0] with { DocxReport = new DocxApplyReport(3, true, 2, 4) };
        FileExportResult excel = run.Result.Files[1] with
        {
            XlsxReport = new XlsxApplyReport(true, true, true, ["Data", "Other"], 1),
        };

        JobReport report = ReportBuilder.Build(run.Job, run.Request, run.Result with { Files = [word, excel] });

        Assert.Equal(
            [
                new ReportWarning(ReportWarningKind.DocxAcceptedRevisions, Count: 3),
                new ReportWarning(ReportWarningKind.DocxChartsRedrawn),
                new ReportWarning(ReportWarningKind.DocxRemovedChartWorkbooks, Count: 2),
                new ReportWarning(ReportWarningKind.DocxRemovedEmbeddedObjects, Count: 4),
            ],
            report.Files[0].Warnings);
        Assert.Equal(
            [
                new ReportWarning(ReportWarningKind.XlsxPivotTablesRefreshed),
                new ReportWarning(ReportWarningKind.XlsxRemovedPivotTable, "Data"),
                new ReportWarning(ReportWarningKind.XlsxRemovedPivotTable, "Other"),
                new ReportWarning(ReportWarningKind.XlsxChartsRedrawn),
                new ReportWarning(ReportWarningKind.XlsxRemovedChartWorkbooks, Count: 1),
                new ReportWarning(ReportWarningKind.XlsxExternalLinksCleared),
            ],
            report.Files[1].Warnings);
    }

    [Fact]
    public async Task Build_ApprovedSubset_ReportsTheSkippedFindingsAndTheCheckAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");

        ReportFlow.Run run = await ReportFlow.RunAsync([docx], approve: file => [.. file.Findings.Where(finding => finding.Kind != FindingKind.Email)]);

        FileReport file = run.Report.Files[0];
        Assert.Equal(2, file.SkippedCount);
        Assert.Equal(2, file.SkippedFound);
        Assert.Equal(VerificationStatus.Clean, file.VerificationStatus);
        Assert.Equal(0, file.RemainingCount);
        Assert.DoesNotContain(FindingKind.Email, file.ReplacementsByKind.Keys);
        Assert.DoesNotContain(run.Report.Locations, location => location.Kind == FindingKind.Email);
    }

    // ---- privacy ----

    [Fact]
    public async Task Build_Report_HoldsNoValueAndNoReplacementAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        Profile profile = PipelineTestData.WithRules([ReportFlow.AddressColumn()]);

        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx], profile);

        string printed = run.Report.ToString();
        List<string> strings = ReportFlow.AllStrings(run.Report);
        Assert.NotEmpty(run.Report.Locations);
        foreach (string value in ReportFlow.OriginalValues)
        {
            Assert.DoesNotContain(value, printed, StringComparison.Ordinal);
            Assert.DoesNotContain(strings, text => text.Contains(value, StringComparison.Ordinal));
        }

        // The pseudonyms and the masks that replaced the values.
        Assert.DoesNotContain(strings, text => text.Contains("[SĐT_", StringComparison.Ordinal) || text.Contains("[EMAIL_", StringComparison.Ordinal) || text.Contains("****", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Report.Files.Select(file => file.ToString()), text => text.Contains(ReportFlow.Phone1, StringComparison.Ordinal));
        Assert.DoesNotContain("[SĐT_", string.Join('\n', run.Report.Locations.Select(location => location.ToString())), StringComparison.Ordinal);
    }
}
