using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;

namespace Veil.Core.Restoration;

/// <summary>
/// Puts the original values back into the files an AI returned (F16, plan 24). The AI file is only read; the restored copy is
/// written next to it as <c>&lt;name&gt;_restored.&lt;ext&gt;</c> through a hidden temporary file, never over a file that exists, and its
/// metadata is not touched. Only the text of the codes changes, so the formatting and the structure the AI gave the file stay.
/// Thread-safe: one instance can serve several analyses and restores.
/// </summary>
/// <remarks>
/// <para>
/// The work has three steps, so the screen can stop between them. <see cref="InventoryAsync"/> and <see cref="SuggestKeys"/> find
/// the key that fits the files best, without a key. <see cref="AnalyzeAsync"/> reads the files once with the chosen key and keeps
/// where every code stands (exact codes, bent codes waiting for the user, codes the key does not have, codes the AI lost).
/// <see cref="RestoreAsync"/> writes the files with the choices of the user, without reading them again; it fails a file with
/// <see cref="FileErrorCode.SourceChanged"/> when the file changed after the analysis.
/// </para>
/// <para>
/// Files run up to <see cref="BatchOptions.MaxParallelFiles"/> at a time and the sheets of all workbooks share
/// <see cref="BatchOptions.MaxParallelSheets"/>. Results are in the order of the paths, whatever the number of threads. Expected
/// problems (a password, a lock, a damaged or missing file, an unsupported type) are reported per file and never stop the others.
/// Cancelling does not throw: the finished files keep their results and every other file is reported with
/// <see cref="FileErrorCode.Cancelled"/>. Log messages carry file names, counts and codes of errors only, never a value.
/// </para>
/// <para>
/// An .xls file is read and written like the export does: the restored copy is an .xlsx file. The writers run in restore mode,
/// so only the text of the codes changes and every step of the cleaning path is off (plan 24, decisions 12 and 15). Word keeps the
/// tracked changes (insertions, deletions, moves, changes of formatting; the codes inside them are replaced too), the embedded
/// objects and the charts. Excel keeps the stored results of formulas, the calculation chain and the caches of charts, pivot tables
/// and external links; the stored result of a formula cell that holds a code is the one exception, and Excel calculates it again.
/// </para>
/// </remarks>
public sealed partial class RestoreService
{
    /// <summary>The suffix of the restored file, put before the extension.</summary>
    public const string RestoredSuffix = "_restored";

    private static readonly FrozenSet<string> _noPseudonyms = FrozenSet<string>.Empty;

    private readonly Dictionary<DocumentType, IDocumentHandler> _handlers = [];
    private readonly ILogger<RestoreService> _logger;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates the service.</summary>
    /// <param name="handlers">The handlers by document type; when several handle one type the first is used.</param>
    /// <param name="logger">Optional logger; only file names, counts and error codes are logged.</param>
    /// <param name="timeProvider">Clock for durations; defaults to the system clock.</param>
    public RestoreService(IEnumerable<IDocumentHandler> handlers, ILogger<RestoreService>? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        foreach (IDocumentHandler handler in handlers)
        {
            _handlers.TryAdd(handler.Type, handler);
        }

        _logger = logger ?? NullLogger<RestoreService>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Collects every code of the exact shape <c>[LABEL_n]</c> of the files, once, whatever key they belong to. Use it with
    /// <see cref="SuggestKeys"/> to find the key that fits the files best.
    /// </summary>
    /// <param name="paths">The files the AI returned.</param>
    /// <param name="options">How many files and sheets are read at once.</param>
    /// <param name="progress">Receives a report when a file is queued, starts and finishes.</param>
    /// <param name="ct">Cancels the pass; this still returns an inventory (the files that did not finish have <see cref="FileErrorCode.Cancelled"/>).</param>
    /// <returns>One entry per path, in the order of the paths.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A parallel limit in <paramref name="options"/> is below 1.</exception>
    public async Task<CodeInventory> InventoryAsync(
        IReadOnlyList<string> paths,
        BatchOptions options,
        IProgress<RestoreProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelSheets, 1);

        using var sheetGate = new SemaphoreSlim(options.MaxParallelSheets);
        var files = new FileCodeInventory?[paths.Count];
        for (int i = 0; i < files.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(paths[i]);
            progress?.Report(new RestoreProgress(i, RestorePhase.Queued));
        }

        await RunFilesAsync(
            paths.Count,
            options.MaxParallelFiles,
            async index =>
            {
                progress?.Report(new RestoreProgress(index, RestorePhase.Reading));
                files[index] = await InventoryFileAsync(paths[index], sheetGate, ct).ConfigureAwait(false);
                progress?.Report(new RestoreProgress(index, RestorePhase.Read));
            },
            ct).ConfigureAwait(false);

        var result = new FileCodeInventory[files.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = files[i] ?? new FileCodeInventory(paths[i], FileErrorCode.Cancelled, _noPseudonyms);
        }

        return new CodeInventory(result);
    }

