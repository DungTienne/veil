using System.Collections.Frozen;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Redaction;
using Veil.Core.Restoration;

namespace Veil.Core.Pipeline;

/// <summary>
/// Writes the clean copies of a batch of scanned files (F06), removes their hidden information (F10) and scans every copy
/// again to check that nothing sensitive is left (F20). The source files are only read; every copy is written to a hidden
/// temporary file next to its final place and moved to its final name when it is complete, so a failed or cancelled export
/// never leaves a partial file. Thread-safe: one instance can serve several exports, but the <see cref="Random"/> passed to
/// the constructor is shared by them, so use one export at a time when it is seeded.
/// </summary>
/// <remarks>
/// <para>
/// An export runs in two steps. First, on one thread and before anything is written, the replacements of all approved
/// findings are built in file order and then in the order of <see cref="FileScanResult.Findings"/>, with one
/// <see cref="PseudonymMap"/> for the whole batch (ADR-007). So the pseudonyms and fake values depend only on the files
/// and on the seed, never on the order of the approved lists, on the number of parallel files or on a file that fails
/// later (a failed file keeps its numbers). The paths of the new files are also chosen in this step, in file order, so two
/// sources with the same name always get the same names. Then the files are written, up to
/// <see cref="ExportOptions.MaxParallelFiles"/> at a time. The replacements of all files are held in memory until the
/// export ends.
/// </para>
/// <para>
/// Expected problems (a changed or missing source, a lock, a damaged file, a destination that cannot be written) are
/// reported per file with a <see cref="FileErrorCode"/> and never stop the others. An unexpected exception while writing a file
/// is logged (type and stack, never the message) and reported as <see cref="FileErrorCode.Corrupted"/>, the same as the batch scan
/// does. Cancelling does not throw: <see cref="ExportAsync"/> returns the result, in which the files that were already moved
/// stay <see cref="FileExportStatus.Exported"/> and every other file is <see cref="FileExportStatus.Cancelled"/>. Log
/// messages carry file names, counts and codes only.
/// </para>
/// </remarks>
public sealed partial class ApplyService
{
    private static readonly FrozenDictionary<FindingKind, int> _noCounts = FrozenDictionary<FindingKind, int>.Empty;

    // Win32 errors: a file that another program has open (sharing and lock violation), and a full disk.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorHandleDiskFull = 39;
    private const int ErrorDiskFull = 112;

    // How often a file is moved again under the next number when its name was taken in the meantime.
    private const int MaxMoveAttempts = 5;

    private readonly Dictionary<DocumentType, IDocumentHandler> _handlers = [];
    private readonly MetadataCleaner _metadataCleaner;
    private readonly ILogger<ApplyService> _logger;
    private readonly Random? _random;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the service.</summary>
    /// <param name="handlers">The handlers by document type; when several handle one type the first is used.</param>
    /// <param name="metadataCleaner">Removes the hidden information of every new file.</param>
    /// <param name="logger">Optional logger; only file names, counts and codes are logged.</param>
    /// <param name="random">Source of randomness for fake values; tests pass a seeded instance. Defaults to a new random one per export.</param>
    /// <param name="timeProvider">Clock for durations and for the birth-year check of the detectors; defaults to the system clock.</param>
    public ApplyService(
        IEnumerable<IDocumentHandler> handlers,
        MetadataCleaner metadataCleaner,
        ILogger<ApplyService>? logger = null,
        Random? random = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(metadataCleaner);

        foreach (IDocumentHandler handler in handlers)
        {
            _handlers.TryAdd(handler.Type, handler);
        }

        _metadataCleaner = metadataCleaner;
        _logger = logger ?? NullLogger<ApplyService>.Instance;
        _random = random;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Writes the clean copies of the files.</summary>
    /// <param name="request">The scanned files with their approved findings, the redaction overrides of single values, and the options.</param>
    /// <param name="progress">Receives a report when a file is queued, starts writing, starts the check, and finishes.</param>
    /// <param name="ct">Cancels the export; this still returns a result (see the remarks of the class).</param>
    /// <returns>One result per item of the request, in the order of the items.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="ExportOptions.MaxParallelFiles"/> or <see cref="ExportOptions.MaxParallelSheets"/> is below 1.
    /// </exception>
    /// <exception cref="ArgumentException">An approved finding is not a finding of the scan result of its file.</exception>
    /// <exception cref="InvalidOperationException">A finding belongs to a rule that is not in the profile of the job.</exception>
    public async Task<ExportResult> ExportAsync(
        ExportRequest request,
        IProgress<ExportProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Job);
        ArgumentNullException.ThrowIfNull(request.Items);
        ArgumentNullException.ThrowIfNull(request.Options);
        ExportOptions options = request.Options;
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelSheets, 1);

