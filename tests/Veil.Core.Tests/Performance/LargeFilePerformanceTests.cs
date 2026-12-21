using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Performance;

/// <summary>Fixture: the workbook of 30 sheets by 30,000 rows.</summary>
public sealed class LargeWorkbookFixture : LargeFileFixture
{
    /// <inheritdoc />
    protected override string Create(string folder, out LargeFile file)
    {
        file = LargeFileFactory.CreateWorkbook(folder);
        return file.Path;
    }
}

/// <summary>Fixture: the Word document of 150,000 paragraphs.</summary>
public sealed class LargeDocumentFixture : LargeFileFixture
{
    /// <inheritdoc />
    protected override string Create(string folder, out LargeFile file)
    {
        file = LargeFileFactory.CreateDocument(folder);
        return file.Path;
    }
}

/// <summary>Fixture: the .xls workbook of 65,536 rows.</summary>
public sealed class LargeLegacyWorkbookFixture : LargeFileFixture
{
    /// <inheritdoc />
    protected override string Create(string folder, out LargeFile file)
    {
        file = LargeFileFactory.CreateLegacyWorkbook(folder);
        return file.Path;
    }
}

/// <summary>
/// Opt-in (<c>VEIL_PERF=1</c>, Release) measurements of the pipeline on large fake files. The first test of each file holds the
/// requirement (NFR) of the scan; the bounds of the others are about one and a half times the numbers measured on the
/// development machine, so they catch a slowdown without failing on noise.
/// </summary>
[Collection(PerfSerial.Name)]
public sealed class LargeWorkbookPerformanceTests(LargeWorkbookFixture fixture) : IClassFixture<LargeWorkbookFixture>
{
    [PerfFact]
    public async Task Scan_Workbook_30SheetsBy30000Rows_MeetsTheRequirementsAsync()
    {
        (var job, PerfResult result) = await PerfScenarios.ScanAsync("xlsx 30 sheets x 30,000 rows", fixture.File);
        fixture.Job = job;

        Assert.Equal(LargeFileFactory.Sheets, job.Files[0].Sheets.Count);
        Assert.True(job.Files[0].Findings.Count >= fixture.File.SensitiveTexts * 0.9, $"Only {job.Files[0].Findings.Count} findings for {fixture.File.SensitiveTexts} sensitive texts.");
        Assert.True(result.Elapsed < PerfLimits.NfrScan, $"The scan took {result.Elapsed.TotalSeconds:F1} s (requirement: under {PerfLimits.NfrScan.TotalSeconds:F0} s).");
        Assert.True(result.PeakWorkingSet < PerfLimits.NfrMemory, $"The scan reached a working set of {result.PeakWorkingSetMb:F0} MB (requirement: under 2048 MB).");
        PerfLimits.Check(result, PerfLimits.XlsxScan);
    }

    [PerfFact]
    public async Task Export_Workbook_30SheetsBy30000Rows_WithVerificationAsync()
    {
        var job = await PerfScenarios.JobOfAsync("xlsx 30 sheets x 30,000 rows", fixture);

        (_, PerfResult result) = await PerfScenarios.ExportAsync("xlsx 30 sheets x 30,000 rows", job, fixture.Folder);

        PerfLimits.Check(result, PerfLimits.XlsxExport);
    }

    [PerfFact]
    public async Task Restore_Workbook_30SheetsBy30000Rows_EveryValueACodeAsync()
    {
        var job = await PerfScenarios.JobOfAsync("xlsx 30 sheets x 30,000 rows", fixture);
        (string cleanPath, RecoveryKey key, int replacements) = await PerfScenarios.ExportForRestoreAsync("xlsx 30 sheets x 30,000 rows", job, fixture.Folder);

        (RestoreFileResult file, PerfResult result) = await PerfScenarios.RestoreAsync("xlsx 30 sheets x 30,000 rows", cleanPath, key);

        Assert.Equal(replacements, file.ExactCount);
        Assert.Equal(0, file.SkippedFuzzyCount);
        PerfLimits.Check(result, PerfLimits.XlsxRestore);
    }
}

/// <summary>Opt-in measurements of a large Word document.</summary>
[Collection(PerfSerial.Name)]
public sealed class LargeDocumentPerformanceTests(LargeDocumentFixture fixture) : IClassFixture<LargeDocumentFixture>
{
    [PerfFact]
    public async Task Scan_Document_150000ParagraphsAsync()
    {
        (var job, PerfResult result) = await PerfScenarios.ScanAsync("docx 150,000 paragraphs", fixture.File);
        fixture.Job = job;

        Assert.True(job.Files[0].Findings.Count >= fixture.File.SensitiveTexts * 0.9, $"Only {job.Files[0].Findings.Count} findings for {fixture.File.SensitiveTexts} sensitive texts.");
        PerfLimits.Check(result, PerfLimits.DocxScan);
    }

    [PerfFact]
    public async Task Export_Document_150000Paragraphs_WithVerificationAsync()
    {
        var job = await PerfScenarios.JobOfAsync("docx 150,000 paragraphs", fixture);

        (_, PerfResult result) = await PerfScenarios.ExportAsync("docx 150,000 paragraphs", job, fixture.Folder);

        PerfLimits.Check(result, PerfLimits.DocxExport);
    }

    [PerfFact]
    public async Task Restore_Document_150000Paragraphs_EveryValueACodeAsync()
    {
        var job = await PerfScenarios.JobOfAsync("docx 150,000 paragraphs", fixture);
        (string cleanPath, RecoveryKey key, int replacements) = await PerfScenarios.ExportForRestoreAsync("docx 150,000 paragraphs", job, fixture.Folder);

        (RestoreFileResult file, PerfResult result) = await PerfScenarios.RestoreAsync("docx 150,000 paragraphs", cleanPath, key);

        Assert.Equal(replacements, file.ExactCount);
        PerfLimits.Check(result, PerfLimits.DocxRestore);
    }
}

/// <summary>Opt-in measurements of a large .xls workbook (BIFF8 made by <see cref="LargeXlsWriter"/>).</summary>
[Collection(PerfSerial.Name)]
public sealed class LargeLegacyWorkbookPerformanceTests(LargeLegacyWorkbookFixture fixture) : IClassFixture<LargeLegacyWorkbookFixture>
{
    [PerfFact]
    public async Task Scan_LegacyWorkbook_65536RowsAsync()
    {
        (var job, PerfResult result) = await PerfScenarios.ScanAsync("xls 65,536 rows x 4 columns", fixture.File);
        fixture.Job = job;

        Assert.True(job.Files[0].Findings.Count >= fixture.File.SensitiveTexts * 0.9, $"Only {job.Files[0].Findings.Count} findings for {fixture.File.SensitiveTexts} sensitive texts.");
        PerfLimits.Check(result, PerfLimits.XlsScan);
    }

    [PerfFact]
    public async Task Export_LegacyWorkbook_65536Rows_WithVerificationAsync()
    {
        var job = await PerfScenarios.JobOfAsync("xls 65,536 rows x 4 columns", fixture);

        (_, PerfResult result) = await PerfScenarios.ExportAsync("xls 65,536 rows x 4 columns", job, fixture.Folder);

        PerfLimits.Check(result, PerfLimits.XlsExport);
    }
}
