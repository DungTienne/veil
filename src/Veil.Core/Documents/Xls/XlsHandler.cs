using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xls;

/// <summary>
/// Reads the text of a legacy Excel workbook (.xls) and writes an edited copy of it as an .xlsx workbook.
/// </summary>
/// <remarks>
/// <para>
/// The file is converted in memory to an .xlsx package (see <see cref="XlsLostContent"/> for what does not come over), and
/// the xlsx reading and writing code does the rest, so segments carry an <see cref="XlsxLocation"/> whose document id is
/// the path of the .xls file. The output of <see cref="ApplyAsync"/> is always an .xlsx file, never an .xls.
/// </para>
/// <para>
/// There is no per-sheet reading API (as <see cref="XlsxHandler.ExtractSheetAsync"/> has): every call converts the whole
/// workbook, and an .xls file holds at most 65,536 rows by 256 columns, so it is read in one pass. The metadata of the
/// .xls file (author, company) is not copied to the output.
/// </para>
/// <para>The source file is only read, with <c>FileAccess.Read, FileShare.Read</c>.</para>
/// </remarks>
public sealed class XlsHandler : IDocumentHandler
{
    private readonly XlsxWriter _writer = new();

    /// <inheritdoc />
    public DocumentType Type => DocumentType.Xls;