        long started = _timeProvider.GetTimestamp();
        var map = new PseudonymMap(_random);
        var resolver = new OutputPathResolver(options.OutputFolder, options.CustomOutputFolder, options.FileNameSuffix);
        FilePlan[] plans = BuildPlans(request, map, resolver);

        // One scanner serves all the checks; it only reads from the map, which is complete by now.
        Scanner? scanner = options.Verify ? new Scanner(request.Job.Profile, _timeProvider) : null;
        using var sheetGate = new SemaphoreSlim(options.MaxParallelSheets);
        var context = new ExportContext(options, resolver, scanner, map, progress, sheetGate);
        for (int i = 0; i < plans.Length; i++)
        {
            progress?.Report(new ExportProgress(i, FileExportPhase.Queued));
        }

        var results = new FileExportResult?[plans.Length];
        try
        {
            var loopOptions = new ParallelOptions { MaxDegreeOfParallelism = options.MaxParallelFiles, CancellationToken = ct };
            await Parallel.ForEachAsync(
                Enumerable.Range(0, plans.Length),
                loopOptions,
                async (index, _) => results[index] = await ExportFileAsync(context, plans[index], ct).ConfigureAwait(false))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Files that were never started are filled in below.
        }

        var files = new FileExportResult[plans.Length];
        for (int i = 0; i < files.Length; i++)
        {
            files[i] = results[i] ?? FinishedNeverStarted(context, plans[i]);
        }

        // Only the files that were written count, so a file that failed does not add values to the totals.
        var distinct = new Dictionary<FindingKind, int>();
        var seen = new HashSet<(FindingKind Kind, string Key)>();
        int totalReplacements = 0;
        for (int i = 0; i < files.Length; i++)
        {
            if (files[i].Status != FileExportStatus.Exported)
            {
                continue;
            }

            totalReplacements += files[i].ReplacementCount;
            foreach ((FindingKind kind, string key) in plans[i].Keys)
            {
                if (seen.Add((kind, key)))
                {
                    distinct[kind] = distinct.GetValueOrDefault(kind) + 1;
                }
            }
        }

        TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
        int exportedCount = files.Count(static file => file.Status == FileExportStatus.Exported);
        int failedCount = files.Count(static file => file.Status == FileExportStatus.Failed);
        int cancelledCount = files.Count(static file => file.Status == FileExportStatus.Cancelled);
        int skippedCount = files.Count(static file => file.Status == FileExportStatus.Skipped);
        LogExportFinished(files.Length, exportedCount, failedCount, cancelledCount, skippedCount, totalReplacements, elapsed.TotalMilliseconds);

        RecoveryKey? recoveryKey = options.EnableRecovery ? BuildRecoveryKey(map, files, plans) : null;
        if (recoveryKey is not null)
        {
            LogRecoveryKeyBuilt(recoveryKey.Id, recoveryKey.Entries.Count);
        }

