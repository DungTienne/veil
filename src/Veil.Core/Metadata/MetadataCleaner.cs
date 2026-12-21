using System.Diagnostics.CodeAnalysis;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;

namespace Veil.Core.Metadata;

/// <summary>
/// Removes hidden information from an exported file: the author, the company, comments, the preview picture, the paths of
/// the author's machine, the dates and the like, as far as the options say. It runs after the handler has written the
/// file, on the stream of the new file; the source file is never touched. See <see cref="MetadataOptions"/> and
/// <see cref="MetadataReport"/>.
/// </summary>
/// <remarks>
/// The cleaner never writes a value it removes anywhere: not in the report, not in an exception message.
/// </remarks>
public sealed class MetadataCleaner
{
    /// <summary>Cleans the package in the stream, in place.</summary>
    /// <param name="package">Readable, writable and seekable stream with the exported file; it is not closed and is left at the start.</param>
    /// <param name="type">The type of the file; a .xls export is a .xlsx package, so <see cref="DocumentType.Xls"/> is handled like <see cref="DocumentType.Xlsx"/>. Plain text has nothing hidden.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>How many items were removed, per group.</returns>
    /// <exception cref="ArgumentException">The stream cannot be read, written and sought.</exception>
    /// <exception cref="DocumentReadException">The package is damaged (<see cref="FileErrorCode.Corrupted"/>).</exception>
    public Task<MetadataReport> CleanAsync(Stream package, DocumentType type, MetadataOptions options, CancellationToken ct) =>
        CleanAsync(package, type, options, shownByWriter: null, ct);

    /// <summary>Cleans the package in the stream, in place, after a writer that already applied the rules of the worksheets.</summary>
    /// <param name="package">Readable, writable and seekable stream with the exported file; it is not closed and is left at the start.</param>
    /// <param name="type">The type of the file; a .xls export is a .xlsx package, so <see cref="DocumentType.Xls"/> is handled like <see cref="DocumentType.Xlsx"/>. Plain text has nothing hidden.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="shownByWriter">
    /// Null when the worksheets of a workbook are still as the writer left them: the cleaner then rewrites each
    /// of them. A number when the writer already applied the rules of the worksheets (the printer links dropped and, if
    /// <see cref="MetadataOptions.UnhideSheets"/> is on, the hidden rows and columns shown) while it wrote them: the cleaner
    /// then leaves the worksheets alone (a worksheet whose notes were removed, and chart sheets, still go through the
    /// rewrite) and adds this many to <see cref="MetadataCategory.HiddenSheets"/>, the number of rows and columns the writer
    /// showed, so the report is the same as when the cleaner does it all. It has no effect on other file types.
    /// </param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>How many items were removed, per group.</returns>
    /// <exception cref="ArgumentException">The stream cannot be read, written and sought.</exception>
    /// <exception cref="DocumentReadException">The package is damaged (<see cref="FileErrorCode.Corrupted"/>).</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API like the handlers, so callers hold one cleaner.")]
    public Task<MetadataReport> CleanAsync(Stream package, DocumentType type, MetadataOptions options, int? shownByWriter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);
        if (!package.CanRead || !package.CanWrite || !package.CanSeek)
        {
            throw new ArgumentException("The package stream must be readable, writable and seekable.", nameof(package));
        }

        if (type == DocumentType.PlainText)
        {
            return Task.FromResult(MetadataReport.Empty);
        }

        // The package is read and written synchronously; a pool thread keeps a caller on the UI thread from blocking.
        return Task.Run(() => Clean(package, type, options, shownByWriter, ct), ct);
    }

    private static MetadataReport Clean(Stream stream, DocumentType type, MetadataOptions options, int? shownByWriter, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var tally = new MetadataTally();
        stream.Position = 0;
        try
        {
            var settings = new OpenSettings { AutoSave = false };
            if (type == DocumentType.Docx)
            {
                using var document = WordprocessingDocument.Open(stream, true, settings);
                PackagePropertiesCleaner.Clean(document, options, tally);
                DocxMetadataCleaner.Clean(document, options, tally, ct);
            }
            else
            {
                using var workbook = SpreadsheetDocument.Open(stream, true, settings);
                PackagePropertiesCleaner.Clean(workbook, options, tally);
                XlsxMetadataCleaner.Clean(workbook, options, tally, shownByWriter, ct);
            }
        }
        catch (Exception ex) when (DocxPackage.IsCorruption(ex))
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid document.", ex);
        }

        stream.Flush();
        stream.Position = 0;
        return tally.ToReport();
    }
}
