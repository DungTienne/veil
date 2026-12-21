using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Reads the sheets of one workbook, one sheet at a time or several in parallel, with the shared string table loaded once
/// (a workbook of a million cells has a table of about as many texts, so loading it for every sheet is the main cost of
/// reading sheets in parallel). Made by <see cref="XlsxHandler.CreateSheetReader"/>. It holds no file open: every read opens
/// its own read-only package, so it is safe to read from several threads at once, as long as the file does not change.
/// </summary>
public sealed class XlsxSheetReader
{
    private readonly DocumentSource _source;
    private readonly SharedStringReader _sharedStrings;

    internal XlsxSheetReader(DocumentSource source, int sheetCount, SharedStringReader sharedStrings)
    {
        _source = source;
        SheetCount = sheetCount;
        _sharedStrings = sharedStrings;
    }

    /// <summary>Gets the number of sheets of the workbook, hidden ones included.</summary>
    public int SheetCount { get; }

    /// <summary>Streams the segments of one sheet.</summary>
    /// <param name="sheetIndex">Zero-based position of the sheet, from 0 to <see cref="SheetCount"/> - 1.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative, or (thrown while enumerating) past the last sheet.</exception>
    /// <exception cref="DocumentReadException">Thrown while enumerating: the file is encrypted, open elsewhere or damaged.</exception>
    public IAsyncEnumerable<TextSegment> ExtractSheetAsync(int sheetIndex, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sheetIndex);

        return XlsxHandler.IterateAsync(_source, sheetIndex, _sharedStrings, ct);
    }
}
