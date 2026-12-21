using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Writes a copy of a workbook with the approved edits applied. The source file is opened read-only and only read; its
/// bytes are copied into the output stream and the copy is edited, so the source path is never written.
/// </summary>
/// <remarks>
/// Besides the edits, the copy loses every stored copy of data that an edit could leave behind: the cached result of each
/// formula, the calculation chain, the caches of charts and pivot tables, and the shared strings that no cell uses any more.
/// </remarks>
internal sealed class XlsxWriter
{
    private readonly Func<WorkbookPart, Func<OpenXmlPart, bool>> _validatorFactory;

    /// <summary>Creates a writer that checks pivot parts with the Open XML validator.</summary>
    public XlsxWriter()
        : this(PivotCleaner.CreateValidator)
    {
    }

    /// <summary>Creates a writer with its own pivot validity check (used by tests to force the removal of pivot tables).</summary>
    /// <param name="validatorFactory">Builds the check from the workbook part of the source package.</param>
    internal XlsxWriter(Func<WorkbookPart, Func<OpenXmlPart, bool>> validatorFactory)
    {
        _validatorFactory = validatorFactory;
    }

    /// <summary>Writes the edited copy.</summary>
    /// <param name="source">The source workbook.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted, open elsewhere or damaged.</exception>
    public XlsxApplyReport Apply(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        Apply(source, output, edits, cleanup: null, ct);

    /// <summary>Writes the edited copy and applies the hidden-information rules of <paramref name="cleanup"/> to its worksheets in the same pass.</summary>
    /// <param name="source">The source workbook.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="cleanup">The rules to apply while the worksheets are written, or null to copy them as they are.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted, open elsewhere or damaged.</exception>
    public XlsxApplyReport Apply(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, CancellationToken ct) =>
        Apply(source, output, edits, cleanup, restore: null, ct);

    /// <summary>Writes the edited copy like the overload with a cleanup, and as a restore of an AI file when <paramref name="restore"/> is set.</summary>
    /// <param name="source">The source workbook.</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="cleanup">The rules to apply while the worksheets are written, or null to copy them as they are.</param>
    /// <param name="restore">Set to leave every stored copy of data alone (see <see cref="RestoreWriteMode"/>); null for an export.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The source is not an .xlsx file, the stream cannot be read, written and sought, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted, open elsewhere or damaged.</exception>
    public XlsxApplyReport Apply(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, RestoreWriteMode? restore, CancellationToken ct)
    {
        string path = XlsxWorkbook.GetFilePath(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);
        ThrowIfOutputNotUsable(output);

        ct.ThrowIfCancellationRequested();
        using FileStream input = XlsxWorkbook.OpenFile(path);
        return Apply(input, source.DocumentId, output, edits, cleanup, restore, ct);
    }

    /// <summary>Writes the edited copy of a workbook held in a stream (for example one a converter built in memory).</summary>
    /// <param name="sourceContent">Readable, seekable stream with the bytes of the source .xlsx package. It is only read, and
    /// not closed; its position is not restored. It must not be the same stream as <paramref name="output"/>.</param>
    /// <param name="documentId">Id used in the locations of the edits (the same value the extraction used).</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The streams cannot be used, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted or damaged.</exception>
    public XlsxApplyReport Apply(Stream sourceContent, string documentId, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        Apply(sourceContent, documentId, output, edits, cleanup: null, ct);

    /// <summary>Writes the edited copy of a workbook held in a stream and applies the hidden-information rules of <paramref name="cleanup"/> to its worksheets in the same pass.</summary>
    /// <param name="sourceContent">Readable, seekable stream with the bytes of the source .xlsx package. It is only read, and
    /// not closed; its position is not restored. It must not be the same stream as <paramref name="output"/>.</param>
    /// <param name="documentId">Id used in the locations of the edits (the same value the extraction used).</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="cleanup">The rules to apply while the worksheets are written, or null to copy them as they are.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The streams cannot be used, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted or damaged.</exception>
    public XlsxApplyReport Apply(
        Stream sourceContent, string documentId, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, CancellationToken ct) =>
        Apply(sourceContent, documentId, output, edits, cleanup, restore: null, ct);

    /// <summary>Writes the edited copy of a workbook held in a stream, with a cleanup and, when <paramref name="restore"/> is set, as a restore of an AI file.</summary>
    /// <param name="sourceContent">Readable, seekable stream with the bytes of the source .xlsx package; see the other overloads.</param>
    /// <param name="documentId">Id used in the locations of the edits (the same value the extraction used).</param>
    /// <param name="output">Readable, writable and seekable stream that receives the new workbook; it is not closed.</param>
    /// <param name="edits">The approved edits.</param>
    /// <param name="cleanup">The rules to apply while the worksheets are written, or null to copy them as they are.</param>
    /// <param name="restore">Set to leave every stored copy of data alone (see <see cref="RestoreWriteMode"/>); null for an export.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <exception cref="ArgumentException">The streams cannot be used, or an edit is invalid.</exception>
    /// <exception cref="DocumentReadException">The source is encrypted or damaged.</exception>
    public XlsxApplyReport Apply(
        Stream sourceContent, string documentId, Stream output, IReadOnlyList<TextEdit> edits, XlsxSheetCleanup? cleanup, RestoreWriteMode? restore, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sourceContent);
        ArgumentNullException.ThrowIfNull(documentId);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edits);
        ThrowIfOutputNotUsable(output);
        if (ReferenceEquals(sourceContent, output))
        {
            throw new ArgumentException("The output stream must not be the source stream.", nameof(output));
        }

        ct.ThrowIfCancellationRequested();
        using XlsxWorkbook workbook = XlsxWorkbook.Open(sourceContent, documentId);
        EditIndex index = EditIndex.Build(edits, workbook.DocumentId, workbook.Sheets);

        CopySource(sourceContent, output);
        var stats = new XlsxApplyStats();
        try
        {
            using var document = SpreadsheetDocument.Open(output, true, new OpenSettings { AutoSave = false });
            WorkbookPart outputWorkbook = document.WorkbookPart
                ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");
            Rewrite(workbook, outputWorkbook, index, cleanup, restore, stats, ct);
        }
        catch (Exception ex) when (XlsxWorkbook.IsCorruption(ex))
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged or is not a valid workbook.", ex);
        }

