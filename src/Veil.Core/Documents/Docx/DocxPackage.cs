using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents.Xlsx;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// A source document opened read-only for reading. It owns the file stream and the package, so dispose it when done.
/// Each instance is for one thread.
/// </summary>
internal sealed class DocxPackage : IDisposable
{
    // Sharing violation and lock violation: another program has the file open for writing.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const string EncryptionInfoStream = "EncryptionInfo";

    private readonly FileStream _stream;
    private readonly WordprocessingDocument _document;

    private DocxPackage(string documentId, FileStream stream, WordprocessingDocument document, MainDocumentPart mainPart)
    {
        DocumentId = documentId;
        _stream = stream;
        _document = document;
        MainPart = mainPart;
    }

    /// <summary>Id used in the locations of this document.</summary>
    public string DocumentId { get; }

    /// <summary>The main document part.</summary>
    public MainDocumentPart MainPart { get; }

    /// <summary>Gets the file path of a docx source.</summary>
    /// <exception cref="ArgumentException">The source is not a docx file.</exception>
    public static string GetFilePath(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Type != DocumentType.Docx || source.FilePath is null)
        {
            throw new ArgumentException("The docx handler only reads .docx files.", nameof(source));
        }

        return source.FilePath;
    }

    /// <summary>Opens the source document with <c>FileAccess.Read, FileShare.Read</c>.</summary>
    /// <param name="source">A docx file source.</param>
    /// <exception cref="ArgumentException">The source is not a docx file.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, locked, of another format or damaged.</exception>
    public static DocxPackage Open(DocumentSource source)
    {
        string path = GetFilePath(source);

        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation)
        {
            throw new DocumentReadException(FileErrorCode.Locked, "The file is open in another program.", ex);
        }

        try
        {
            ThrowIfNotZipPackage(stream);

            // Read-only: the package never writes back to the source (conventions section 9).
            var document = WordprocessingDocument.Open(stream, false, new OpenSettings { AutoSave = false });
            try
            {
                MainDocumentPart mainPart = document.MainDocumentPart
                    ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no document.");
                return new DocxPackage(source.DocumentId, stream, document, mainPart);
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }
        catch (DocumentReadException)
        {
            stream.Dispose();
            throw;
        }
        catch (Exception ex) when (IsCorruption(ex))
        {
            stream.Dispose();
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid document.", ex);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>True for the exceptions that mean the package content is damaged, not that the code is wrong.</summary>
    /// <param name="exception">The exception.</param>
    public static bool IsCorruption(Exception exception) => XlsxWorkbook.IsCorruption(exception);

    /// <inheritdoc />
    public void Dispose()
    {
        _document.Dispose();
        _stream.Dispose();
    }

    private static void ThrowIfNotZipPackage(FileStream stream)
    {
        Span<byte> signature = stackalloc byte[8];
        int read = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
        stream.Position = 0;

        // An encrypted document is not a zip: Office wraps it in an OLE compound file with an EncryptionInfo stream.
        // Any other compound file (a renamed .doc, for instance) is a different format, not a password problem.
        if (read == signature.Length && signature.SequenceEqual(CompoundFile.Signature))
        {
            bool encrypted = CompoundFile.HasStream(stream, EncryptionInfoStream);
            stream.Position = 0;
            throw encrypted
                ? new DocumentReadException(FileErrorCode.PasswordProtected, "The file is encrypted and needs a password.")
                : new DocumentReadException(FileErrorCode.UnsupportedFormat, "The file is not a .docx document.");
        }

        // "PK" starts every zip local header (PK\x03\x04) and an empty zip (PK\x05\x06).
        if (read < 2 || signature[0] != (byte)'P' || signature[1] != (byte)'K')
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is not a valid document.");
        }
    }
}
