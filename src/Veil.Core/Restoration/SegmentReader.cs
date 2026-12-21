using System.Runtime.ExceptionServices;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Restoration;

// Reads the segments of one file for the analysis and the inventory. A workbook is read one sheet per task, up to the limit of the
// gate that all the files of the batch share; every other type is read in one pass. Each task keeps its own collector, and the
// collectors come back in sheet order, so the outcome does not depend on how many threads ran.
internal static class SegmentReader
{
    public static async Task<TCollector[]> ReadAsync<TCollector>(
        IDocumentHandler handler,
        DocumentSource source,
        SemaphoreSlim sheetGate,
        Func<TCollector> create,
        Action<TCollector, TextSegment> visit,
        CancellationToken ct)
    {
        if (handler is not XlsxHandler xlsx)
        {
            TCollector collector = create();
            await VisitAsync(handler.ExtractAsync(source, ct), collector, visit, ct).ConfigureAwait(false);
            return [collector];
        }

        // The shared strings are loaded once here, not once per sheet.
        XlsxSheetReader reader = xlsx.CreateSheetReader(source);

        // A failing sheet cancels its siblings so the file stops early; the cause is rethrown below.
        using var fileCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var collectors = new TCollector[reader.SheetCount];
        var tasks = new Task[collectors.Length];
        for (int sheet = 0; sheet < tasks.Length; sheet++)
        {
            TCollector collector = create();
            collectors[sheet] = collector;
            int sheetIndex = sheet;
            tasks[sheet] = Task.Run(() => ReadSheetAsync(reader, sheetIndex, sheetGate, collector, visit, fileCts), CancellationToken.None);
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

        return collectors;
    }

    private static async Task ReadSheetAsync<TCollector>(
        XlsxSheetReader reader,
        int sheetIndex,
        SemaphoreSlim sheetGate,
        TCollector collector,
        Action<TCollector, TextSegment> visit,
        CancellationTokenSource fileCts)
    {
        CancellationToken token = fileCts.Token;
        try
        {
            await sheetGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await VisitAsync(reader.ExtractSheetAsync(sheetIndex, token), collector, visit, token).ConfigureAwait(false);
            }
            finally
            {
                sheetGate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await fileCts.CancelAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task VisitAsync<TCollector>(
        IAsyncEnumerable<TextSegment> segments, TCollector collector, Action<TCollector, TextSegment> visit, CancellationToken ct)
    {
        await foreach (TextSegment segment in segments.ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            visit(collector, segment);
        }
    }
}
