using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// Reads the text of a Word document (.docx) paragraph by paragraph, and writes an edited copy. It reads the body, tables, headers and footers, footnotes and
/// endnotes, comments, text boxes, content controls, the glossary, field codes, hyperlink targets and tooltips, alternative
/// text of drawings, and the text of charts, SmartArt graphics and custom XML. Hidden text, inserted text and deleted
/// text (tracked changes, reported on its own) are included.
/// </summary>
/// <remarks>
/// <para>
/// Every call opens its own read-only package (<c>FileAccess.Read, FileShare.Read</c>). The main document is streamed,
/// never loaded whole: one paragraph or one table row at a time. Where each text lives is described on
/// <see cref="DocxLocation"/>; the segments come in this order: body, headers and footers, footnotes, endnotes, comments,
/// glossary, charts, SmartArt, custom XML.
/// </para>
/// <para>
/// <see cref="ApplyAsync"/> writes a copy with the approved edits: every tracked change accepted, the formatting of the
/// first run kept for an edit that spans several runs, and no stored copy of an edited text left behind (chart caches and
/// embedded chart workbooks, embedded OLE objects, text-box copies, the drawing of a SmartArt graphic). The source file
/// is only read.
/// </para>
/// </remarks>
public sealed class DocxHandler : IDocumentHandler
{
    /// <inheritdoc />
    public DocumentType Type => DocumentType.Docx;

    /// <summary>Streams the segments of the document.</summary>
    /// <param name="source">A .docx file.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not a .docx file.</exception>
    /// <exception cref="DocumentReadException">
    /// Thrown while enumerating: the file is encrypted (<see cref="FileErrorCode.PasswordProtected"/>), open elsewhere
    /// (<see cref="FileErrorCode.Locked"/>), another format (<see cref="FileErrorCode.UnsupportedFormat"/>) or damaged
    /// (<see cref="FileErrorCode.Corrupted"/>).
    /// </exception>
    public IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct)
    {
        DocxPackage.GetFilePath(source);

        // Validation happens here, not inside the iterator, so a bad source fails at the call.
        return IterateAsync(source, ct);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The output stream must be readable, writable and seekable (a file stream opened for read/write, or a memory stream);
    /// it is not closed. Use <see cref="ApplyWithReportAsync"/> to also get the report of what was changed besides the edits.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The source is not a .docx file, the stream cannot be read, written and sought, or an edit does not point at text of
    /// the document, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    public Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, ct);

    /// <summary>
    /// Writes the edited copy of the document: the approved edits applied, every tracked change accepted, and no stored copy
    /// of an edited text left (chart caches and embedded chart workbooks, embedded OLE objects, text-box copies, the drawing
    /// of a SmartArt graphic).
    /// </summary>
    /// <param name="source">The source document; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new document (owned by the caller).</param>
    /// <param name="edits">The approved replacements. An edit on tracked deleted text is checked but has no effect: that text is removed.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The facts the batch report needs: tracked changes accepted, charts, embedded objects removed.</returns>
    /// <remarks>
    /// When several hyperlinks share one relationship, an edit of the target of one changes the target of all of them. A
    /// tracked deletion of a paragraph mark does not merge the two paragraphs. Both are known limitations.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The source is not a .docx file, the stream cannot be read, written and sought, or an edit does not point at text of
    /// the document, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    public Task<DocxApplyReport> ApplyWithReportAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        ApplyWithReportAsync(source, output, edits, restore: null, ct);

    /// <summary>
    /// Writes the edited copy like <see cref="ApplyWithReportAsync(DocumentSource, Stream, IReadOnlyList{TextEdit}, CancellationToken)"/>,
    /// and, as a restore of a file the AI returned, can leave everything as the file has it except the text of the codes: the tracked changes
    /// of the AI stay for the user to review (the codes inside inserted and deleted text are replaced like any other), and so do the embedded
    /// objects, the charts with their caches and the hyperlink targets. The copies of an edited text in compatibility blocks get the
    /// same replacement, and nothing is removed.
    /// </summary>
    /// <param name="source">The source document; it is only read.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new document (owned by the caller).</param>
    /// <param name="edits">The approved replacements.</param>
    /// <param name="restore">Set for a restore; null for an export, which accepts every tracked change and removes the stored copies.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The facts the batch report needs; a restore accepts and removes nothing, so nothing is counted.</returns>
    /// <exception cref="ArgumentException">
    /// The source is not a .docx file, the stream cannot be read, written and sought, or an edit does not point at text of
    /// the document, lies outside its text or overlaps another. The content of the output is then undefined.
    /// </exception>
    /// <exception cref="DocumentReadException">The file is encrypted, open elsewhere or damaged.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API next to ApplyAsync so callers hold one handler.")]
    internal Task<DocxApplyReport> ApplyWithReportAsync(
        DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, RestoreWriteMode? restore, CancellationToken ct)
    {
        DocxPackage.GetFilePath(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);

        // The package is read and written synchronously; a pool thread keeps a caller on the UI thread from blocking.
        return Task.Run(() => DocxWriter.Apply(source, output, edits, restore is not null, ct), ct);
    }

    private static async IAsyncEnumerable<TextSegment> IterateAsync(DocumentSource source, [EnumeratorCancellation] CancellationToken ct)
    {
        // The package is read synchronously; this keeps the method an async iterator.
        await Task.CompletedTask.ConfigureAwait(false);

        using DocxPackage package = DocxPackage.Open(source);
        foreach (TextSegment segment in Guard(DocxTextReader.Read(package, ct)))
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
            catch (Exception ex) when (DocxPackage.IsCorruption(ex))
            {
                throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid document.", ex);
            }

            yield return current;
        }
    }
}
