using System.Diagnostics;
using System.Globalization;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Performance;

/// <summary>The limits of the performance tests: the requirements (NFR) and the bounds set from measured numbers.</summary>
internal static class PerfLimits
{
    /// <summary>NFR: a workbook of 30 sheets by 30,000 rows is scanned in less than a minute.</summary>
    public static readonly TimeSpan NfrScan = TimeSpan.FromSeconds(60);

    /// <summary>NFR: the process stays below 2 GB.</summary>
    public const long NfrMemory = 2L * 1024 * 1024 * 1024;

    private const long Gigabyte = 1024L * 1024 * 1024;

    // Bounds against a slowdown: about one and a half times the worst of three runs on the development machine (16 logical
    // processors, 32 GB), measured in Release on 2026-12-14. Working sets are those of the whole test process, so they include
    // what earlier tests left behind.

    /// <summary>Scan of the workbook: 2.4 to 8.2 s, working set up to 0.8 GB.</summary>
    public static readonly Limit XlsxScan = new(TimeSpan.FromSeconds(12), Gigabyte);

    /// <summary>
    /// NFR (plan 23): export and check of the workbook in less than 20 s. Measured after plan 23 at 12.0 to 12.7 s on the
    /// development machine while it ran about three times slower than on 2026-12-14; working set up to 0.45 GB.
    /// </summary>
    public static readonly Limit XlsxExport = new(TimeSpan.FromSeconds(20), Gigabyte);

    /// <summary>Scan of the document: 0.3 to 0.6 s.</summary>
    public static readonly Limit DocxScan = new(TimeSpan.FromSeconds(2), Gigabyte);

    /// <summary>Export and check of the document: 1.4 to 1.5 s.</summary>
    public static readonly Limit DocxExport = new(TimeSpan.FromSeconds(3), Gigabyte);

    /// <summary>Scan of the .xls workbook: 1.1 to 2.2 s.</summary>
    public static readonly Limit XlsScan = new(TimeSpan.FromSeconds(4), Gigabyte);

    /// <summary>Export and check of the .xls workbook: 2.6 to 3.8 s.</summary>
    public static readonly Limit XlsExport = new(TimeSpan.FromSeconds(6), Gigabyte);

    /// <summary>
    /// NFR (plan 24): analysis and restore of the workbook, every value a code, in the same order of time as the export, under 20 s.
    /// Measured 2026-12-21 at 11.1 s (two runs; export with the check took 11.2 s in the same runs); working set up to 0.5 GB.
    /// </summary>
    public static readonly Limit XlsxRestore = new(TimeSpan.FromSeconds(20), Gigabyte);

    /// <summary>Analysis and restore of the document with a code in every tenth paragraph: 1.4 s (measured 2026-12-21).</summary>
    public static readonly Limit DocxRestore = new(TimeSpan.FromSeconds(3), Gigabyte);

    /// <summary>Restore (plan 24): finding and restoring the codes of a million text nodes, 0.3 to 0.6 s (measured 2026-12-21).</summary>
    public static readonly TimeSpan RestoreNodes = TimeSpan.FromSeconds(1);

    /// <summary>Fails when a measurement went over its bound.</summary>
    /// <param name="result">The numbers.</param>
    /// <param name="limit">The bound.</param>
    public static void Check(PerfResult result, Limit limit)
    {
        ArgumentNullException.ThrowIfNull(result);

        Assert.True(result.Elapsed <= limit.Time, $"{result.Name} took {result.Elapsed.TotalSeconds:F1} s (bound {limit.Time.TotalSeconds:F0} s).");
        Assert.True(result.PeakWorkingSet <= limit.Memory, $"{result.Name} reached a working set of {result.PeakWorkingSetMb:F0} MB (bound {limit.Memory / (1024 * 1024)} MB).");
    }

    /// <summary>A bound on time and on the working set.</summary>
    /// <param name="Time">The longest time.</param>
    /// <param name="Memory">The largest working set, in bytes.</param>
    public sealed record Limit(TimeSpan Time, long Memory);
}

/// <summary>One large file for a test class: it is made once, in a temp folder that is deleted afterwards.</summary>
public abstract class LargeFileFixture : IAsyncLifetime
{
    private string? _folder;

    /// <summary>Gets the generated file.</summary>
    public LargeFile File { get; private set; } = null!;

