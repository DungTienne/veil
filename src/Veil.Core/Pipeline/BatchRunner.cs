using System.Collections.Frozen;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// Scans a batch of files (docx, xlsx, xls) with one profile (F09): files run in parallel, the sheets of a workbook run in
/// parallel, progress is reported, and the batch can be paused and cancelled. Nothing is written; the source files are
/// only read. Thread-safe: one instance can serve several scans.
/// </summary>
/// <remarks>
/// <para>
/// One <see cref="Scanner"/> serves a whole scan. Files are scanned up to <see cref="BatchOptions.MaxParallelFiles"/> at a
/// time, and the sheets of all workbooks share one limit of <see cref="BatchOptions.MaxParallelSheets"/> scans. The
/// findings of a file are put together by sheet index and then in the order the handler read the text, so the result does
/// not depend on how many threads ran.
/// </para>
/// <para>
/// Expected problems (a password, a lock, a damaged or missing file, an unsupported type) are reported per file with a
/// <see cref="FileErrorCode"/> and never stop the others. Cancelling does not throw: <see cref="ScanAsync"/> returns the
/// job, in which finished files keep their results and every other file is <see cref="FileScanState.Cancelled"/> with
/// <see cref="FileErrorCode.Cancelled"/> and no findings. Log messages carry file names, counts and codes only.
/// </para>
/// </remarks>
public sealed partial class BatchRunner
{
    private static readonly FrozenDictionary<FindingKind, int> _noCounts = FrozenDictionary<FindingKind, int>.Empty;

    // Win32 errors for a file that another program has open: sharing violation and lock violation.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    private readonly Dictionary<DocumentType, IDocumentHandler> _handlers = [];
    private readonly ILogger<BatchRunner> _logger;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a runner.</summary>
    /// <param name="handlers">The handlers by document type; when several handle one type the first is used.</param>
    /// <param name="logger">Optional logger; only file names, counts and codes are logged.</param>
    /// <param name="timeProvider">Clock for durations and for the birth-year check of the detectors; defaults to the system clock.</param>
    public BatchRunner(IEnumerable<IDocumentHandler> handlers, ILogger<BatchRunner>? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        foreach (IDocumentHandler handler in handlers)
        {
            _handlers.TryAdd(handler.Type, handler);
        }

        _logger = logger ?? NullLogger<BatchRunner>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Scans the files with the profile.</summary>
    /// <param name="paths">The files to scan.</param>
    /// <param name="profile">The rules and allowlist to apply.</param>
    /// <param name="options">How many files and sheets are scanned at once.</param>
    /// <param name="progress">Receives a report when a file is queued, starts, finishes a sheet, and reaches its final state.</param>
    /// <param name="pause">While paused, scanning waits between segments; resume to go on.</param>
    /// <param name="skip">
    /// Optional. Asked with the index of a file (its position in <paramref name="paths"/>) when that file's turn comes; when
    /// it returns true the file is not opened and finishes as <see cref="FileScanState.Cancelled"/> with
    /// <see cref="FileErrorCode.Cancelled"/>, so a file that is still waiting can be dropped from a running scan. It may be
    /// called from any thread, so it must be thread-safe.
    /// </param>
    /// <param name="ct">Cancels the scan; this still returns a job (see the remarks of the class).</param>
    /// <returns>One result per path, in the order of <paramref name="paths"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A parallel limit in <paramref name="options"/> is below 1.</exception>
    public async Task<ScanJob> ScanAsync(
        IReadOnlyList<string> paths,
        Profile profile,
        BatchOptions options,
        IProgress<ScanProgress>? progress = null,
        PauseGate? pause = null,
        Func<int, bool>? skip = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelSheets, 1);

        long started = _timeProvider.GetTimestamp();
        var scanner = new Scanner(profile, _timeProvider);
        bool trackHeaders = profile.Rules.Any(static rule => rule.Enabled && rule is ColumnRule or RowConditionRule);
        using var sheetGate = new SemaphoreSlim(options.MaxParallelSheets);
        var context = new JobContext(scanner, trackHeaders, sheetGate, progress, pause, skip);

        var entries = new FileEntry[paths.Count];
        for (int i = 0; i < entries.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(paths[i]);
            entries[i] = Prepare(paths[i]);
            progress?.Report(new ScanProgress(i, FileScanState.Queued, 0, 0, null, 0));
        }

        var results = new FileScanResult?[entries.Length];
        try
        {
            var loopOptions = new ParallelOptions { MaxDegreeOfParallelism = options.MaxParallelFiles, CancellationToken = ct };
            await Parallel.ForEachAsync(
                Enumerable.Range(0, entries.Length),
                loopOptions,
                async (index, _) => results[index] = await ScanFileAsync(context, index, entries[index], ct).ConfigureAwait(false))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Files that were never started are filled in below.
        }

        var files = new FileScanResult[entries.Length];
        for (int i = 0; i < files.Length; i++)
        {
            if (results[i] is { } result)
            {
                files[i] = result;
                continue;
            }

            files[i] = Finished(context, i, Failure(entries[i], null, FileScanState.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero), 0);
        }

        TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
        var job = new ScanJob(profile, files, scanner.InvalidRules, scanner.TimedOutRuleIds, elapsed);
        int scannedCount = files.Count(static file => file.Status == FileScanState.Scanned);
        int failedCount = files.Count(static file => file.Status == FileScanState.Failed);
        int cancelledCount = files.Count(static file => file.Status == FileScanState.Cancelled);
        LogJobFinished(files.Length, scannedCount, failedCount, cancelledCount, elapsed.TotalMilliseconds);
        return job;
    }

