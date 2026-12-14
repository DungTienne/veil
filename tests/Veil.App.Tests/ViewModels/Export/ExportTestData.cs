using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.Tests.ViewModels.Export;

/// <summary>Builds export results by hand: the screen shows results, it does not need real files.</summary>
internal static class ExportTestData
{
    /// <summary>Where the new file of an item goes with the default options (the subfolder next to the original).</summary>
    public static string NewPath(FileScanResult file, string suffix = "_cleaned")
    {
        string extension = Path.GetExtension(file.Path);
        if (string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase))
        {
            extension = ".xlsx";
        }

        return Path.Combine(Path.GetDirectoryName(file.Path)!, "Veil_cleaned", Path.GetFileNameWithoutExtension(file.Path) + suffix + extension);
    }

    /// <summary>A file that was written.</summary>
    public static FileExportResult Exported(
        FileExportItem item,
        string? outputPath = null,
        Verification? verification = null,
        MetadataReport? metadata = null,
        long size = 2048,
        int skipped = 0)
    {
        var counts = new Dictionary<FindingKind, int>();
        foreach (Finding finding in item.Approved)
        {
            counts[finding.Kind] = counts.GetValueOrDefault(finding.Kind) + 1;
        }

        return new FileExportResult(
            item.File.Path,
            outputPath ?? NewPath(item.File),
            item.File.Source?.Type,
            FileExportStatus.Exported,
            Error: null,
            counts,
            item.Approved.Count,
            skipped,
            verification ?? new Verification(VerificationStatus.Clean, [], 0),
            metadata ?? MetadataReport.Empty,
            DocxReport: null,
            XlsxReport: null,
            item.File.XlsLost,
            size,
            TimeSpan.FromSeconds(1));
    }

    /// <summary>A file that was not written.</summary>
    public static FileExportResult NotExported(FileExportItem item, FileExportStatus status, FileErrorCode? error = null) =>
        new(
            item.File.Path,
            OutputPath: null,
            item.File.Source?.Type,
            status,
            error,
            new Dictionary<FindingKind, int>(),
            ReplacementCount: 0,
            SkippedCount: 0,
            Verification.NotRun,
            Metadata: null,
            DocxReport: null,
            XlsxReport: null,
            XlsLost: null,
            OutputSize: null,
            TimeSpan.Zero);

    /// <summary>The result of an export: the files and the totals the core would have counted.</summary>
    public static ExportResult Result(ExportRequest request, IReadOnlyList<FileExportResult> files, TimeSpan? duration = null)
    {
        var distinct = new Dictionary<FindingKind, int>();
        var seen = new HashSet<ValueGroupKey>();
        for (int i = 0; i < files.Count; i++)
        {
            if (files[i].Status != FileExportStatus.Exported)
            {
                continue;
            }

            foreach (Finding finding in request.Items[i].Approved)
            {
                if (seen.Add(ValueGroupKey.For(finding)))
                {
                    distinct[finding.Kind] = distinct.GetValueOrDefault(finding.Kind) + 1;
                }
            }
        }

        return new ExportResult(files, distinct, files.Sum(file => file.ReplacementCount), duration ?? TimeSpan.FromSeconds(14));
    }

    /// <summary>An export that writes every file at once, reporting every step.</summary>
    public static Task<ExportResult> Succeed(ExportRequest request, IProgress<ExportProgress> progress, CancellationToken ct)
    {
        var files = new List<FileExportResult>(request.Items.Count);
        for (int i = 0; i < request.Items.Count; i++)
        {
            progress.Report(new ExportProgress(i, FileExportPhase.Queued));
        }

        for (int i = 0; i < request.Items.Count; i++)
        {
            progress.Report(new ExportProgress(i, FileExportPhase.Writing));
            progress.Report(new ExportProgress(i, FileExportPhase.Verifying));
            FileExportResult file = Exported(request.Items[i]);
            files.Add(file);
            progress.Report(new ExportProgress(i, FileExportPhase.Done, file));
        }

        return Task.FromResult(Result(request, files));
    }
}