    /// <summary>Gets the folder of the file; the exports go in a subfolder of it.</summary>
    public string Folder => _folder ?? throw new InvalidOperationException("The fixture was not initialized.");

    /// <summary>Gets or sets the result of the scan of <see cref="File"/>, once a test made it.</summary>
    public ScanJob? Job { get; set; }

    /// <inheritdoc />
    public ValueTask InitializeAsync()
    {
        // xUnit builds the fixture of a class even when its tests are skipped; nothing is made then.
        if (!PerfGate.Enabled)
        {
            return ValueTask.CompletedTask;
        }

        _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-perf-" + Guid.NewGuid().ToString("N"))).FullName;
        using var meter = PerfMeter.Start("generate file");
        string name = Create(_folder, out LargeFile file);
        File = file;
        PerfResult result = meter.Stop();
        PerfMeter.Report(result.Describe(Path.GetFileName(name) + $": {file.SizeMb:F1} MB on disk, {file.TextCells:N0} texts, {file.SensitiveTexts:N0} with a made-up phone, email or id"));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Makes the file.</summary>
    /// <param name="folder">The folder to make it in.</param>
    /// <param name="file">The file that was made.</param>
    /// <returns>The file name, for the report.</returns>
    protected abstract string Create(string folder, out LargeFile file);
}

/// <summary>The scan and the export of one file, measured; shared by the tests of the three formats.</summary>
internal static class PerfScenarios
{
    /// <summary>Scans the file the way the app does (default profile, default parallelism) and checks it was read completely.</summary>
    public static async Task<(ScanJob Job, PerfResult Result)> ScanAsync(string label, LargeFile file)
    {
        var runner = new BatchRunner([new DocxHandler(), new XlsxHandler(), new XlsHandler()]);
        Profile profile = DefaultProfile.Create("perf");
        var options = new BatchOptions(AppSettings.Default.EffectiveParallelFiles(Environment.ProcessorCount));

        (ScanJob job, PerfResult result) = await PerfMeter.RunAsync(
            $"scan {label}",
            () => runner.ScanAsync([file.Path], profile, options, ct: TestContext.Current.CancellationToken),
            scanned => $"{scanned.Files[0].Findings.Count:N0} findings, {scanned.Files[0].AllowedCount:N0} allowed, {scanned.Files[0].Sheets.Count} sheets, parallel files {options.MaxParallelFiles}, sheets {options.MaxParallelSheets}");

        FileScanResult scan = Assert.Single(job.Files);
        Assert.Equal(FileScanState.Scanned, scan.Status);
        return (job, result);
    }

    /// <summary>Exports the scanned file with every finding approved and the check after it (F20) on.</summary>
    public static async Task<(ExportResult Export, PerfResult Result)> ExportAsync(string label, ScanJob job, string folder)
    {
        var service = new ApplyService([new DocxHandler(), new XlsxHandler(), new XlsHandler()], new MetadataCleaner());
        var options = new ExportOptions(
            OutputFolderMode.Custom,
            Path.Combine(folder, "out"),
            "_cleaned",
            MetadataOptions.Default,
            Verify: true,
            AppSettings.Default.EffectiveParallelFiles(Environment.ProcessorCount));
        var request = new ExportRequest(job, [.. job.Files.Select(file => new FileExportItem(file, file.Findings))], options);
        var phases = new PhaseClock();

        (ExportResult export, PerfResult result) = await PerfMeter.RunAsync(
            $"export + verify {label}",
            () =>
            {
                phases.Start();
                return service.ExportAsync(request, phases, TestContext.Current.CancellationToken);
            },
            exported => $"{exported.TotalReplacements:N0} replacements, verification {exported.Files[0].Verification.Status}, output {(exported.Files[0].OutputSize ?? 0) / (1024d * 1024d):F1} MB | {phases.Describe()}");

        FileExportResult file = Assert.Single(export.Files);
        Assert.Equal(FileExportStatus.Exported, file.Status);
        Assert.Equal(VerificationStatus.Clean, file.Verification.Status);
        return (export, result);
    }

    // Times the phases of a one-file export from its progress reports, which arrive on the exporting thread.
    private sealed class PhaseClock : IProgress<ExportProgress>
    {
        private readonly Stopwatch _watch = new();
        private TimeSpan? _writing;
        private TimeSpan? _verifying;
        private TimeSpan? _done;

