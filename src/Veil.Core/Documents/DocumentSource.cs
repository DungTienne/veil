namespace Veil.Core.Documents;

/// <summary>The input of a document handler: either a file on disk or text held in memory.</summary>
public sealed class DocumentSource
{
    private const string TextDocumentId = "text";

    private DocumentSource(DocumentType type, string documentId, string? filePath, string? text)
    {
        Type = type;
        DocumentId = documentId;
        FilePath = filePath;
        Text = text;
    }

    /// <summary>The kind of document.</summary>
    public DocumentType Type { get; }

    /// <summary>
    /// Stable id used in locations. The full path for files; the fixed value <c>text</c> for in-memory text
    /// (a source holds a single text, so a constant id is enough and keeps results deterministic).
    /// </summary>
    public string DocumentId { get; }

    /// <summary>Full path of the source file, or null for in-memory text.</summary>
    public string? FilePath { get; }

    /// <summary>The in-memory text, or null for files.</summary>
    public string? Text { get; }

    /// <summary>Creates a source from a file; the type is inferred from the extension (case-insensitive).</summary>
    /// <param name="path">Path of the file.</param>
    /// <exception cref="ArgumentException">The path is empty or the extension is not supported.</exception>
    public static DocumentSource FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!TryGetType(path, out var type))
        {
            throw new ArgumentException($"Unsupported file extension '{Path.GetExtension(path)}'.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        return new DocumentSource(type, fullPath, fullPath, text: null);
    }

    /// <summary>Creates a source from in-memory text.</summary>
    /// <param name="text">The text to process.</param>
    public static DocumentSource FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new DocumentSource(DocumentType.PlainText, TextDocumentId, filePath: null, text);
    }

    /// <summary>Infers the document type from a file extension (case-insensitive).</summary>
    /// <param name="path">Path or file name.</param>
    /// <param name="type">The inferred type when the method returns true.</param>
    /// <returns>True if the extension is supported.</returns>
    public static bool TryGetType(string path, out DocumentType type)
    {
        ArgumentNullException.ThrowIfNull(path);

        var extension = Path.GetExtension(path);
        if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            type = DocumentType.Docx;
        }
        else if (string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            type = DocumentType.Xlsx;
        }
        else if (string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase))
        {
            type = DocumentType.Xls;
        }
        else
        {
            type = default;
            return false;
        }

        return true;
    }
}
