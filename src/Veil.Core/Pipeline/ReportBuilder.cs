using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// Builds the report of a batch (F10, F20) from the scan and the export. The report holds ids, paths, names of sheets, counts
/// and codes, and never a value found in a document or a replacement, so it can be saved and shared.
/// </summary>
public static class ReportBuilder
{
    /// <summary>Builds the report of a finished export.</summary>
    /// <param name="job">The scan the export is based on.</param>
    /// <param name="request">The request that was exported; it tells which findings were approved.</param>
    /// <param name="result">The result of exporting the request.</param>
    /// <param name="timeProvider">Clock for <see cref="JobReport.CreatedAt"/>; defaults to the system clock.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentException">The result does not have one entry per item of the request.</exception>
    /// <exception cref="InvalidOperationException">An approved finding of an exported file belongs to a rule that is not in the profile.</exception>
    public static JobReport Build(ScanJob job, ExportRequest request, ExportResult result, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(result);
        if (result.Files.Count != request.Items.Count)
        {
            throw new ArgumentException("The result must have one file result for every item of the request.", nameof(result));
        }

        var files = new List<FileReport>(result.Files.Count);
        var locations = new List<ReportLocation>();
        var methods = MethodsByRuleId(job.Profile);
        var replacementsByKind = new Dictionary<FindingKind, int>();
        int exported = 0;
        int failed = 0;
        int cancelled = 0;
        int metadataTotal = 0;
        for (int index = 0; index < result.Files.Count; index++)
        {
            FileExportResult fileResult = result.Files[index];
            FileExportItem item = request.Items[index];
            files.Add(BuildFile(item.File, fileResult));
            switch (fileResult.Status)
            {
                case FileExportStatus.Exported:
                    exported++;
                    metadataTotal += fileResult.Metadata?.Total ?? 0;
                    foreach ((FindingKind kind, int count) in fileResult.ReplacementsByKind)
                    {
                        replacementsByKind[kind] = replacementsByKind.GetValueOrDefault(kind) + count;
                    }

                    AddLocations(locations, item, fileResult, methods);
                    break;
                case FileExportStatus.Cancelled:
                    cancelled++;
                    break;
                default:
                    failed++;
                    break;
            }
        }

        var distinct = new Dictionary<FindingKind, int>(result.DistinctValuesByKind);
        return new JobReport(
            (timeProvider ?? TimeProvider.System).GetLocalNow(),
            job.Profile.Name,
            job.Duration + result.Duration,
            files.Count,
            exported,
            failed,
            cancelled,
            replacementsByKind,
            distinct,
            distinct.Values.Sum(),
            result.TotalReplacements,
            metadataTotal,
            files,
            BuildJobWarnings(job),
            locations);
    }

    private static Dictionary<string, RedactionMethod> MethodsByRuleId(Profile profile)
    {
        var methods = new Dictionary<string, RedactionMethod>(StringComparer.Ordinal);
        foreach (Rule rule in profile.Rules)
        {
            // First rule wins when ids repeat, the same as the export.
            methods.TryAdd(rule.Id, rule.Redaction.Method);
        }

        return methods;
    }

    private static void AddLocations(
        List<ReportLocation> locations,
        FileExportItem item,
        FileExportResult fileResult,
        Dictionary<string, RedactionMethod> methods)
    {
        // A finding is identified by where it is, the same as the export does, so a copy of it matches.
        var approved = new HashSet<FindingKey>(item.Approved.Count);
        foreach (Finding finding in item.Approved)
        {
            approved.Add(new FindingKey(finding.Location, finding.Start, finding.Length));
        }

        string outputPath = fileResult.OutputPath ?? fileResult.SourcePath;
        foreach (Finding finding in item.File.Findings)
        {
            if (!approved.Contains(new FindingKey(finding.Location, finding.Start, finding.Length)))
            {
                continue;
            }

            if (finding.RuleId is null || !methods.TryGetValue(finding.RuleId, out RedactionMethod method))
            {
                // Only the rule id is named; the finding itself holds the sensitive value.
                throw new InvalidOperationException($"The rule '{finding.RuleId}' of the finding is not in the profile.");
            }

            locations.Add(new ReportLocation(outputPath, finding.Location, finding.Kind, finding.RuleId, method));
        }
    }