        output.Flush();
        output.Position = 0;
        return stats.ToReport();
    }

    internal static void CopySource(string path, Stream output)
    {
        // A second read-only handle: the copy is made from the file, the package of the workbook is for reading elements.
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        CopySource(input, output);
    }

    // The package of the workbook reads the source stream by seeking before every read, so copying it whole in between is safe.
    internal static void CopySource(Stream input, Stream output)
    {
        input.Position = 0;
        output.Position = 0;
        output.SetLength(0);
        input.CopyTo(output);
        output.Flush();
        output.Position = 0;
    }

    private static void ThrowIfOutputNotUsable(Stream output)
    {
        if (!output.CanRead || !output.CanWrite || !output.CanSeek)
        {
            throw new ArgumentException("The output stream must be readable, writable and seekable.", nameof(output));
        }
    }

    private void Rewrite(
        XlsxWorkbook workbook,
        WorkbookPart outputWorkbook,
        EditIndex index,
        XlsxSheetCleanup? cleanup,
        RestoreWriteMode? restore,
        XlsxApplyStats stats,
        CancellationToken ct)
    {
        List<XlsxSheetInfo> outputSheets = XlsxWorkbook.ListSheets(outputWorkbook);
        if (outputSheets.Count != workbook.Sheets.Count)
        {
            throw new DocumentReadException(FileErrorCode.Corrupted, "The workbook changed while it was copied.");
        }

        var sharedStrings = new SharedStringEdits(workbook.SharedStrings.Count);
        TablePlans tables = TablePlans.Build(workbook, index);
        for (int i = 0; i < workbook.Sheets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            RewriteSheet(workbook, workbook.Sheets[i], outputSheets[i], index.ForSheet(i), sharedStrings, tables, cleanup, restore, stats, ct);
        }

        index.ThrowIfAnyUnconsumed();
        tables.ApplyToOutput(outputWorkbook, outputSheets);

        if (sharedStrings.NeedsRewrite
            && workbook.WorkbookPart.SharedStringTablePart is { } sourceTable
            && outputWorkbook.SharedStringTablePart is { } outputTable)
        {
            sharedStrings.Rewrite(sourceTable, outputTable, ct);
        }

        if (restore is not null)
        {
            // A restore leaves the caches of pivot tables and charts, the cached values of external links and the calculation chain
            // as the AI file has them. Excel has to calculate on opening only when a stale stored result was dropped (see
            // WorksheetWriter) or a code was written back as a number or a date, which formulas may depend on; the chain stays
            // valid because no formula was added or removed.
            if (stats.DroppedFormulaResults > 0 || stats.RestoredNumbers > 0)
            {
                Workbook restored = outputWorkbook.Workbook ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");
                (restored.CalculationProperties ??= new CalculationProperties()).FullCalculationOnLoad = true;
                restored.Save();
            }

            return;
        }

        new PivotCleaner(stats, _validatorFactory(workbook.WorkbookPart)).Clean(outputWorkbook, outputSheets);
        ExternalLinkCleaner.Clean(outputWorkbook, stats);

        // Every stored formula result was dropped, so Excel has to calculate them when the file opens.
        Workbook workbookElement = outputWorkbook.Workbook ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no workbook.");
        CalculationProperties calculation = workbookElement.CalculationProperties ?? (workbookElement.CalculationProperties = new CalculationProperties());
        calculation.FullCalculationOnLoad = true;
        workbookElement.Save();
        if (outputWorkbook.CalculationChainPart is { } chain)
        {
            outputWorkbook.DeletePart(chain);
        }
    }

    private static void RewriteSheet(
        XlsxWorkbook workbook,
        XlsxSheetInfo source,
        XlsxSheetInfo output,
        SheetEdits? edits,
        SharedStringEdits sharedStrings,
        TablePlans tables,
        XlsxSheetCleanup? cleanup,
        RestoreWriteMode? restore,
        XlsxApplyStats stats,
        CancellationToken ct)
    {
        var partWriter = new PartTextWriter(edits, stats, keepCaches: restore is not null);
        switch (source.Part)
        {
            case null:
                throw new DocumentReadException(FileErrorCode.Corrupted, "A sheet of the workbook is missing.");
            case WorksheetPart sourceSheet when output.Part is WorksheetPart outputSheet:
                {
                    var writer = new WorksheetWriter(workbook, source.Index, edits, sharedStrings, tables, cleanup, restore);
                    writer.Rewrite(sourceSheet, outputSheet, ct);
                    stats.ShownRowsAndColumns += writer.ShownCount;
                    stats.DroppedFormulaResults += writer.DroppedResultCount;
                    stats.RestoredNumbers += writer.RestoredNumberCount;

                    partWriter.WriteWorksheetParts(outputSheet, ct);
                    break;
                }

            case ChartsheetPart when output.Part is ChartsheetPart outputChartsheet:
                partWriter.WriteDrawings(outputChartsheet.DrawingsPart, ct);
                break;
            default:
                throw new DocumentReadException(FileErrorCode.Corrupted, "The workbook changed while it was copied.");
        }
    }
}
