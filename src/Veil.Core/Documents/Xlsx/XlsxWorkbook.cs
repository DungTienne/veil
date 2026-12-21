using System.IO.Packaging;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// A source workbook opened read-only for reading. It owns the package, and the file stream when it was opened from a
/// file (not when the caller passed a stream), so dispose it when done.
/// Each instance is for one thread; open one per sheet to read sheets in parallel.
/// </summary>
internal sealed class XlsxWorkbook : IDisposable
{
    // Sharing violation and lock violation: another program has the file open for writing.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const string EncryptionInfoStream = "EncryptionInfo";

    private readonly Stream _stream;
    private readonly bool _ownsStream;
    private readonly SpreadsheetDocument _document;
    private SharedStringReader? _sharedStrings;
    private DateStyles? _dateStyles;

    private XlsxWorkbook(string documentId, Stream stream, bool ownsStream, SpreadsheetDocument document, WorkbookPart workbookPart)
    {
        DocumentId = documentId;
        _stream = stream;
        _ownsStream = ownsStream;
        _document = document;
        WorkbookPart = workbookPart;
        Sheets = ListSheets(workbookPart);
    }

    /// <summary>Id used in the locations of this document.</summary>
    public string DocumentId { get; }

    /// <summary>The workbook part.</summary>
    public WorkbookPart WorkbookPart { get; }

    /// <summary>The sheets in workbook order, hidden ones included.</summary>
    public IReadOnlyList<XlsxSheetInfo> Sheets { get; }

    /// <summary>The shared string table, loaded on first use.</summary>
    public SharedStringReader SharedStrings => _sharedStrings ??= SharedStringReader.Load(WorkbookPart);

    /// <summary>
    /// Uses a shared string table that was already loaded from the same workbook file, so that reading one sheet does not
    /// load the table again. Call it right after opening, before the table is first used.
    /// </summary>
    /// <param name="sharedStrings">The loaded table; it is only read.</param>
    internal void UseSharedStrings(SharedStringReader sharedStrings) => _sharedStrings = sharedStrings;

    /// <summary>The date styles, loaded on first use.</summary>
    public DateStyles DateStyles => _dateStyles ??= DateStyles.Load(WorkbookPart);

    /// <summary>Gets the file path of an xlsx source.</summary>
    /// <exception cref="ArgumentException">The source is not an xlsx file.</exception>
    public static string GetFilePath(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Type != DocumentType.Xlsx || source.FilePath is null)
        {
            throw new ArgumentException("The xlsx handler only reads .xlsx files.", nameof(source));
        }

        return source.FilePath;
    }

    /// <summary>Opens the source workbook with <c>FileAccess.Read, FileShare.Read</c>.</summary>
    /// <param name="source">An xlsx file source.</param>
    /// <exception cref="ArgumentException">The source is not an xlsx file.</exception>
    /// <exception cref="DocumentReadException">The file is encrypted, locked or damaged.</exception>
    public static XlsxWorkbook Open(DocumentSource source)
    {
        string path = GetFilePath(source);
        return Open(OpenFile(path), source.DocumentId, ownsStream: true);
    }

    /// <summary>
    /// Opens a workbook held in a stream (for example the .xlsx a converter built in memory), read-only. The workbook does
    /// not own the stream: disposing the workbook leaves it open, and the caller must keep it open and unchanged until then.
    /// </summary>
    /// <param name="content">A readable, seekable stream with the bytes of an .xlsx package; its position is not restored.</param>
    /// <param name="documentId">Id used in the locations of the workbook.</param>
    /// <exception cref="ArgumentException">The stream cannot be read and sought.</exception>
    /// <exception cref="DocumentReadException">The content is encrypted or damaged.</exception>
    public static XlsxWorkbook Open(Stream content, string documentId)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(documentId);
        if (!content.CanRead || !content.CanSeek)
        {
            throw new ArgumentException("The workbook stream must be readable and seekable.", nameof(content));
        }

        return Open(content, documentId, ownsStream: false);
    }

    /// <summary>Opens a source file with <c>FileAccess.Read, FileShare.Read</c>.</summary>
    /// <exception cref="DocumentReadException">The file is open for writing in another program.</exception>
    internal static FileStream OpenFile(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation)
        {
            throw new DocumentReadException(FileErrorCode.Locked, "The file is open in another program.", ex);
        }
    }

    // Shared by both Open overloads. A stream the workbook owns is disposed with it, and on every failure here.
    private static XlsxWorkbook Open(Stream stream, string documentId, bool ownsStream)
    {
        try
        {
            ThrowIfNotZipPackage(stream);

            // Read-only: the package never writes back to the source (conventions section 9).
            var document = SpreadsheetDocument.Open(stream, false, new OpenSettings { AutoSave = false });
            try
            {
                WorkbookPart workbookPart = document.WorkbookPart
                    ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");
                return new XlsxWorkbook(documentId, stream, ownsStream, document, workbookPart);
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }
        catch (DocumentReadException)
        {
            DisposeIfOwned(stream, ownsStream);
            throw;
        }
        catch (Exception ex) when (IsCorruption(ex))
        {
            DisposeIfOwned(stream, ownsStream);
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid workbook.", ex);
        }
        catch
        {
            DisposeIfOwned(stream, ownsStream);
            throw;
        }
    }

    private static void DisposeIfOwned(Stream stream, bool ownsStream)
    {
        if (ownsStream)
        {
            stream.Dispose();
        }
    }

    /// <summary>True for the exceptions that mean the package content is damaged, not that the code is wrong.</summary>
    public static bool IsCorruption(Exception exception) =>
        exception is OpenXmlPackageException or InvalidDataException or XmlException or FileFormatException
            or FormatException or OverflowException;

    /// <inheritdoc />
    public void Dispose()
    {
        _document.Dispose();
        DisposeIfOwned(_stream, _ownsStream);
    }

    private static void ThrowIfNotZipPackage(Stream stream)
    {
        Span<byte> signature = stackalloc byte[8];
        stream.Position = 0;
        int read = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
        stream.Position = 0;

        // An encrypted workbook is not a zip: Office wraps it in an OLE compound file with an EncryptionInfo stream.
        // Any other compound file (a renamed .xls, for instance) is a different format, not a password problem.
        if (read == signature.Length && signature.SequenceEqual(CompoundFile.Signature))
        {
            bool encrypted = CompoundFile.HasStream(stream, EncryptionInfoStream);
            stream.Position = 0;
            throw encrypted
                ? new DocumentReadException(FileErrorCode.PasswordProtected, "The file is encrypted and needs a password.")
                : new DocumentReadException(FileErrorCode.UnsupportedFormat, "The file is not an .xlsx workbook.");
        }

        // "PK" starts every zip local header (PK\x03\x04) and an empty zip (PK\x05\x06).
        if (read < 2 || signature[0] != (byte)'P' || signature[1] != (byte)'K')
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is not a valid workbook.");
        }
    }

    internal static List<XlsxSheetInfo> ListSheets(WorkbookPart workbookPart)
    {
        var sheets = new List<XlsxSheetInfo>();
        Sheets? sheetList = workbookPart.Workbook?.Sheets;
        if (sheetList is null)
        {
            return sheets;
        }

        foreach (Sheet sheet in sheetList.Elements<Sheet>())
        {
            OpenXmlPart? part = null;
            if (sheet.Id?.Value is { } relationshipId)
            {
                workbookPart.TryGetPartById(relationshipId, out part);
            }

            sheets.Add(new XlsxSheetInfo(sheets.Count, sheet.Name?.Value ?? string.Empty, part));
        }

        return sheets;
    }
}