        return new ExportResult(files, distinct, totalReplacements, elapsed, recoveryKey);
    }

    // The key holds only the pseudonyms that were written into files that were exported: the numbers of a failed or cancelled
    // file are used up (so they stay unique) but nothing restorable was made with them. The original of a pseudonym is the
    // first-seen spelling of its value, which may come from any file of the batch.
    private RecoveryKey? BuildRecoveryKey(PseudonymMap map, FileExportResult[] files, FilePlan[] plans)
    {
        var entries = new Dictionary<string, RecoveryEntry>(StringComparer.Ordinal);
        var sourceNames = new List<string>();
        for (int i = 0; i < files.Length; i++)
        {
            if (files[i].Status != FileExportStatus.Exported || plans[i].Pseudonyms.Count == 0)
            {
                continue;
            }

            string name = Path.GetFileName(plans[i].Item.File.Path);
            if (!sourceNames.Contains(name, StringComparer.Ordinal))
            {
                sourceNames.Add(name);
            }

            foreach (string pseudonym in plans[i].Pseudonyms)
            {
                if (map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry))
                {
                    entries.TryAdd(pseudonym, entry);
                }
            }
        }

        return entries.Count == 0 ? null : new RecoveryKey(Guid.NewGuid(), _timeProvider.GetUtcNow(), sourceNames, entries);
    }

    // Step one: on the calling thread, in file order, builds every edit with the one map and chooses every output path.
    private static FilePlan[] BuildPlans(ExportRequest request, PseudonymMap map, OutputPathResolver resolver)
    {
        // A restorable export replaces every value with a pseudonym, and remembers which pseudonyms each file got.
        bool recovery = request.Options.EnableRecovery;
        var planner = new ReplacementPlanner(request.Job.Profile, map, request.Overrides, forcePseudonyms: recovery);
        bool verify = request.Options.Verify;
        var plans = new FilePlan[request.Items.Count];
        for (int index = 0; index < plans.Length; index++)
        {
            FileExportItem item = request.Items[index];
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(item.File);
            ArgumentNullException.ThrowIfNull(item.Approved);
            FileScanResult file = item.File;

            // A file whose scan did not finish has nothing to export.
            if (!ReplacementPlanner.IsExportable(file))
            {
                plans[index] = new FilePlan(index, item, exportable: false);
                continue;
            }

            // A finding is identified by where it is (the same as it is for the review screen), so a copy of it matches.
            HashSet<FindingKey> approved = FindingKey.SetOf(item.Approved);

            var plan = new FilePlan(index, item, exportable: true);
            int matched = 0;
            foreach (Finding finding in file.Findings)
            {
                var key = (finding.Kind, ValueKey.For(finding.Kind, finding.Value));
                if (approved.Contains(FindingKey.Of(finding)))
                {
                    matched++;
                    TextEdit edit = planner.Build(finding);
                    plan.Edits.Add(edit);
                    if (recovery)
                    {
                        plan.Pseudonyms.Add(edit.Replacement);
                    }

                    plan.Counts[finding.Kind] = plan.Counts.GetValueOrDefault(finding.Kind) + 1;
                    plan.Keys.Add(key);
                }
                else if (verify)
                {
                    plan.SkippedKeys.Add(key);
                }
            }

            if (matched != approved.Count)
            {
                throw new ArgumentException(
                    $"An approved finding of item {index} is not a finding of the scan result of '{Path.GetFileName(file.Path)}'.",
                    nameof(request));
            }

            plan.SkippedCount = file.Findings.Count - matched;
            if (resolver.TryReserve(file.Path, out string? outputPath, out FileErrorCode? error))
            {
                plan.OutputPath = outputPath;
            }
            else
            {
                plan.OutputError = error;
            }

            plans[index] = plan;
        }

        return plans;
    }

    private async Task<FileExportResult> ExportFileAsync(ExportContext context, FilePlan plan, CancellationToken ct)
    {
        FileExportResult result = await WriteFileAsync(context, plan, ct).ConfigureAwait(false);
        context.Progress?.Report(new ExportProgress(plan.Index, FileExportPhase.Done, result));
        return result;
    }

    private static FileExportResult FinishedNeverStarted(ExportContext context, FilePlan plan)
    {
        FileScanResult file = plan.Item.File;
        FileExportResult result = plan.Exportable
            ? NotExported(file, FileExportStatus.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero)
            : NotExported(file, FileExportStatus.Skipped, file.Error ?? FileErrorCode.UnsupportedFormat, TimeSpan.Zero);
        context.Progress?.Report(new ExportProgress(plan.Index, FileExportPhase.Done, result));
        return result;
    }

    // Writes one file: temporary file, edits, hidden information, check, move. Whatever happens, no temporary file stays.
    private async Task<FileExportResult> WriteFileAsync(ExportContext context, FilePlan plan, CancellationToken ct)
    {
        long started = _timeProvider.GetTimestamp();
        FileScanResult file = plan.Item.File;
        string fileName = Path.GetFileName(file.Path);

        if (!plan.Exportable)
        {
            FileErrorCode scanError = file.Error ?? FileErrorCode.UnsupportedFormat;
            LogFileSkipped(fileName, scanError);
            return NotExported(file, FileExportStatus.Skipped, scanError, _timeProvider.GetElapsedTime(started));
        }

        if (ct.IsCancellationRequested)
        {
            return NotExported(file, FileExportStatus.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero);
        }

        if (plan.OutputError is { } outputError)
        {
            LogFileFailed(fileName, outputError);
            return NotExported(file, FileExportStatus.Failed, outputError, _timeProvider.GetElapsedTime(started));
        }

        context.Progress?.Report(new ExportProgress(plan.Index, FileExportPhase.Writing));
        string? tempPath = null;
        bool moved = false;
        try
        {
            FileErrorCode? problem = CheckSource(file);
            if (problem is null && !_handlers.TryGetValue(file.Source!.Type, out _))
            {
                problem = FileErrorCode.UnsupportedFormat;
            }

            IDocumentHandler? verifyHandler = null;
            string outputPath = plan.OutputPath!;
            if (problem is null && context.Scanner is not null
                && !(DocumentSource.TryGetType(outputPath, out DocumentType outputType) && _handlers.TryGetValue(outputType, out verifyHandler)))
            {
                problem = FileErrorCode.UnsupportedFormat;
            }

            if (problem is { } code)
            {
                LogFileFailed(fileName, code);
                return NotExported(file, FileExportStatus.Failed, code, _timeProvider.GetElapsedTime(started));
            }

            DocumentSource source = file.Source!;
            IDocumentHandler handler = _handlers[source.Type];

            // Same extension as the final name so that the check can read the file by its type; ~veil- marks it as ours.
            tempPath = Path.Combine(Path.GetDirectoryName(outputPath)!, $"~veil-{Guid.NewGuid():N}{Path.GetExtension(outputPath)}");
            FileStream? stream = TryCreateTemp(tempPath);
            if (stream is null)
            {
                LogFileFailed(fileName, FileErrorCode.OutputNotWritable);
                return NotExported(file, FileExportStatus.Failed, FileErrorCode.OutputNotWritable, _timeProvider.GetElapsedTime(started));
            }

            ApplyDetail detail;
            MetadataReport metadata;
            await using (stream.ConfigureAwait(false))
            {
                // A workbook gets the rules of its sheets while it is written, so the cleaner does not write every sheet again.
                MetadataOptions metadataOptions = context.Options.Metadata;
                XlsxSheetCleanup? cleanup = metadataOptions.Enabled && source.Type is DocumentType.Xlsx or DocumentType.Xls
                    ? new XlsxSheetCleanup(RemovePrinterLinks: true, Unhide: metadataOptions.UnhideSheets)
                    : null;
                detail = await ApplyAsync(handler, source, stream, plan.Edits, cleanup, ct).ConfigureAwait(false);
                int? shownByWriter = cleanup is null ? null : detail.Xlsx?.ShownRowsAndColumns ?? detail.Xls?.ShownRowsAndColumns;
                metadata = await _metadataCleaner.CleanAsync(stream, source.Type, metadataOptions, shownByWriter, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }

            Verification verification = Verification.NotRun;
            if (context.Scanner is not null && verifyHandler is not null)
            {
                context.Progress?.Report(new ExportProgress(plan.Index, FileExportPhase.Verifying));
                verification = await VerifyAsync(context, verifyHandler, tempPath, plan.SkippedKeys, ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            string? finalPath = MoveIntoPlace(context, file.Path, tempPath, outputPath);
            if (finalPath is null)
            {
                LogFileFailed(fileName, FileErrorCode.OutputNotWritable);
                return NotExported(file, FileExportStatus.Failed, FileErrorCode.OutputNotWritable, _timeProvider.GetElapsedTime(started));
            }

            moved = true;
            long? size = FinishOutput(finalPath);
            if (verification.Remaining.Count > 0)
            {
                verification = verification with { Remaining = [.. verification.Remaining.Select(finding => Relocate(finding, finalPath))] };
            }

            TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
            var result = new FileExportResult(
                file.Path,
                finalPath,
                source.Type,
                FileExportStatus.Exported,
                Error: null,
                plan.Counts,
                plan.Edits.Count,
                plan.SkippedCount,
                verification,
                metadata,
                detail.Docx,
                detail.Xlsx,
                detail.Xls?.Lost,
                size,
                elapsed);
            string outputName = Path.GetFileName(finalPath);
            LogFileExported(
                fileName,
                outputName,
                result.ReplacementCount,
                result.SkippedCount,
                verification.Status,
                verification.Remaining.Count,
                verification.SkippedFound,
                elapsed.TotalMilliseconds);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogFileCancelled(fileName);
            return NotExported(file, FileExportStatus.Cancelled, FileErrorCode.Cancelled, _timeProvider.GetElapsedTime(started));
        }
        catch (DocumentReadException ex)
        {
            LogFileFailed(fileName, ex.Code);
            return NotExported(file, FileExportStatus.Failed, ex.Code, _timeProvider.GetElapsedTime(started));
        }
        catch (Exception ex) when (TryMapIoError(ex, out FileErrorCode code))
        {
            LogFileFailed(fileName, code);
            return NotExported(file, FileExportStatus.Failed, code, _timeProvider.GetElapsedTime(started));
        }
        catch (Exception ex)
        {
            // The exception is passed on for its stack trace; the message may echo document content, so the sinks of the
            // app write the type and the stack only (SafeExceptionEnricher) and this message names the type, not the text.
            LogFileUnexpected(ex, fileName, ex.GetType().FullName);
            return NotExported(file, FileExportStatus.Failed, FileErrorCode.Corrupted, _timeProvider.GetElapsedTime(started));
        }
        finally
        {
            if (!moved && tempPath is not null)
            {
                TryDelete(tempPath);
            }
        }
    }

    // The source must still be the file that was scanned: same write time and size.
    private static FileErrorCode? CheckSource(FileScanResult file)
    {
        FileStamp current = FileStamp.Read(file.Path);
        return file.Stamp is not null && file.Stamp == current ? null : FileErrorCode.SourceChanged;
    }

    // Creates the hidden temporary file; null when the folder or the file cannot be created.
    private static FileStream? TryCreateTemp(string tempPath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);
            var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            try
            {
                File.SetAttributes(tempPath, FileAttributes.Hidden);
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // The handler of the source type writes the edits; the handlers that have a report give it back.
    private static async Task<ApplyDetail> ApplyAsync(
        IDocumentHandler handler, DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, CancellationToken ct)
    {
        switch (handler)
        {
            case DocxHandler docx:
                return new ApplyDetail(await docx.ApplyWithReportAsync(source, output, edits, ct).ConfigureAwait(false), null, null);
            case XlsxHandler xlsx:
                return new ApplyDetail(null, await xlsx.ApplyWithReportAsync(source, output, edits, cleanup, ct).ConfigureAwait(false), null);
            case XlsHandler xls:
                return new ApplyDetail(null, null, await xls.ApplyWithReportAsync(source, output, edits, cleanup, ct).ConfigureAwait(false));
            default:
                await handler.ApplyAsync(source, output, edits, ct).ConfigureAwait(false);
                return default;
        }
    }

    // F20: scans the temporary file with the same profile. Values the user kept are counted apart from the real leftovers.
    private static async Task<Verification> VerifyAsync(
        ExportContext context,
        IDocumentHandler handler,
        string tempPath,
        HashSet<(FindingKind Kind, string Key)> skippedKeys,
        CancellationToken ct)
    {
        DocumentSource copy = DocumentSource.FromFile(tempPath);
        var checkedSheets = new SheetCheck(skippedKeys);
        if (handler is XlsxHandler xlsx)
        {
            await CheckWorkbookAsync(context, xlsx, copy, checkedSheets, ct).ConfigureAwait(false);
        }
        else
        {
            await CheckSegmentsAsync(context, handler.ExtractAsync(copy, ct), checkedSheets, ct).ConfigureAwait(false);
        }

        List<Finding> remaining = checkedSheets.Remaining;
        return new Verification(remaining.Count == 0 ? VerificationStatus.Clean : VerificationStatus.Remaining, remaining, checkedSheets.SkippedFound);
    }

    // A workbook is checked one sheet per task. The tasks share the export-wide limit; each keeps its own result, and the
    // results are put together in sheet order, so the outcome is the same as one pass over the whole workbook. ExtractAsync
    // of the handler is exactly the sheets one after another, so the sheets cover everything it reads.
    private static async Task CheckWorkbookAsync(
        ExportContext context, XlsxHandler handler, DocumentSource copy, SheetCheck total, CancellationToken ct)
    {
        // The shared strings of the copy are loaded once here, not once per sheet.
        XlsxSheetReader reader = handler.CreateSheetReader(copy);
        int sheetCount = reader.SheetCount;

        // A failing sheet cancels its siblings so the check stops early; the cause is rethrown below.
        using var checkCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sheets = new SheetCheck[sheetCount];
        var tasks = new Task[sheetCount];
        for (int sheet = 0; sheet < tasks.Length; sheet++)
        {
            var check = new SheetCheck(total.SkippedKeys);
            sheets[sheet] = check;
            int sheetIndex = sheet;
            tasks[sheet] = Task.Run(() => CheckSheetAsync(context, reader, sheetIndex, check, checkCts), CancellationToken.None);
        }

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception)
        {
            ct.ThrowIfCancellationRequested();
            Task? faulted = Array.Find(tasks, static task => task.IsFaulted);
            if (faulted?.Exception?.InnerException is { } cause)
            {
                ExceptionDispatchInfo.Capture(cause).Throw();
            }

            throw;
        }

        foreach (SheetCheck check in sheets)
        {
            total.Remaining.AddRange(check.Remaining);
            total.SkippedFound += check.SkippedFound;
        }
    }

    private static async Task CheckSheetAsync(
        ExportContext context, XlsxSheetReader reader, int sheetIndex, SheetCheck check, CancellationTokenSource checkCts)
    {
        CancellationToken token = checkCts.Token;
        try
        {
            await context.SheetGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await CheckSegmentsAsync(context, reader.ExtractSheetAsync(sheetIndex, token), check, token).ConfigureAwait(false);
            }
            finally
            {
                context.SheetGate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await checkCts.CancelAsync().ConfigureAwait(false);
            throw;
        }
    }

    // Scans the segments and sorts the findings into the leftovers and the values the user kept.
    private static async Task CheckSegmentsAsync(
        ExportContext context, IAsyncEnumerable<TextSegment> segments, SheetCheck check, CancellationToken ct)
    {
        Scanner scanner = context.Scanner!;
        Func<string, bool> isGenerated = context.Map.IsGenerated;
        await foreach (TextSegment segment in segments.ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            foreach (Finding finding in scanner.Scan(segment, isGenerated).Findings)
            {
                if (check.SkippedKeys.Contains((finding.Kind, ValueKey.For(finding.Kind, finding.Value))))
                {
                    check.SkippedFound++;
                }
                else
                {
                    check.Remaining.Add(finding);
                }
            }
        }
    }

    // Moves the temporary file to its name without ever replacing a file. When the name was taken in the meantime, the next
    // free number is used. Returns the final path, or null when the file cannot be moved.
    private static string? MoveIntoPlace(ExportContext context, string sourcePath, string tempPath, string outputPath)
    {
        string finalPath = outputPath;
        for (int attempt = 1; attempt <= MaxMoveAttempts; attempt++)
        {
            try
            {
                File.Move(tempPath, finalPath, overwrite: false);
                return finalPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!File.Exists(finalPath) || !context.Resolver.TryReserve(sourcePath, out string? next, out _))
                {
                    return null;
                }

                finalPath = next;
            }
        }

        return null;
    }

    // The new file is complete: it is shown again (the temporary file was hidden) and measured. Neither is critical.
    private static long? FinishOutput(string path)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(path) & ~FileAttributes.Hidden;
            File.SetAttributes(path, attributes == 0 ? FileAttributes.Normal : attributes);
            return new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The check read the temporary file; its findings are shown with the place of the final file.
    private static Finding Relocate(Finding finding, string finalPath) =>
        finding with { Location = finding.Location with { DocumentId = finalPath } };

    private static FileExportResult NotExported(FileScanResult file, FileExportStatus status, FileErrorCode error, TimeSpan duration) =>
        new(file.Path, null, file.Source?.Type, status, error, _noCounts, 0, 0, Verification.NotRun, null, null, null, null, null, duration);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the failure that got us here is the one worth reporting.
        }
    }

    // Maps the exceptions that mean an expected problem with the files. A full disk is a problem of the destination; a lock
    // or a refused access while reading or writing is reported as Locked, as the scan does.
    private static bool TryMapIoError(Exception exception, out FileErrorCode code)
    {
        switch (exception)
        {
            case FileNotFoundException or DirectoryNotFoundException:
                code = FileErrorCode.NotFound;
                return true;
            case UnauthorizedAccessException:
                code = FileErrorCode.Locked;
                return true;
            case IOException io when (io.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation:
                code = FileErrorCode.Locked;
                return true;
            case IOException io when (io.HResult & 0xFFFF) is ErrorDiskFull or ErrorHandleDiskFull:
                code = FileErrorCode.OutputNotWritable;
                return true;
            default:
                code = default;
                return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Exported {FileName} as {OutputName}: {ReplacementCount} replacements, {SkippedCount} skipped, check {VerificationStatus} ({RemainingCount} remaining, {SkippedFoundCount} kept values found), {ElapsedMs:F0} ms")]
    private partial void LogFileExported(
        string fileName,
        string outputName,
        int replacementCount,
        int skippedCount,
        VerificationStatus verificationStatus,
        int remainingCount,
        int skippedFoundCount,
        double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File {FileName} cannot be exported ({Error})")]
    private partial void LogFileFailed(string fileName, FileErrorCode error);

    [LoggerMessage(Level = LogLevel.Information, Message = "File {FileName} was not exported because its scan did not finish ({Error})")]
    private partial void LogFileSkipped(string fileName, FileErrorCode error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Export of {FileName} was cancelled")]
    private partial void LogFileCancelled(string fileName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected {ExceptionType} while exporting {FileName}")]
    private partial void LogFileUnexpected(Exception exception, string fileName, string? exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Export finished: {FileCount} files, {ExportedCount} exported, {FailedCount} failed, {CancelledCount} cancelled, {SkippedCount} skipped, {ReplacementCount} replacements, {ElapsedMs:F0} ms")]
    private partial void LogExportFinished(
        int fileCount, int exportedCount, int failedCount, int cancelledCount, int skippedCount, int replacementCount, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Built recovery key {KeyId} with {CodeCount} codes")]
    private partial void LogRecoveryKeyBuilt(Guid keyId, int codeCount);

    private sealed record ExportContext(
        ExportOptions Options,
        OutputPathResolver Resolver,
        Scanner? Scanner,
        PseudonymMap Map,
        IProgress<ExportProgress>? Progress,
        SemaphoreSlim SheetGate);

    // What the check found in one sheet (or in a whole file); one task writes it, the SkippedKeys set is only read.
    private sealed class SheetCheck(HashSet<(FindingKind Kind, string Key)> skippedKeys)
    {
        public HashSet<(FindingKind Kind, string Key)> SkippedKeys { get; } = skippedKeys;

        public List<Finding> Remaining { get; } = [];

        public int SkippedFound { get; set; }
    }

    private readonly record struct ApplyDetail(DocxApplyReport? Docx, XlsxApplyReport? Xlsx, XlsApplyReport? Xls);

    // What step one decided for a file. Written on one thread before the files run, read afterwards.
    private sealed class FilePlan(int index, FileExportItem item, bool exportable)
    {
        public int Index { get; } = index;

        public FileExportItem Item { get; } = item;

        public bool Exportable { get; } = exportable;

        public List<TextEdit> Edits { get; } = [];

        public Dictionary<FindingKind, int> Counts { get; } = [];

        // Kind and normalized value of the replaced findings, for the count of distinct values; kept in memory only.
        public HashSet<(FindingKind Kind, string Key)> Keys { get; } = [];

        // Kind and normalized value of the findings the user kept, to tell them apart in the check.
        public HashSet<(FindingKind Kind, string Key)> SkippedKeys { get; } = [];

        // The pseudonyms written into this file; filled only when the export is restorable.
        public HashSet<string> Pseudonyms { get; } = new(StringComparer.Ordinal);

        public int SkippedCount { get; set; }

        public string? OutputPath { get; set; }

        public FileErrorCode? OutputError { get; set; }
    }
}
