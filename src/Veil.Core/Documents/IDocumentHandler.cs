using Veil.Core.Model;

namespace Veil.Core.Documents;

/// <summary>Reads text out of a document and writes an edited copy of it.</summary>
/// <remarks>
/// The source document must never be modified. Implementations open the source file only with
/// <c>FileAccess.Read, FileShare.Read</c> and never receive a path to write to.
/// </remarks>
public interface IDocumentHandler
{
    /// <summary>The document type this handler supports.</summary>
    DocumentType Type { get; }

    /// <summary>Streams the text segments of the document.</summary>
    /// <param name="source">The document to read.</param>
    /// <param name="ct">Cancels the operation.</param>
    IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, CancellationToken ct);

    /// <summary>Writes a copy of the document with the approved edits applied.</summary>
    /// <param name="source">The document to read.</param>
    /// <param name="output">Stream that receives the new document (owned and disposed by the caller).</param>
    /// <param name="edits">The approved replacements.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct);
}
