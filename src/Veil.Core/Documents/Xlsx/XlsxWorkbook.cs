using System.IO.Packaging;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// A source workbook opened read-only for reading. It owns the file stream and the package, so dispose it when done.
/// Each instance is for one thread; open one per sheet to read sheets in parallel.
/// </summary>
internal sealed class XlsxWorkbook : IDisposable
{
    // Sharing violation and lock violation: another program has the file open for writing.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const string EncryptionInfoStream = "EncryptionInfo";

    private readonly FileStream _stream;
    private readonly SpreadsheetDocument _document;
    private SharedStringReader? _sharedStrings;
    private DateStyles? _dateStyles;

    private XlsxWorkbook(string documentId, FileStream stream, SpreadsheetDocument document, WorkbookPart workbookPart)
    {
        DocumentId = documentId;
        _stream = stream;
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
            var document = SpreadsheetDocument.Open(stream, false, new OpenSettings { AutoSave = false });
            try
            {
                WorkbookPart workbookPart = document.WorkbookPart
                    ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");
                return new XlsxWorkbook(source.DocumentId, stream, document, workbookPart);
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
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid workbook.", ex);
        }
        catch
        {
            stream.Dispose();
            throw;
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
        _stream.Dispose();
    }

    private static void ThrowIfNotZipPackage(FileStream stream)
    {
        Span<byte> signature = stackalloc byte[8];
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