    private static List<ReportWarning> BuildJobWarnings(ScanJob job)
    {
        var warnings = new List<ReportWarning>(job.InvalidRules.Count + job.TimedOutRuleIds.Count);
        foreach (var invalid in job.InvalidRules)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.InvalidRule, invalid.RuleId, RuleError: invalid.Error));
        }

        foreach (string ruleId in job.TimedOutRuleIds)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.RuleTimedOut, ruleId));
        }

        return warnings;
    }

    private static FileReport BuildFile(FileScanResult scan, FileExportResult export)
    {
        bool exported = export.Status == FileExportStatus.Exported;
        var warnings = new List<ReportWarning>();
        if (scan.Status == FileScanState.Scanned)
        {
            foreach (string sheet in scan.SheetsWithoutHeader)
            {
                warnings.Add(new ReportWarning(ReportWarningKind.SheetWithoutHeader, sheet));
            }
        }

        if (exported)
        {
            AddXlsWarnings(warnings, export.XlsLost ?? scan.XlsLost);
            AddDocxWarnings(warnings, export.DocxReport);
            AddXlsxWarnings(warnings, export.XlsxReport);
        }

        return new FileReport(
            export.SourcePath,
            export.OutputPath,
            export.Type,
            ConvertedFromXls: exported && export.Type == DocumentType.Xls,
            export.Status,
            export.Error,
            export.ReplacementsByKind,
            export.ReplacementCount,
            export.SkippedCount,
            scan.AllowedCount,
            export.Verification.Status,
            export.Verification.Remaining.Count,
            export.Verification.SkippedFound,
            export.Metadata,
            export.OutputSize,
            warnings);
    }

    private static void AddXlsWarnings(List<ReportWarning> warnings, XlsLostContent? lost)
    {
        if (lost is null)
        {
            return;
        }

        if (!lost.IsKnown)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsLostUnknown));
            return;
        }

        AddCounted(warnings, ReportWarningKind.XlsLostFormulas, lost.Formulas);
        AddCounted(warnings, ReportWarningKind.XlsLostComments, lost.Comments);
        AddCounted(warnings, ReportWarningKind.XlsLostDrawingObjects, lost.DrawingObjects);
        AddCounted(warnings, ReportWarningKind.XlsLostHyperlinks, lost.Hyperlinks);
        AddCounted(warnings, ReportWarningKind.XlsLostDataValidations, lost.DataValidations);
        AddCounted(warnings, ReportWarningKind.XlsLostDefinedNames, lost.DefinedNames);
        AddCounted(warnings, ReportWarningKind.XlsLostChartSheets, lost.ChartSheets);
        if (lost.HasMacros)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsLostMacros));
        }
    }

    private static void AddDocxWarnings(List<ReportWarning> warnings, DocxApplyReport? report)
    {
        if (report is null)
        {
            return;
        }

        AddCounted(warnings, ReportWarningKind.DocxAcceptedRevisions, report.AcceptedRevisions);
        if (report.HasCharts)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.DocxChartsRedrawn));
        }

        AddCounted(warnings, ReportWarningKind.DocxRemovedChartWorkbooks, report.RemovedChartWorkbooks);
        AddCounted(warnings, ReportWarningKind.DocxRemovedEmbeddedObjects, report.RemovedEmbeddedObjects);
    }

    private static void AddXlsxWarnings(List<ReportWarning> warnings, XlsxApplyReport? report)
    {
        if (report is null)
        {
            return;
        }

        if (report.HasPivotTables)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsxPivotTablesRefreshed));
        }

        // The sheet name is allowed in a report; the table cannot be named without reading content.
        foreach (string sheet in report.RemovedPivotTables)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsxRemovedPivotTable, sheet));
        }

        if (report.HasCharts)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsxChartsRedrawn));
        }

        AddCounted(warnings, ReportWarningKind.XlsxRemovedChartWorkbooks, report.RemovedChartWorkbooks);
        if (report.HasExternalLinks)
        {
            warnings.Add(new ReportWarning(ReportWarningKind.XlsxExternalLinksCleared));
        }
    }

    private static void AddCounted(List<ReportWarning> warnings, ReportWarningKind kind, int count)
    {
        if (count > 0)
        {
            warnings.Add(new ReportWarning(kind, Count: count));
        }
    }

    private readonly record struct FindingKey(Location Location, int Start, int Length);
}
