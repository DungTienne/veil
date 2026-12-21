using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Reads the text of an Excel workbook (.xlsx): cells, formula string literals, notes, threaded comments,
/// header/footer strings, text in drawings and charts, and data validation lists. Hidden sheets, rows and columns are
/// included; dates, booleans and errors are skipped.
/// </summary>
/// <remarks>
/// Every call opens its own read-only package (<c>FileAccess.Read, FileShare.Read</c>), so sheets can be read in
/// parallel with <see cref="ExtractSheetAsync"/>. Worksheets are streamed, never loaded whole.
/// </remarks>
public sealed class XlsxHandler : IDocumentHandler
{
    private readonly XlsxWriter _writer;

    /// <summary>Creates a handler.</summary>
    public XlsxHandler()
        : this(new XlsxWriter())
    {
    }

    internal XlsxHandler(XlsxWriter writer)
    {
        _writer = writer;
    }

    /// <inheritdoc />
    public DocumentType Type => DocumentType.Xlsx;

    /// <summary>Streams the segments of every sheet, in sheet order.</summary>
    /// <param name="source">An .xlsx file.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file.</exception>
    /// <exception cref="DocumentReadException">
    /// Thrown while enumerating: the file is encrypted (<see cref="FileErrorCode.PasswordProtected"/>), open elsewhere
    /// (<see cref="FileErrorCode.Locked"/>) or damaged (<see cref="FileErrorCode.Corrupted"/>).
    /// </exception>
    public IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct)
    {
        XlsxWorkbook.GetFilePath(source);

        // Validation happens here, not inside the iterator, so a bad source fails at the call.
        return IterateAsync(source, sheetIndex: null, sharedStrings: null, ct);
    }

    /// <summary>Counts the sheets of the workbook, hidden ones included.</summary>
    /// <param name="source">An .xlsx file.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ExtractAsync so callers hold one handler.")]
    public int GetSheetCount(DocumentSource source)
    {
        using XlsxWorkbook workbook = XlsxWorkbook.Open(source);
        return workbook.Sheets.Count;
    }

    /// <summary>Lists the names of the sheets of the workbook in workbook order, hidden ones included.</summary>
    /// <param name="source">An .xlsx file.</param>
    /// <returns>The sheet names; the position of a name is the sheet index used by <see cref="ExtractSheetAsync"/>.</returns>
    /// <exception cref="ArgumentException">The source is not an .xlsx file.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ExtractAsync so callers hold one handler.")]
    public IReadOnlyList<string> GetSheetNames(DocumentSource source)
    {
        using XlsxWorkbook workbook = XlsxWorkbook.Open(source);
        var names = new List<string>(workbook.Sheets.Count);
        foreach (XlsxSheetInfo sheet in workbook.Sheets)
        {
            names.Add(sheet.Name);
        }

        return names;
    }

    /// <summary>Streams the segments of one sheet, so a caller can read the sheets of a workbook in parallel.</summary>
    /// <param name="source">An .xlsx file.</param>
    /// <param name="sheetIndex">Zero-based position of the sheet, from 0 to <see cref="GetSheetCount"/> - 1.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative, or (thrown while enumerating) past the last sheet.</exception>
    /// <exception cref="DocumentReadException">Thrown while enumerating: the file is encrypted, open elsewhere or damaged.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ExtractAsync so callers hold one handler.")]
    public IAsyncEnumerable<TextSegment> ExtractSheetAsync(DocumentSource source, int sheetIndex, CancellationToken ct)
    {
        XlsxWorkbook.GetFilePath(source);
        ArgumentOutOfRangeException.ThrowIfNegative(sheetIndex);

        return IterateAsync(source, sheetIndex, null, ct);
    }

    /// <summary>
    /// Opens a reader for the sheets of a workbook that loads the shared string table once, so that many sheets can be read in
    /// parallel without each one loading it again.
    /// </summary>
    /// <param name="source">An .xlsx file.</param>
    /// <returns>The reader; it holds no file open, and reading from several threads at once is safe.</returns>
    /// <exception cref="ArgumentException">The source is not an .xlsx file.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ExtractAsync so callers hold one handler.")]
    public XlsxSheetReader CreateSheetReader(DocumentSource source)
    {
        using XlsxWorkbook workbook = XlsxWorkbook.Open(source);
        return new XlsxSheetReader(source, workbook.Sheets.Count, workbook.SharedStrings);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The output stream must be readable, writable and seekable (a file stream opened for read/write, or a memory stream);
    /// it is not closed. Use <see cref="ApplyWithReportAsync"/> to also get the report of what Excel rebuilds on open.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit does not point at text of
    /// the workbook, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    public async Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct)
    {
        _ = await ApplyWithReportAsync(source, output, edits, ct).ConfigureAwait(false);
    }

    /// <summary>Writes the edited copy of the workbook and reports what Excel rebuilds when the copy is opened.</summary>
    /// <param name="source">The source workbook; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The facts the batch report needs: pivot tables and charts present, pivot tables removed.</returns>
    /// <exception cref="ArgumentException">
    /// The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit does not point at text of
    /// the workbook, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    public Task<XlsxApplyReport> ApplyWithReportAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, cleanup: null, ct);

    /// <summary>
    /// Writes the edited copy of the workbook like <see cref="ApplyWithReportAsync(DocumentSource, Stream, IReadOnlyList{TextEdit}, CancellationToken)"/>,
    /// and applies the hidden-information rules of <paramref name="cleanup"/> to the worksheets in the same pass, so the
    /// metadata step does not have to write them again. Hidden rows and columns that were shown are counted in
    /// <see cref="XlsxApplyReport.ShownRowsAndColumns"/>.
    /// </summary>
    /// <param name="source">The source workbook; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements.</param>
    /// <param name="cleanup">The rules to apply to the worksheets, or null to copy them as they are.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The facts the batch report needs, with the count of the rows and columns that were shown.</returns>
    /// <exception cref="ArgumentException">The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    internal Task<XlsxApplyReport> ApplyWithReportAsync(
        DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, cleanup, restore: null, ct);

    /// <summary>
    /// Writes the edited copy like the overload with a cleanup, and as a restore of an AI file when <paramref name="restore"/> is set:
    /// the stored results of formulas, the calculation chain and the caches of charts, pivot tables and external links stay as the
    /// file has them, except the stored result of a formula cell that holds a code, which is dropped so Excel calculates it again.
    /// </summary>
    /// <param name="source">The source workbook; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements.</param>
    /// <param name="cleanup">The rules to apply to the worksheets, or null to copy them as they are.</param>
    /// <param name="restore">Set for a restore; null for an export.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The facts the batch report needs.</returns>
    /// <exception cref="ArgumentException">The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    internal Task<XlsxApplyReport> ApplyWithReportAsync(
        DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, RestoreWriteMode? restore, CancellationToken ct)
    {
        XlsxWorkbook.GetFilePath(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);

        // The package is read and written synchronously; a pool thread keeps a caller on the UI thread from blocking.
        return Task.Run(() => _writer.Apply(source, output, edits, cleanup, restore, ct), ct);
    }

    /// <summary>
    /// Streams the segments of every sheet of an opened workbook, in sheet order. A damaged part is reported as
    /// <see cref="FileErrorCode.Corrupted"/>, as for the other reading paths. The workbook stays open (the caller disposes it).
    /// </summary>
    /// <param name="workbook">The opened workbook; its document id is used in the locations.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="DocumentReadException">Thrown while enumerating: a part of the workbook is damaged.</exception>
    internal static async IAsyncEnumerable<TextSegment> ReadWorkbookAsync(
        XlsxWorkbook workbook, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(workbook);

        // The package is read synchronously; this keeps the method an async iterator.
        await Task.CompletedTask.ConfigureAwait(false);

        foreach (XlsxSheetInfo sheet in workbook.Sheets)
        {
            ct.ThrowIfCancellationRequested();
            foreach (TextSegment segment in Guard(ReadSheet(workbook, sheet, ct)))
            {
                yield return segment;
            }
        }
    }

    // Reads one sheet or all of them. A loaded shared string table, when given, is used instead of loading it again.
    internal static async IAsyncEnumerable<TextSegment> IterateAsync(
        DocumentSource source, int? sheetIndex, SharedStringReader? sharedStrings, [EnumeratorCancellation] CancellationToken ct)
    {
        // The package is read synchronously; this keeps the method an async iterator.
        await Task.CompletedTask.ConfigureAwait(false);

        using XlsxWorkbook workbook = XlsxWorkbook.Open(source);
        if (sharedStrings is not null)
        {
            workbook.UseSharedStrings(sharedStrings);
        }

        if (sheetIndex is int requested)
        {
            if (requested >= workbook.Sheets.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(sheetIndex), "The workbook has no sheet at this index.");
            }

            foreach (TextSegment segment in Guard(ReadSheet(workbook, workbook.Sheets[requested], ct)))
            {
                yield return segment;
            }

            yield break;
        }

        await foreach (TextSegment segment in ReadWorkbookAsync(workbook, ct).ConfigureAwait(false))
        {
            yield return segment;
        }
    }

    // A damaged part is only found while its XML streams past; map that to the expected error, once.
    // The try block holds no yield, so the catch is legal inside an iterator.
    private static IEnumerable<TextSegment> Guard(IEnumerable<TextSegment> segments)
    {
        using IEnumerator<TextSegment> enumerator = segments.GetEnumerator();
        while (true)
        {
            TextSegment current;
            try
            {
                if (!enumerator.MoveNext())
                {
                    yield break;
                }

                current = enumerator.Current;
            }
            catch (Exception ex) when (XlsxWorkbook.IsCorruption(ex))
            {
                throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid workbook.", ex);
            }

            yield return current;
        }
    }

    private static IEnumerable<TextSegment> ReadSheet(XlsxWorkbook workbook, XlsxSheetInfo sheet, CancellationToken ct)
    {
        switch (sheet.Part)
        {
            case null:
                throw new DocumentReadException(FileErrorCode.Corrupted, "A sheet of the workbook is missing.");
            case WorksheetPart worksheetPart:
                {
                    foreach (TextSegment segment in new WorksheetReader(workbook, sheet).Read(worksheetPart, ct))
                    {
                        yield return segment;
                    }

                    var partReader = new PartTextReader(workbook.DocumentId, sheet);
                    foreach (TextSegment segment in partReader.ReadWorksheetParts(worksheetPart, ct))
                    {
                        yield return segment;
                    }

                    break;
                }

            case ChartsheetPart chartsheetPart:
                {
                    var partReader = new PartTextReader(workbook.DocumentId, sheet);
                    foreach (TextSegment segment in partReader.ReadDrawings(chartsheetPart.DrawingsPart, ct))
                    {
                        yield return segment;
                    }

                    break;
                }
        }
    }
}