    /// <summary>Streams the segments of every sheet, hidden ones included, in sheet order.</summary>
    /// <param name="source">An .xls file.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xls file.</exception>
    /// <exception cref="DocumentReadException">
    /// Thrown while enumerating: the file needs a password (<see cref="FileErrorCode.PasswordProtected"/>), is open elsewhere
    /// (<see cref="FileErrorCode.Locked"/>), is another format (<see cref="FileErrorCode.UnsupportedFormat"/>) or is damaged
    /// (<see cref="FileErrorCode.Corrupted"/>).
    /// </exception>
    public IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct)
    {
        string path = GetFilePath(source);

        // Validation happens here, not inside the iterator, so a bad source fails at the call.
        return IterateAsync(path, source.DocumentId, ct);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The output is an .xlsx workbook, so the caller names the file accordingly. The stream must be readable, writable and
    /// seekable (a file stream opened for read/write, or a memory stream); it is not closed. Use
    /// <see cref="ApplyWithReportAsync"/> to also learn what the copy lost.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The source is not an .xls file, the stream cannot be read, written and sought, or an edit does not point at text of the
    /// workbook, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file needs a password, is open elsewhere, is another format or is damaged.</exception>
    public async Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct)
    {
        _ = await ApplyWithReportAsync(source, output, edits, ct).ConfigureAwait(false);
    }

    /// <summary>Writes the edited copy of the workbook as .xlsx and reports what the copy does not keep.</summary>
    /// <param name="source">The source .xls file; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new .xlsx workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements, found by <see cref="ExtractAsync"/>.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The parts of the .xls file that are not in the copy.</returns>
    /// <exception cref="ArgumentException">
    /// The source is not an .xls file, the stream cannot be read, written and sought, or an edit does not point at text of the
    /// workbook, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file needs a password, is open elsewhere, is another format or is damaged.</exception>
    public Task<XlsApplyReport> ApplyWithReportAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, cleanup: null, ct);

    /// <summary>
    /// Writes the edited copy like <see cref="ApplyWithReportAsync(DocumentSource, Stream, IReadOnlyList{TextEdit}, CancellationToken)"/>,
    /// and applies the hidden-information rules of <paramref name="cleanup"/> to the worksheets in the same pass, so the
    /// metadata step does not have to write them again.
    /// </summary>
    /// <param name="source">The source .xls file; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new .xlsx workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements, found by <see cref="ExtractAsync"/>.</param>
    /// <param name="cleanup">The rules to apply to the worksheets, or null to copy them as they are.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The parts of the .xls file that are not in the copy, with the count of the rows and columns that were shown.</returns>
    /// <exception cref="ArgumentException">The source is not an .xls file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The file needs a password, is open elsewhere, is another format or is damaged.</exception>
    internal Task<XlsApplyReport> ApplyWithReportAsync(
        DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, cleanup, restore: null, ct);

    /// <summary>
    /// Writes the edited copy like the overload with a cleanup, and as a restore of an AI file when <paramref name="restore"/> is set (see
    /// <see cref="XlsxHandler"/>). The .xls file is converted to .xlsx first; the rules apply to the converted workbook.
    /// </summary>
    /// <param name="source">The source .xls file; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new .xlsx workbook (owned by the caller).</param>
    /// <param name="edits">The approved replacements, found by <see cref="ExtractAsync"/>.</param>
    /// <param name="cleanup">The rules to apply to the worksheets, or null to copy them as they are.</param>
    /// <param name="restore">Set for a restore; null for an export.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The parts of the .xls file that are not in the copy.</returns>
    /// <exception cref="ArgumentException">The source is not an .xls file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The file needs a password, is open elsewhere, is another format or is damaged.</exception>
    internal Task<XlsApplyReport> ApplyWithReportAsync(
        DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, RestoreWriteMode? restore, CancellationToken ct)
    {
        string path = GetFilePath(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);
        if (!output.CanRead || !output.CanWrite || !output.CanSeek)
        {
            throw new ArgumentException("The output stream must be readable, writable and seekable.", nameof(output));
        }

        // The file is read and written synchronously; a pool thread keeps a caller on the UI thread from blocking.
        return Task.Run(() => Apply(path, source.DocumentId, output, edits, cleanup, restore, ct), ct);
    }

    /// <summary>
    /// Scans the records of the .xls file for what the .xlsx copy does not keep (formulas, comments, drawings, hyperlinks,
    /// data validation, names, chart sheets, macros), so a caller can tell the user before the file is written.
    /// </summary>
    /// <param name="source">An .xls file.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The counts; <see cref="XlsLostContent.IsKnown"/> is false when the file could not be scanned (damaged, encrypted or an old format).</returns>
    /// <exception cref="ArgumentException">The source is not an .xls file.</exception>
    /// <exception cref="DocumentReadException">The file is open in another program (<see cref="FileErrorCode.Locked"/>).</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ExtractAsync so callers hold one handler.")]
    public Task<XlsLostContent> InspectAsync(DocumentSource source, CancellationToken ct)
    {
        string path = GetFilePath(source);
        return Task.Run(
            () =>
            {
                ct.ThrowIfCancellationRequested();
                using FileStream input = XlsxWorkbook.OpenFile(path);
                return BiffContentScanner.Scan(input);
            },
            ct);
    }

    private static string GetFilePath(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Type != DocumentType.Xls || source.FilePath is null)
        {
            throw new ArgumentException("The xls handler only reads .xls files.", nameof(source));
        }

        return source.FilePath;
    }

    private static async IAsyncEnumerable<TextSegment> IterateAsync(
        string path, string documentId, [EnumeratorCancellation] CancellationToken ct)
    {
        // The conversion is the heavy part; a pool thread keeps the first MoveNext off the caller's thread.
        using MemoryStream xlsx = await Task.Run(() => ConvertFile(path, scan: false, ct).Xlsx, ct).ConfigureAwait(false);
        using XlsxWorkbook workbook = XlsxWorkbook.Open(xlsx, documentId);
        await foreach (TextSegment segment in XlsxHandler.ReadWorkbookAsync(workbook, ct).ConfigureAwait(false))
        {
            yield return segment;
        }
    }

    // Opens the file read-only and converts it; the records are scanned too while the file is open, when asked.
    private static (MemoryStream Xlsx, XlsLostContent? Lost) ConvertFile(string path, bool scan, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using FileStream input = XlsxWorkbook.OpenFile(path);
        MemoryStream xlsx = XlsToXlsxConverter.Convert(input, ct);
        return (xlsx, scan ? BiffContentScanner.Scan(input) : null);
    }

    private XlsApplyReport Apply(
        string path, string documentId, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, RestoreWriteMode? restore, CancellationToken ct)
    {
        (MemoryStream xlsx, XlsLostContent? lost) = ConvertFile(path, scan: true, ct);
        using MemoryStream owned = xlsx;

        // The same conversion as in ExtractAsync, so the locations of the edits point at the same cells.
        XlsxApplyReport written = _writer.Apply(xlsx, documentId, output, edits, cleanup, restore, ct);
        return new XlsApplyReport(lost ?? XlsLostContent.Unknown, written.ShownRowsAndColumns);
    }
}