        public void Start() => _watch.Restart();

        public void Report(ExportProgress value)
        {
            switch (value.Phase)
            {
                case FileExportPhase.Writing:
                    _writing ??= _watch.Elapsed;
                    break;
                case FileExportPhase.Verifying:
                    _verifying ??= _watch.Elapsed;
                    break;
                case FileExportPhase.Done:
                    _done ??= _watch.Elapsed;
                    break;
                default:
                    break;
            }
        }

        public string Describe()
        {
            TimeSpan writing = _writing ?? TimeSpan.Zero;
            TimeSpan verifying = _verifying ?? writing;
            TimeSpan done = _done ?? verifying;
            return string.Create(
                CultureInfo.InvariantCulture,
                $"plan {writing.TotalSeconds:F2} s, write + metadata {(verifying - writing).TotalSeconds:F2} s, verify {(done - verifying).TotalSeconds:F2} s");
        }
    }

    /// <summary>
    /// Exports the scanned file with every finding approved, every value a pseudonym and a recovery key (no check), so that there is a
    /// file full of codes to restore. Measured like the other scenarios, for comparison with the restore.
    /// </summary>
    public static async Task<(string CleanPath, RecoveryKey Key, int Replacements)> ExportForRestoreAsync(string label, ScanJob job, string folder)
    {
        var service = new ApplyService([new DocxHandler(), new XlsxHandler(), new XlsHandler()], new MetadataCleaner());
        var options = new ExportOptions(
            OutputFolderMode.Custom,
            Path.Combine(folder, "recoverable"),
            "_cleaned",
            MetadataOptions.Default,
            Verify: false,
            AppSettings.Default.EffectiveParallelFiles(Environment.ProcessorCount))
        { EnableRecovery = true };
        var request = new ExportRequest(job, [.. job.Files.Select(file => new FileExportItem(file, file.Findings))], options);

        (ExportResult export, _) = await PerfMeter.RunAsync(
            $"export with recovery key {label}",
            () => service.ExportAsync(request, null, TestContext.Current.CancellationToken),
            exported => $"{exported.TotalReplacements:N0} replacements, {exported.RecoveryKey?.Entries.Count ?? 0:N0} codes in the key");

        FileExportResult file = Assert.Single(export.Files);
        Assert.Equal(FileExportStatus.Exported, file.Status);
        return (file.OutputPath!, Assert.IsType<RecoveryKey>(export.RecoveryKey), file.ReplacementCount);
    }

    /// <summary>Analyzes and restores a file full of codes the way the app does (default parallelism, every bent code accepted).</summary>
    public static async Task<(RestoreFileResult File, PerfResult Result)> RestoreAsync(string label, string cleanPath, RecoveryKey key)
    {
        var service = new RestoreService([new DocxHandler(), new XlsxHandler(), new XlsHandler()]);
        var options = new BatchOptions(AppSettings.Default.EffectiveParallelFiles(Environment.ProcessorCount));
        PseudonymLookup lookup = PseudonymLookup.From(key);

        (RestoreResult restored, PerfResult result) = await PerfMeter.RunAsync(
            $"analyze + restore {label}",
            async () =>
            {
                RestoreAnalysis analysis = await service.AnalyzeAsync([cleanPath], lookup, options, ct: TestContext.Current.CancellationToken);
                return await service.RestoreAsync(analysis, RestoreChoices.All, options, ct: TestContext.Current.CancellationToken);
            },
            outcome => $"{outcome.Files[0].ExactCount:N0} exact codes, {outcome.Files[0].AcceptedFuzzyCount:N0} bent, output {(outcome.Files[0].OutputSize ?? 0) / (1024d * 1024d):F1} MB");

        RestoreFileResult file = Assert.Single(restored.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        return (file, result);
    }

    /// <summary>Gets the scan of the fixture; scans the file (without a limit) when no test did yet.</summary>
    public static async Task<ScanJob> JobOfAsync(string label, LargeFileFixture fixture)
    {
        if (fixture.Job is { } job)
        {
            return job;
        }

        (fixture.Job, _) = await ScanAsync(label, fixture.File);
        return fixture.Job;
    }
}