    /// <summary>Ranks keys by how many of the codes of the files they contain.</summary>
    /// <param name="inventory">The codes of the files, from <see cref="InventoryAsync"/>.</param>
    /// <param name="keys">The unlocked keys to compare.</param>
    /// <returns>
    /// One suggestion per key, best first (most codes matched); keys that match as many keep the order they were given in. The
    /// cost is one lookup per different code per key, however many files there are.
    /// </returns>
    public static IReadOnlyList<KeySuggestion> SuggestKeys(CodeInventory inventory, IReadOnlyList<RecoveryKeyCandidate> keys)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(keys);

        IReadOnlySet<string> all = inventory.AllCodes;
        var suggestions = new KeySuggestion[keys.Count];
        for (int i = 0; i < suggestions.Length; i++)
        {
            int matched = 0;
            foreach (string code in all)
            {
                if (keys[i].Lookup.TryGetEntry(code, out _))
                {
                    matched++;
                }
            }

            suggestions[i] = new KeySuggestion(keys[i].Id, matched, all.Count);
        }

        // A stable sort: the order of OrderByDescending is stable for equal counts.
        return [.. suggestions.OrderByDescending(static suggestion => suggestion.MatchedCount)];
    }

    /// <summary>Reads the files and finds the codes of the key in them (exact, bent, unknown), and the codes of the key the AI lost.</summary>
    /// <param name="paths">The files the AI returned; the same file twice is read twice.</param>
    /// <param name="lookup">The pseudonyms of the key (<see cref="PseudonymLookup.From(RecoveryKey)"/>).</param>
    /// <param name="options">How many files and sheets are read at once.</param>
    /// <param name="progress">Receives a report when a file is queued, starts and finishes (with its analysis).</param>
    /// <param name="ct">Cancels the analysis; this still returns a result (see the remarks of the class).</param>
    /// <returns>The analysis; pass it to <see cref="RestoreAsync"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A parallel limit in <paramref name="options"/> is below 1.</exception>
    public async Task<RestoreAnalysis> AnalyzeAsync(
        IReadOnlyList<string> paths,
        PseudonymLookup lookup,
        BatchOptions options,
        IProgress<RestoreProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelSheets, 1);

        long started = _timeProvider.GetTimestamp();

        // One matcher serves all the files: it is immutable, and building its label index is not free.
        var matcher = new TokenMatcher(lookup);
        using var sheetGate = new SemaphoreSlim(options.MaxParallelSheets);
        var files = new RestoreFileAnalysis?[paths.Count];
        for (int i = 0; i < files.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(paths[i]);
            progress?.Report(new RestoreProgress(i, RestorePhase.Queued));
        }

        await RunFilesAsync(
            paths.Count,
            options.MaxParallelFiles,
            async index =>
            {
                progress?.Report(new RestoreProgress(index, RestorePhase.Reading));
                RestoreFileAnalysis analysis = await AnalyzeFileAsync(paths[index], index, matcher, sheetGate, ct).ConfigureAwait(false);
                files[index] = analysis;
                progress?.Report(new RestoreProgress(index, RestorePhase.Read, Analysis: analysis));
            },
            ct).ConfigureAwait(false);

        var result = new RestoreFileAnalysis[files.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = files[i] ?? Failure(paths[i], null, FileErrorCode.Cancelled, TimeSpan.Zero);
        }

        // The codes the AI lost: in the key, in no file that was read.
        var found = new HashSet<string>(StringComparer.Ordinal);
        bool complete = true;
        foreach (RestoreFileAnalysis file in result)
        {
            if (file.IsRead)
            {
                found.UnionWith(file.FoundPseudonyms);
            }
            else
            {
                complete = false;
            }
        }

        string[] lost = [.. lookup.Pseudonyms.Where(pseudonym => !found.Contains(pseudonym)).Order(StringComparer.Ordinal)];
        TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
        int readCount = result.Count(static file => file.IsRead);
        int exactCount = result.Sum(static file => file.ExactCount);
        int pendingCount = result.Sum(static file => file.Pending.Count);
        int unknownCount = result.Sum(static file => file.Unknown.Count);
        LogAnalysisFinished(result.Length, readCount, exactCount, pendingCount, unknownCount, lost.Length, elapsed.TotalMilliseconds);
        return new RestoreAnalysis(result, lost, complete, elapsed) { Lookup = lookup };
    }

    /// <summary>Writes the restored copy of every file of an analysis.</summary>
    /// <param name="analysis">The analysis made with <see cref="AnalyzeAsync"/>.</param>
    /// <param name="choices">Which bent codes the user accepted; the exact codes are always restored.</param>
    /// <param name="options">How many files are written at once (the sheet limit is not used: a file is written by one thread).</param>
    /// <param name="progress">Receives a report when a file starts writing and when it finishes (with its result).</param>
    /// <param name="ct">Cancels the restore; this still returns a result (see the remarks of the class).</param>
    /// <returns>One result per file of the analysis, in the same order.</returns>
    /// <exception cref="ArgumentException">The analysis was not made by this service version (it has no key).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="BatchOptions.MaxParallelFiles"/> is below 1.</exception>
    public async Task<RestoreResult> RestoreAsync(
        RestoreAnalysis analysis,
        RestoreChoices choices,
        BatchOptions options,
        IProgress<RestoreProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxParallelFiles, 1);
        PseudonymLookup lookup = analysis.Lookup ?? throw new ArgumentException("The analysis has no key.", nameof(analysis));

        long started = _timeProvider.GetTimestamp();

        // Step one, on this thread: the edits of every file and the name of every new file, in file order, so two files with the
        // same name always get the same names.
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, RestoredSuffix);
        var plans = new FilePlan[analysis.Files.Count];
        for (int i = 0; i < plans.Length; i++)
        {
            plans[i] = BuildPlan(i, analysis.Files[i], lookup, choices, resolver);
            progress?.Report(new RestoreProgress(i, RestorePhase.Queued));
        }

        RestoreWriteMode mode = CreateWriteMode(lookup);
        var results = new RestoreFileResult?[plans.Length];
        await RunFilesAsync(
            plans.Length,
            options.MaxParallelFiles,
            async index =>
            {
                RestoreFileResult result = await WriteFileAsync(plans[index], resolver, mode, progress, ct).ConfigureAwait(false);
                results[index] = result;
                progress?.Report(new RestoreProgress(index, RestorePhase.Done, Result: result));
            },
            ct).ConfigureAwait(false);

        var files = new RestoreFileResult[plans.Length];
        for (int i = 0; i < files.Length; i++)
        {
            files[i] = results[i] ?? Report(plans[i], RestoreFileStatus.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero);
            if (results[i] is null)
            {
                progress?.Report(new RestoreProgress(i, RestorePhase.Done, Result: files[i]));
            }
        }

        TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
        var restoreResult = new RestoreResult(files, elapsed);
        int restoredCount = files.Count(static file => file.Status == RestoreFileStatus.Restored);
        int failedCount = files.Count(static file => file.Status == RestoreFileStatus.Failed);
        int cancelledCount = files.Count(static file => file.Status == RestoreFileStatus.Cancelled);
        int notWrittenCount = files.Count(static file => file.Status is RestoreFileStatus.Skipped or RestoreFileStatus.NothingToRestore);
        int codeCount = restoreResult.TotalRestored;
        LogRestoreFinished(files.Length, restoredCount, failedCount, cancelledCount, notWrittenCount, codeCount, elapsed.TotalMilliseconds);
        return restoreResult;
    }

    // Runs the work of every file index with the file limit. When the token is cancelled the files that were never started are
    // left to the caller to fill in.
    private static async Task RunFilesAsync(int count, int maxParallelFiles, Func<int, Task> work, CancellationToken ct)
    {
        try
        {
            var loopOptions = new ParallelOptions { MaxDegreeOfParallelism = maxParallelFiles, CancellationToken = ct };
            await Parallel.ForEachAsync(Enumerable.Range(0, count), loopOptions, async (index, _) => await work(index).ConfigureAwait(false))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Files that were never started are filled in by the caller.
        }
    }

    // ---- the codes of a file ----

    private async Task<FileCodeInventory> InventoryFileAsync(string path, SemaphoreSlim sheetGate, CancellationToken ct)
    {
        string fileName = Path.GetFileName(path);
        if (!TryPrepare(path, out string fullPath, out DocumentSource? source, out IDocumentHandler? handler, out FileErrorCode? problem))
        {
            LogFileFailed(fileName, problem!.Value);
            return new FileCodeInventory(fullPath, problem, _noPseudonyms);
        }

        try
        {
            CodeShape[] shapes = await SegmentReader.ReadAsync(handler!, source!, sheetGate, static () => new CodeShape(), static (shape, segment) => shape.Add(segment.Text), ct)
                .ConfigureAwait(false);
            var codes = new HashSet<string>(StringComparer.Ordinal);
            foreach (CodeShape shape in shapes)
            {
                codes.UnionWith(shape.Codes);
            }

            return new FileCodeInventory(fullPath, null, codes);
        }
        catch (Exception ex)
        {
            return new FileCodeInventory(fullPath, MapReadError(ex, fileName, ct), _noPseudonyms);
        }
    }

    private async Task<RestoreFileAnalysis> AnalyzeFileAsync(
        string path, int fileIndex, TokenMatcher matcher, SemaphoreSlim sheetGate, CancellationToken ct)
    {
        long started = _timeProvider.GetTimestamp();
        string fileName = Path.GetFileName(path);
        if (ct.IsCancellationRequested)
        {
            return Failure(path, null, FileErrorCode.Cancelled, TimeSpan.Zero);
        }

        if (!TryPrepare(path, out string fullPath, out DocumentSource? source, out IDocumentHandler? handler, out FileErrorCode? problem))
        {
            LogFileFailed(fileName, problem!.Value);
            return Failure(fullPath, source?.Type, problem.Value, _timeProvider.GetElapsedTime(started));
        }

        try
        {
            FileStamp stamp = FileStamp.Read(fullPath);
            MatchCollector[] collectors = await SegmentReader.ReadAsync(
                handler!,
                source!,
                sheetGate,
                () => new MatchCollector(matcher, fileIndex),
                static (collector, segment) => collector.Add(segment),
                ct).ConfigureAwait(false);

            var codes = new List<FoundCode>(collectors.Sum(static collector => collector.Codes.Count));
            var pending = new List<PendingRestoreItem>();
            var unknown = new List<LocatedUnknownCode>();
            var found = new HashSet<string>(StringComparer.Ordinal);
            int exact = 0;
            foreach (MatchCollector collector in collectors)
            {
                codes.AddRange(collector.Codes);
                pending.AddRange(collector.Pending);
                unknown.AddRange(collector.Unknown);
                found.UnionWith(collector.Found);
                exact += collector.ExactCount;
            }

            TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
            LogFileAnalyzed(fileName, exact, pending.Count, unknown.Count, elapsed.TotalMilliseconds);
            return new RestoreFileAnalysis(fullPath, source!.Type, null, exact, pending, unknown, found, elapsed)
            {
                Codes = codes,
                Source = source,
                Stamp = stamp,
            };
        }
        catch (Exception ex)
        {
            return Failure(fullPath, source!.Type, MapReadError(ex, fileName, ct), _timeProvider.GetElapsedTime(started));
        }
    }

    private static RestoreFileAnalysis Failure(string path, DocumentType? type, FileErrorCode error, TimeSpan duration) =>
        new(path, type, error, 0, [], [], _noPseudonyms, duration);

    // Resolves the path, the type and the handler of a file. On failure the error says why, and the full path is given when it
    // could be made.
    private bool TryPrepare(
        string path, out string fullPath, out DocumentSource? source, out IDocumentHandler? handler, out FileErrorCode? error)
    {
        source = null;
        handler = null;
        error = null;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that cannot even be made absolute cannot name an existing file.
            fullPath = path;
            error = FileErrorCode.NotFound;
            return false;
        }

        if (!DocumentSource.TryGetType(fullPath, out DocumentType type) || !_handlers.TryGetValue(type, out handler))
        {
            error = FileErrorCode.UnsupportedFormat;
            return false;
        }

        source = DocumentSource.FromFile(fullPath);
        return true;
    }

    // Maps what can go wrong while a file is read. Cancelling is Cancelled; an expected problem (password, lock, damage, missing
    // file) is its code; anything else is a bug that is logged with its type and reported as a damaged file, so the other files
    // go on.
    private FileErrorCode MapReadError(Exception exception, string fileName, CancellationToken ct)
    {
        FileErrorCode code;
        if (exception is OperationCanceledException && ct.IsCancellationRequested)
        {
            LogFileCancelled(fileName);
            return FileErrorCode.Cancelled;
        }

        if (exception is DocumentReadException read)
        {
            code = read.Code;
        }
        else if (!OutputFiles.TryMapIoError(exception, out code))
        {
            // The message may echo document content, so the log names the type, not the text.
            LogFileUnexpected(exception, fileName, exception.GetType().FullName);
            return FileErrorCode.Corrupted;
        }

        LogFileFailed(fileName, code);
        return code;
    }

    // ---- the restored files ----

    private static FilePlan BuildPlan(int index, RestoreFileAnalysis file, PseudonymLookup lookup, RestoreChoices choices, OutputPathResolver resolver)
    {
        var plan = new FilePlan(index, file);
        if (!file.IsRead)
        {
            return plan;
        }

        foreach (FoundCode code in file.Codes)
        {
            if (code.Fuzzy && !choices.Accepts(new FuzzyItemId(index, code.Location, code.Start)))
            {
                plan.SkippedFuzzy++;
                continue;
            }

            if (!lookup.TryGetEntry(code.Pseudonym, out RecoveryEntry? entry))
            {
                continue;
            }

            // A code that is the whole text of a cell that was a number or a date goes back as that number or date.
            OriginalCell? cell = code.WholeSegment && entry.Cell is not null && code.Location is XlsxLocation { Part: XlsxPart.Cell }
                ? entry.Cell
                : null;
            plan.Edits.Add(new TextEdit(code.Location, code.Start, code.Length, entry.Original) { RestoredCell = cell });
            if (code.Fuzzy)
            {
                plan.AcceptedFuzzy++;
            }
            else
            {
                plan.Exact++;
            }
        }

        if (plan.Edits.Count == 0)
        {
            return plan;
        }

        if (resolver.TryReserve(file.Path, out string? outputPath, out FileErrorCode? error))
        {
            plan.OutputPath = outputPath;
        }
        else
        {
            plan.OutputError = error;
        }

        return plan;
    }

    // What the writers need to know about the key: whether a stored text still holds a code (a formula result that the restore makes stale).
    private static RestoreWriteMode CreateWriteMode(PseudonymLookup lookup)
    {
        var matcher = new TokenMatcher(lookup);
        return new RestoreWriteMode { HoldsCode = text => HoldsCode(matcher, text) };
    }

    private static bool HoldsCode(TokenMatcher matcher, string text)
    {
        foreach (TokenMatch match in matcher.EnumerateMatches(text))
        {
            if (match.Kind != TokenMatchKind.Unknown)
            {
                return true;
            }
        }

        return false;
    }

    // Writes one file: temporary file, edits, move. Whatever happens, no temporary file stays.
    private async Task<RestoreFileResult> WriteFileAsync(
        FilePlan plan, OutputPathResolver resolver, RestoreWriteMode mode, IProgress<RestoreProgress>? progress, CancellationToken ct)
    {
        long started = _timeProvider.GetTimestamp();
        RestoreFileAnalysis file = plan.File;
        string fileName = Path.GetFileName(file.Path);
        if (!file.IsRead)
        {
            return Report(plan, RestoreFileStatus.Skipped, file.Error, TimeSpan.Zero);
        }

        if (plan.Edits.Count == 0)
        {
            return Report(plan, RestoreFileStatus.NothingToRestore, null, TimeSpan.Zero);
        }

        if (ct.IsCancellationRequested)
        {
            return Report(plan, RestoreFileStatus.Cancelled, FileErrorCode.Cancelled, TimeSpan.Zero);
        }

        if (plan.OutputError is { } outputError)
        {
            LogFileFailed(fileName, outputError);
            return Report(plan, RestoreFileStatus.Failed, outputError, _timeProvider.GetElapsedTime(started));
        }

        progress?.Report(new RestoreProgress(plan.Index, RestorePhase.Writing));
        string? tempPath = null;
        bool moved = false;
        try
        {
            // The file must still be the one that was analyzed: the places of the codes are only valid for it.
            if (file.Stamp is null || file.Stamp != FileStamp.Read(file.Path))
            {
                LogFileFailed(fileName, FileErrorCode.SourceChanged);
                return Report(plan, RestoreFileStatus.Failed, FileErrorCode.SourceChanged, _timeProvider.GetElapsedTime(started));
            }

            DocumentSource source = file.Source!;
            IDocumentHandler handler = _handlers[source.Type];
            string outputPath = plan.OutputPath!;
            tempPath = OutputFiles.TempPathFor(outputPath);
            FileStream? stream = OutputFiles.TryCreateTemp(tempPath);
            if (stream is null)
            {
                LogFileFailed(fileName, FileErrorCode.OutputNotWritable);
                return Report(plan, RestoreFileStatus.Failed, FileErrorCode.OutputNotWritable, _timeProvider.GetElapsedTime(started));
            }

            await using (stream.ConfigureAwait(false))
            {
                // Only the text of the codes changes: the writers run in restore mode, which turns off every step of the cleaning
                // path (plan 24, decisions 12 and 15).
                switch (handler)
                {
                    case DocxHandler docx:
                        _ = await docx.ApplyWithReportAsync(source, stream, plan.Edits, mode, ct).ConfigureAwait(false);
                        break;
                    case XlsxHandler xlsx:
                        _ = await xlsx.ApplyWithReportAsync(source, stream, plan.Edits, cleanup: null, mode, ct).ConfigureAwait(false);
                        break;
                    case XlsHandler xls:
                        _ = await xls.ApplyWithReportAsync(source, stream, plan.Edits, cleanup: null, mode, ct).ConfigureAwait(false);
                        break;
                    default:
                        await handler.ApplyAsync(source, stream, plan.Edits, ct).ConfigureAwait(false);
                        break;
                }

                await stream.FlushAsync(ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            string? finalPath = OutputFiles.MoveIntoPlace(resolver, file.Path, tempPath, outputPath);
            if (finalPath is null)
            {
                LogFileFailed(fileName, FileErrorCode.OutputNotWritable);
                return Report(plan, RestoreFileStatus.Failed, FileErrorCode.OutputNotWritable, _timeProvider.GetElapsedTime(started));
            }

            moved = true;
            long? size = OutputFiles.FinishOutput(finalPath);
            TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
            string outputName = Path.GetFileName(finalPath);
            LogFileRestored(fileName, outputName, plan.Exact, plan.AcceptedFuzzy, plan.SkippedFuzzy, elapsed.TotalMilliseconds);
            return Report(plan, RestoreFileStatus.Restored, null, elapsed, finalPath, size);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogFileCancelled(fileName);
            return Report(plan, RestoreFileStatus.Cancelled, FileErrorCode.Cancelled, _timeProvider.GetElapsedTime(started));
        }
        catch (DocumentReadException ex)
        {
            LogFileFailed(fileName, ex.Code);
            return Report(plan, RestoreFileStatus.Failed, ex.Code, _timeProvider.GetElapsedTime(started));
        }
        catch (Exception ex) when (OutputFiles.TryMapIoError(ex, out FileErrorCode code))
        {
            LogFileFailed(fileName, code);
            return Report(plan, RestoreFileStatus.Failed, code, _timeProvider.GetElapsedTime(started));
        }
        catch (Exception ex)
        {
            // The message may echo document content, so the log names the type, not the text.
            LogFileUnexpected(ex, fileName, ex.GetType().FullName);
            return Report(plan, RestoreFileStatus.Failed, FileErrorCode.Corrupted, _timeProvider.GetElapsedTime(started));
        }
        finally
        {
            if (!moved && tempPath is not null)
            {
                OutputFiles.TryDelete(tempPath);
            }
        }
    }

    private static RestoreFileResult Report(
        FilePlan plan, RestoreFileStatus status, FileErrorCode? error, TimeSpan duration, string? outputPath = null, long? outputSize = null)
    {
        RestoreFileAnalysis file = plan.File;
        bool restored = status == RestoreFileStatus.Restored;
        return new RestoreFileResult(
            file.Path,
            outputPath,
            file.Type,
            status,
            error,
            restored ? plan.Exact : 0,
            restored ? plan.AcceptedFuzzy : 0,
            restored ? plan.SkippedFuzzy : file.Pending.Count,
            file.Unknown.Count,
            outputSize,
            duration);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Analyzed {FileName}: {ExactCount} exact codes, {PendingCount} to review, {UnknownCount} unknown, {ElapsedMs:F0} ms")]
    private partial void LogFileAnalyzed(string fileName, int exactCount, int pendingCount, int unknownCount, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Analysis finished: {FileCount} files, {ReadCount} read, {ExactCount} exact codes, {PendingCount} to review, {UnknownCount} unknown, {LostCount} lost, {ElapsedMs:F0} ms")]
    private partial void LogAnalysisFinished(int fileCount, int readCount, int exactCount, int pendingCount, int unknownCount, int lostCount, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Restored {FileName} as {OutputName}: {ExactCount} exact codes, {AcceptedCount} accepted, {SkippedCount} left, {ElapsedMs:F0} ms")]
    private partial void LogFileRestored(string fileName, string outputName, int exactCount, int acceptedCount, int skippedCount, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File {FileName} cannot be restored ({Error})")]
    private partial void LogFileFailed(string fileName, FileErrorCode error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Restore of {FileName} was cancelled")]
    private partial void LogFileCancelled(string fileName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected {ExceptionType} while restoring {FileName}")]
    private partial void LogFileUnexpected(Exception exception, string fileName, string? exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Restore finished: {FileCount} files, {RestoredCount} written, {FailedCount} failed, {CancelledCount} cancelled, {NothingCount} not written, {CodeCount} codes restored, {ElapsedMs:F0} ms")]
    private partial void LogRestoreFinished(int fileCount, int restoredCount, int failedCount, int cancelledCount, int nothingCount, int codeCount, double elapsedMs);

    // What step one decided for a file. Written on one thread before the files run, read afterwards.
    private sealed class FilePlan(int index, RestoreFileAnalysis file)
    {
        public int Index { get; } = index;

        public RestoreFileAnalysis File { get; } = file;

        public List<TextEdit> Edits { get; } = [];

        public int Exact { get; set; }

        public int AcceptedFuzzy { get; set; }

        public int SkippedFuzzy { get; set; }

        public string? OutputPath { get; set; }

        public FileErrorCode? OutputError { get; set; }
    }

    // Finds the codes of the key in the segments of one sheet (or of a whole file). One thread at a time.
    private sealed class MatchCollector(TokenMatcher matcher, int fileIndex)
    {
        public List<FoundCode> Codes { get; } = [];

        public List<PendingRestoreItem> Pending { get; } = [];

        public List<LocatedUnknownCode> Unknown { get; } = [];

        public HashSet<string> Found { get; } = new(StringComparer.Ordinal);

        public int ExactCount { get; private set; }

        public void Add(TextSegment segment)
        {
            string text = segment.Text;
            foreach (TokenMatch match in matcher.EnumerateMatches(text))
            {
                if (match.Kind == TokenMatchKind.Unknown)
                {
                    Unknown.Add(new LocatedUnknownCode(segment.Location, match.Start, text.Substring(match.Start, match.Length)));
                    continue;
                }

                string pseudonym = match.Pseudonym!;
                bool fuzzy = match.Kind == TokenMatchKind.Fuzzy;
                Found.Add(pseudonym);
                Codes.Add(new FoundCode(segment.Location, match.Start, match.Length, pseudonym, fuzzy, match.Start == 0 && match.Length == text.Length));
                if (!fuzzy)
                {
                    ExactCount++;
                    continue;
                }

                Pending.Add(new PendingRestoreItem(
                    new FuzzyItemId(fileIndex, segment.Location, match.Start),
                    segment.Location,
                    match.Start,
                    match.Length,
                    text.Substring(match.Start, match.Length),
                    pseudonym,
                    FindingContextBuilder.Create(text, match.Start, match.Length)));
            }
        }
    }
}