    private static FileEntry Prepare(string path)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that cannot even be made absolute cannot name an existing file.
            return new FileEntry(path, null, FileErrorCode.NotFound);
        }

        return DocumentSource.TryGetType(fullPath, out _)
            ? new FileEntry(fullPath, DocumentSource.FromFile(fullPath), null)
            : new FileEntry(fullPath, null, FileErrorCode.UnsupportedFormat);
    }

    private async Task<FileScanResult> ScanFileAsync(JobContext context, int index, FileEntry entry, CancellationToken ct)
    {
        long started = _timeProvider.GetTimestamp();
        string fileName = Path.GetFileName(entry.Path);
        FileStamp? stamp = null;

        if (entry.Problem is not null || entry.Source is null)
        {
            FileErrorCode code = entry.Problem ?? FileErrorCode.UnsupportedFormat;
            LogFileFailed(fileName, code);
            return Finished(context, index, Failure(entry, null, FileScanState.Failed, code, _timeProvider.GetElapsedTime(started)), 0);
        }

        if (ct.IsCancellationRequested)
        {
            return Finished(context, index, Failure(entry, null, FileScanState.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero), 0);
        }

        // A file the caller dropped while it was waiting is never opened.
        if (context.Skip?.Invoke(index) == true)
        {
            return Finished(context, index, Failure(entry, null, FileScanState.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero), 0);
        }

        DocumentSource source = entry.Source;
        context.Progress?.Report(new ScanProgress(index, FileScanState.Scanning, 0, 0, null, 0));
        try
        {
            stamp = FileStamp.Read(entry.Path);
            if (!_handlers.TryGetValue(source.Type, out IDocumentHandler? handler))
            {
                LogFileFailed(fileName, FileErrorCode.UnsupportedFormat);
                return Finished(context, index, Failure(entry, stamp, FileScanState.Failed, FileErrorCode.UnsupportedFormat, _timeProvider.GetElapsedTime(started)), 0);
            }

            LogFileStarted(fileName, source.Type);
            FileContent content = handler is XlsxHandler xlsx
                ? await ScanWorkbookAsync(context, index, xlsx, source, ct).ConfigureAwait(false)
                : await ScanSequentialAsync(context, handler, source, ct).ConfigureAwait(false);

            TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
            var result = new FileScanResult(
                entry.Path,
                source,
                stamp,
                FileScanState.Scanned,
                Error: null,
                content.Findings,
                content.AllowedCount,
                content.Sheets,
                content.SheetsWithoutHeader,
                content.XlsLost,
                CountByKind(content.Findings),
                elapsed);
            LogFileScanned(fileName, result.Sheets.Count, result.Findings.Count, result.AllowedCount, elapsed.TotalMilliseconds);
            return Finished(context, index, result, result.Sheets.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogFileCancelled(fileName);
            return Finished(context, index, Failure(entry, stamp, FileScanState.Cancelled, FileErrorCode.Cancelled, _timeProvider.GetElapsedTime(started)), 0);
        }
        catch (DocumentReadException ex)
        {
            LogFileFailed(fileName, ex.Code);
            return Finished(context, index, Failure(entry, stamp, FileScanState.Failed, ex.Code, _timeProvider.GetElapsedTime(started)), 0);
        }
        catch (Exception ex) when (TryMapIoError(ex, out FileErrorCode code))
        {
            LogFileFailed(fileName, code);
            return Finished(context, index, Failure(entry, stamp, FileScanState.Failed, code, _timeProvider.GetElapsedTime(started)), 0);
        }
        catch (Exception ex)
        {
            // The exception is passed on for its stack trace; the message may echo document content, so the sinks of the
            // app write the type and the stack only (SafeExceptionEnricher) and this message names the type, not the text.
            LogFileUnexpected(ex, fileName, ex.GetType().FullName);
            return Finished(context, index, Failure(entry, stamp, FileScanState.Failed, FileErrorCode.Corrupted, _timeProvider.GetElapsedTime(started)), 0);
        }
    }

    // Reports the final state of a file and hands the result back.
    private static FileScanResult Finished(JobContext context, int index, FileScanResult result, int sheets)
    {
        context.Progress?.Report(new ScanProgress(index, result.Status, sheets, sheets, null, result.Findings.Count, result));
        return result;
    }

    private static FileScanResult Failure(FileEntry entry, FileStamp? stamp, FileScanState status, FileErrorCode code, TimeSpan duration) =>
        new(entry.Path, entry.Source, stamp, status, code, [], 0, [], [], null, _noCounts, duration);

    private static Dictionary<FindingKind, int> CountByKind(List<Finding> findings)
    {
        var counts = new Dictionary<FindingKind, int>();
        foreach (Finding finding in findings)
        {
            counts[finding.Kind] = counts.GetValueOrDefault(finding.Kind) + 1;
        }

        return counts;
    }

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
            default:
                code = default;
                return false;
        }
    }

    // A workbook is read one sheet per task; the tasks share the job-wide limit and are put together by sheet index.
    private static async Task<FileContent> ScanWorkbookAsync(
        JobContext context, int index, XlsxHandler handler, DocumentSource source, CancellationToken ct)
    {
        IReadOnlyList<string> names = handler.GetSheetNames(source);
        context.Progress?.Report(new ScanProgress(index, FileScanState.Scanning, 0, names.Count, null, 0));

        // A failing sheet cancels its siblings so the file stops early; the cause is rethrown below.
        using var fileCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var progress = new SheetProgress();
        var collectors = new SegmentCollector[names.Count];
        var tasks = new Task[names.Count];
        for (int sheet = 0; sheet < tasks.Length; sheet++)
        {
            var collector = new SegmentCollector(context.Scanner, context.TrackHeaders);
            collectors[sheet] = collector;
            int sheetIndex = sheet;
            tasks[sheet] = Task.Run(
                () => ScanSheetAsync(context, index, handler, source, sheetIndex, names[sheetIndex], names.Count, collector, progress, fileCts),
                CancellationToken.None);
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

        var findings = new List<Finding>(collectors.Sum(static collector => collector.Findings.Count));
        int allowed = 0;
        List<string> withoutHeader = [];
        for (int sheet = 0; sheet < collectors.Length; sheet++)
        {
            SegmentCollector collector = collectors[sheet];
            findings.AddRange(collector.Findings);
            allowed += collector.AllowedCount;
            if (context.TrackHeaders && collector.HasCellWithoutHeader(sheet))
            {
                withoutHeader.Add(names[sheet]);
            }
        }

        return new FileContent(findings, allowed, names, withoutHeader, null);
    }

    private static async Task ScanSheetAsync(
        JobContext context,
        int fileIndex,
        XlsxHandler handler,
        DocumentSource source,
        int sheetIndex,
        string sheetName,
        int sheetCount,
        SegmentCollector collector,
        SheetProgress progress,
        CancellationTokenSource fileCts)
    {
        CancellationToken token = fileCts.Token;
        try
        {
            await context.SheetGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await CollectAsync(handler.ExtractSheetAsync(source, sheetIndex, token), collector, context.Pause, token).ConfigureAwait(false);
            }
            finally
            {
                context.SheetGate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await fileCts.CancelAsync().ConfigureAwait(false);
            throw;
        }

        int done = Interlocked.Increment(ref progress.SheetsDone);
        int found = Interlocked.Add(ref progress.Findings, collector.Findings.Count);
        context.Progress?.Report(new ScanProgress(fileIndex, FileScanState.Scanning, done, sheetCount, sheetName, found));
    }

    // docx and xls (and any other handler): one pass over the segments on the calling task.
    private static async Task<FileContent> ScanSequentialAsync(
        JobContext context, IDocumentHandler handler, DocumentSource source, CancellationToken ct)
    {
        var collector = new SegmentCollector(context.Scanner, context.TrackHeaders);
        await CollectAsync(handler.ExtractAsync(source, ct), collector, context.Pause, ct).ConfigureAwait(false);

        // The lost content is looked at after a successful read, so a file that fails does not pay for it.
        XlsLostContent? lost = handler is XlsHandler xls
            ? await xls.InspectAsync(source, ct).ConfigureAwait(false)
            : null;

        IReadOnlyList<string> sheets = collector.SheetNames();
        IReadOnlyList<string> withoutHeader = context.TrackHeaders ? collector.NamesWithoutHeader() : [];
        return new FileContent(collector.Findings, collector.AllowedCount, sheets, withoutHeader, lost);
    }

    private static async Task CollectAsync(
        IAsyncEnumerable<TextSegment> segments, SegmentCollector collector, PauseGate? pause, CancellationToken ct)
    {
        await foreach (TextSegment segment in segments.ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            if (pause is not null)
            {
                await pause.WaitAsync(ct).ConfigureAwait(false);
            }

            collector.Add(segment);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scanning {FileName} ({Type})")]
    private partial void LogFileStarted(string fileName, DocumentType type);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scanned {FileName}: {SheetCount} sheets, {FindingCount} findings, {AllowedCount} allowed, {ElapsedMs:F0} ms")]
    private partial void LogFileScanned(string fileName, int sheetCount, int findingCount, int allowedCount, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File {FileName} cannot be scanned ({Error})")]
    private partial void LogFileFailed(string fileName, FileErrorCode error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan of {FileName} was cancelled")]
    private partial void LogFileCancelled(string fileName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected {ExceptionType} while scanning {FileName}")]
    private partial void LogFileUnexpected(Exception exception, string fileName, string? exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan finished: {FileCount} files, {ScannedCount} scanned, {FailedCount} failed, {CancelledCount} cancelled, {ElapsedMs:F0} ms")]
    private partial void LogJobFinished(int fileCount, int scannedCount, int failedCount, int cancelledCount, double elapsedMs);

    private sealed record JobContext(
        Scanner Scanner,
        bool TrackHeaders,
        SemaphoreSlim SheetGate,
        IProgress<ScanProgress>? Progress,
        PauseGate? Pause,
        Func<int, bool>? Skip);

    private readonly record struct FileEntry(string Path, DocumentSource? Source, FileErrorCode? Problem);

    private sealed record FileContent(
        List<Finding> Findings,
        int AllowedCount,
        IReadOnlyList<string> Sheets,
        IReadOnlyList<string> SheetsWithoutHeader,
        XlsLostContent? XlsLost);

    // Counters of one workbook, updated by the sheet tasks.
    private sealed class SheetProgress
    {
        public int SheetsDone;
        public int Findings;
    }

    // Scans the segments of one sheet (or of a whole file) and keeps what the file result needs. One thread at a time.
    private sealed class SegmentCollector(Scanner scanner, bool trackHeaders)
    {
        private readonly SortedDictionary<int, SheetTrace> _sheets = [];
        private SheetTrace? _lastSheet;

        public List<Finding> Findings { get; } = [];

        public int AllowedCount { get; private set; }

        public void Add(TextSegment segment)
        {
            SegmentScan scan = scanner.Scan(segment);
            if (scan.Findings.Count > 0)
            {
                Findings.AddRange(scan.Findings);
            }

            AllowedCount += scan.Allowed.Count;

            if (segment.Location is not XlsxLocation location)
            {
                return;
            }

            // Segments of a sheet come together, so the last sheet is remembered to skip the lookup.
            if (_lastSheet is null || _lastSheet.Index != location.SheetIndex)
            {
                if (!_sheets.TryGetValue(location.SheetIndex, out _lastSheet))
                {
                    _lastSheet = new SheetTrace(location.SheetIndex, location.SheetName);
                    _sheets.Add(location.SheetIndex, _lastSheet);
                }
            }

            if (trackHeaders && location.Part == XlsxPart.Cell)
            {
                _lastSheet.HasCell = true;
                _lastSheet.HasContext |= segment.Context is not null;
            }
        }

        // Names of the sheets that had at least one segment, in sheet order (used when the handler gives no sheet list).
        public IReadOnlyList<string> SheetNames() => [.. _sheets.Values.Select(static sheet => sheet.Name)];

        public IReadOnlyList<string> NamesWithoutHeader() =>
            [.. _sheets.Values.Where(static sheet => sheet.HasCell && !sheet.HasContext).Select(static sheet => sheet.Name)];

        public bool HasCellWithoutHeader(int sheetIndex) =>
            _sheets.TryGetValue(sheetIndex, out SheetTrace? sheet) && sheet.HasCell && !sheet.HasContext;
    }

    private sealed class SheetTrace(int index, string name)
    {
        public int Index { get; } = index;

        public string Name { get; } = name;

        public bool HasCell { get; set; }

        public bool HasContext { get; set; }
    }
}
