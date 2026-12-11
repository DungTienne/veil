using System.Runtime.CompilerServices;
using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Documents.PlainText;

/// <summary>
/// Reads plain text held in memory as one segment per non-blank line, and writes it back with edits applied.
/// The original line breaks (<c>\r\n</c>, <c>\n</c> or <c>\r</c>) are kept as they are.
/// </summary>
public sealed class PlainTextHandler : IDocumentHandler
{
    // No BOM: the output is raw text that may be pasted or saved by the caller.
    private static readonly UTF8Encoding _utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <inheritdoc />
    public DocumentType Type => DocumentType.PlainText;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The source does not hold in-memory text.</exception>
    public IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct)
    {
        string text = GetText(source);

        // Validation happens here, not inside the iterator, so a bad source fails at the call.
        return IterateAsync(source.DocumentId, text, ct);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The source does not hold in-memory text, or an edit is outside its line or overlaps another.</exception>
    public async Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct)
    {
        string text = GetText(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);
        ct.ThrowIfCancellationRequested();

        string result = PlainTextDocument.Apply(text, edits, spans: null);
        await output.WriteAsync(_utf8NoBom.GetBytes(result), ct).ConfigureAwait(false);
        await output.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string GetText(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Type != DocumentType.PlainText || source.Text is null)
        {
            throw new ArgumentException("The plain text handler only reads in-memory text.", nameof(source));
        }

        return source.Text;
    }

    private static async IAsyncEnumerable<TextSegment> IterateAsync(
        string documentId, string text, [EnumeratorCancellation] CancellationToken ct)
    {
        // The text is already in memory, so there is nothing to await; this keeps the method an async iterator.
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (LineSpan line in PlainTextDocument.Lines(text))
        {
            ct.ThrowIfCancellationRequested();
            if (line.Length == 0)
            {
                continue;
            }

            yield return new TextSegment(new TextLocation(documentId, line.Index), text.Substring(line.Start, line.Length));
        }
    }
}
