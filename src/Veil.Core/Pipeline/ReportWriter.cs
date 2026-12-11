using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.Core.Pipeline;

/// <summary>
/// Writes the batch report (F20) as an .xlsx file with three sheets: the summary, one row per file and one row per replaced
/// place. The rows are streamed with <see cref="OpenXmlWriter"/>, so a report with tens of thousands of places costs little
/// memory. The report holds no value found in a document (see <see cref="JobReport"/>), so neither does the file.
/// </summary>
/// <remarks>
/// Every text is written as an inline string, never as a formula, so a text that starts with <c>=</c>, <c>+</c>, <c>-</c> or
/// <c>@</c> (a file name, say) is shown as text and never run by Excel. The file is written to a hidden temporary file in the
/// folder of the report and moved to its name when it is complete, so a failure or a cancel leaves no partial report.
/// </remarks>
public sealed class ReportWriter
{
    private const int CancellationCheckInterval = 256;
    private const int MaxSheetNameLength = 31;

    // Indexes of the cell formats of the stylesheet below.
    private const uint StyleNormal = 0;
    private const uint StyleBold = 1;
    private const uint StyleDecimal = 2;

    private const string WarningSeparator = "; ";
    private const double BytesPerKilobyte = 1024;

    /// <summary>Writes the report to a file; an existing file with the same name is replaced.</summary>
    /// <param name="report">The report.</param>
    /// <param name="path">Full path of the .xlsx file; the folder is created when it is missing.</param>
    /// <param name="text">The texts of the report.</param>
    /// <param name="ct">Cancels the write; the temporary file is removed.</param>
    /// <exception cref="OperationCanceledException">The write was cancelled.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance API like the handlers, so callers hold one writer.")]
    public Task WriteAsync(JobReport report, string path, IReportText text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        // The package is built on a pool thread like the document handlers, so the caller (often the UI thread) stays free.
        return Task.Run(
            () => AtomicFile.WriteAsync(
                path,
                (stream, token) =>
                {
                    WriteWorkbook(report, stream, text, token);
                    return Task.CompletedTask;
                },
                ct),
            ct);
    }

    private static void WriteWorkbook(JobReport report, Stream stream, IReportText text, CancellationToken ct)
    {
        using var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook);
        WorkbookPart workbookPart = document.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();
        workbookPart.AddNewPart<WorkbookStylesPart>().Stylesheet = CreateStylesheet();
        Sheets sheets = workbookPart.Workbook.AppendChild(new Sheets());

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddSheet(workbookPart, sheets, usedNames, 1, text.Label(ReportLabel.SummarySheet), writer => WriteSummary(writer, report, text, ct));
        AddSheet(workbookPart, sheets, usedNames, 2, text.Label(ReportLabel.FilesSheet), writer => WriteFiles(writer, report, text, ct));
        AddSheet(workbookPart, sheets, usedNames, 3, text.Label(ReportLabel.LocationsSheet), writer => WriteLocations(writer, report, text, ct));
    }

    private static void AddSheet(
        WorkbookPart workbookPart,
        Sheets sheets,
        HashSet<string> usedNames,
        uint sheetId,
        string name,
        Action<SheetWriter> write)
    {
        WorksheetPart worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        using (var xml = OpenXmlWriter.Create(worksheetPart))
        {
            write(new SheetWriter(xml));
        }

        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(worksheetPart),
            SheetId = sheetId,
            Name = UniqueSheetName(name, usedNames),
        });
    }

    // Excel refuses a sheet name over 31 characters, with one of []:*?/\ or that is used twice (any case).
    private static string UniqueSheetName(string name, HashSet<string> usedNames)
    {
        var builder = new StringBuilder(MaxSheetNameLength);
        foreach (char character in name)
        {
            if (builder.Length == MaxSheetNameLength)
            {
                break;
            }

            builder.Append(character is '[' or ']' or ':' or '*' or '?' or '/' or '\\' ? ' ' : character);
        }

        string candidate = builder.ToString().Trim().Trim('\'');
        if (candidate.Length == 0)
        {
            candidate = "Sheet";
        }

        string unique = candidate;
        for (int number = 2; !usedNames.Add(unique); number++)
        {
            string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
            unique = candidate[..Math.Min(candidate.Length, MaxSheetNameLength - suffix.Length)] + suffix;
        }

        return unique;
    }

    private static Stylesheet CreateStylesheet() =>
        new(
            new Fonts(
                new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" }))
            { Count = 2 },
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }))
            { Count = 2 },
            new Borders(new Border()) { Count = 1 },
            new CellStyleFormats(new CellFormat()) { Count = 1 },
            new CellFormats(
                new CellFormat(),
                new CellFormat { FontId = 1, ApplyFont = true },

                // Built-in format 2 is 0.00.
                new CellFormat { NumberFormatId = 2, ApplyNumberFormat = true })
            { Count = 3 });

    // ---- sheets ----

    private static void WriteSummary(SheetWriter sheet, JobReport report, IReportText text, CancellationToken ct)
    {
        sheet.Start(frozenHeader: false, 44, 22, 22);

        sheet.Row(ct).Text(text.Label(ReportLabel.Title), StyleBold);
        sheet.EmptyRow();
        SummaryRow(sheet, text, ReportLabel.CreatedAt, report.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), ct);
        SummaryRow(sheet, text, ReportLabel.Profile, report.ProfileName, ct);
        sheet.Row(ct).Text(text.Label(ReportLabel.DurationSeconds)).Number(report.Duration.TotalSeconds, StyleDecimal);
        SummaryRow(sheet, text, ReportLabel.FileCount, report.FileCount, ct);
        SummaryRow(sheet, text, ReportLabel.ExportedCount, report.ExportedCount, ct);
        SummaryRow(sheet, text, ReportLabel.FailedCount, report.FailedCount, ct);
        SummaryRow(sheet, text, ReportLabel.CancelledCount, report.CancelledCount, ct);
        SummaryRow(sheet, text, ReportLabel.DistinctValues, report.TotalDistinctValues, ct);
        SummaryRow(sheet, text, ReportLabel.Replacements, report.TotalReplacements, ct);
        SummaryRow(sheet, text, ReportLabel.MetadataRemoved, report.MetadataRemovedTotal, ct);

        WriteKindSection(sheet, report, text, ct);
        WriteMetadataSection(sheet, report, text, ct);
        if (report.Warnings.Count > 0)
        {
            sheet.EmptyRow();
            sheet.Row(ct).Text(text.Label(ReportLabel.WarningSection), StyleBold);
            foreach (ReportWarning warning in report.Warnings)
            {
                sheet.Row(ct).Text(text.FormatWarning(warning));
            }
        }

        sheet.Finish();
    }

    private static void SummaryRow(SheetWriter sheet, IReportText text, ReportLabel label, int value, CancellationToken ct) =>
        sheet.Row(ct).Text(text.Label(label)).Number(value);

    private static void SummaryRow(SheetWriter sheet, IReportText text, ReportLabel label, string value, CancellationToken ct) =>
        sheet.Row(ct).Text(text.Label(label)).Text(value);

    private static void WriteKindSection(SheetWriter sheet, JobReport report, IReportText text, CancellationToken ct)
    {
        sheet.EmptyRow();
        sheet.Row(ct).Text(text.Label(ReportLabel.KindSection), StyleBold);
        sheet.Row(ct)
            .Text(text.Label(ReportLabel.Kind), StyleBold)
            .Text(text.Label(ReportLabel.Replacements), StyleBold)
            .Text(text.Label(ReportLabel.DistinctValues), StyleBold);
        foreach (FindingKind kind in Enum.GetValues<FindingKind>())
        {
            int replacements = report.CountsByKind.GetValueOrDefault(kind);
            int distinct = report.DistinctValuesByKind.GetValueOrDefault(kind);
            if (replacements > 0 || distinct > 0)
            {
                sheet.Row(ct).Text(text.Kind(kind)).Number(replacements).Number(distinct);
            }
        }
    }

    private static void WriteMetadataSection(SheetWriter sheet, JobReport report, IReportText text, CancellationToken ct)
    {
        sheet.EmptyRow();
        sheet.Row(ct).Text(text.Label(ReportLabel.MetadataSection), StyleBold);
        sheet.Row(ct)
            .Text(text.Label(ReportLabel.Category), StyleBold)
            .Text(text.Label(ReportLabel.Count), StyleBold);
        foreach (MetadataCategory category in Enum.GetValues<MetadataCategory>())
        {
            int total = 0;
            foreach (FileReport file in report.Files)
            {
                total += file.Metadata?.Count(category) ?? 0;
            }

            if (total > 0)
            {
                sheet.Row(ct).Text(text.MetadataGroup(category)).Number(total);
            }
        }
    }

    private static void WriteFiles(SheetWriter sheet, JobReport report, IReportText text, CancellationToken ct)
    {
        sheet.Start(frozenHeader: true, 50, 50, 16, 16, 24, 14, 14, 14, 22, 14, 14, 14, 14, 70);
        ReportLabel[] headers =
        [
            ReportLabel.SourceFile, ReportLabel.NewFile, ReportLabel.FileType, ReportLabel.Status, ReportLabel.Error,
            ReportLabel.Replacements, ReportLabel.Skipped, ReportLabel.Allowed, ReportLabel.Verification, ReportLabel.Remaining,
            ReportLabel.SkippedFound, ReportLabel.MetadataTotal, ReportLabel.SizeKilobytes, ReportLabel.FileWarnings,
        ];
        SheetWriter.RowWriter header = sheet.Row(ct);
        foreach (ReportLabel label in headers)
        {
            header.Text(text.Label(label), StyleBold);
        }

        foreach (FileReport file in report.Files)
        {
            sheet.Row(ct)
                .Text(file.SourcePath)
                .Text(file.OutputPath)
                .Text(file.Type is { } type ? text.FileType(type) : null)
                .Text(text.FileStatus(file.Status))
                .Text(file.Error is { } error ? text.FileError(error) : null)
                .Number(file.ReplacementCount)
                .Number(file.SkippedCount)
                .Number(file.AllowedCount)
                .Text(text.VerificationState(file.VerificationStatus))
                .Number(file.RemainingCount)
                .Number(file.SkippedFound)
                .Number(file.Metadata?.Total ?? 0)
                .Number(file.OutputSize is { } size ? Math.Round(size / BytesPerKilobyte, 1) : null, StyleDecimal)
                .Text(JoinWarnings(file.Warnings, text));
        }

        sheet.Finish();
    }

    private static string? JoinWarnings(IReadOnlyList<ReportWarning> warnings, IReportText text) =>
        warnings.Count == 0 ? null : string.Join(WarningSeparator, warnings.Select(text.FormatWarning));

    private static void WriteLocations(SheetWriter sheet, JobReport report, IReportText text, CancellationToken ct)
    {
        sheet.Start(frozenHeader: true, 50, 50, 16, 28, 20);
        sheet.Row(ct)
            .Text(text.Label(ReportLabel.File), StyleBold)
            .Text(text.Label(ReportLabel.Location), StyleBold)
            .Text(text.Label(ReportLabel.Kind), StyleBold)
            .Text(text.Label(ReportLabel.Rule), StyleBold)
            .Text(text.Label(ReportLabel.Method), StyleBold);

        foreach (ReportLocation location in report.Locations)
        {
            sheet.Row(ct)
                .Text(location.File)
                .Text(text.FormatLocation(location.Location))
                .Text(text.Kind(location.Kind))
                .Text(location.RuleId)
                .Text(text.Method(location.Method));
        }

        sheet.Finish();
    }

    // Writes the XML of one worksheet, a row and a cell at a time.
    private sealed class SheetWriter(OpenXmlWriter xml)
    {
        private readonly RowWriter _row = new(xml);
        private int _rowNumber;
        private bool _rowOpen;

        public void Start(bool frozenHeader, params double[] columnWidths)
        {
            xml.WriteStartDocument();
            xml.WriteStartElement(new Worksheet());
            if (frozenHeader)
            {
                xml.WriteStartElement(new SheetViews());
                xml.WriteStartElement(new SheetView { WorkbookViewId = 0 });
                xml.WriteElement(new Pane
                {
                    VerticalSplit = 1,
                    TopLeftCell = "A2",
                    ActivePane = PaneValues.BottomLeft,
                    State = PaneStateValues.Frozen,
                });
                xml.WriteElement(new Selection { Pane = PaneValues.BottomLeft });
                xml.WriteEndElement();
                xml.WriteEndElement();
            }

            xml.WriteStartElement(new Columns());
            for (int index = 0; index < columnWidths.Length; index++)
            {
                xml.WriteElement(new Column
                {
                    Min = (uint)(index + 1),
                    Max = (uint)(index + 1),
                    Width = columnWidths[index],
                    CustomWidth = true,
                });
            }

            xml.WriteEndElement();
            xml.WriteStartElement(new SheetData());
        }

        public RowWriter Row(CancellationToken ct)
        {
            CloseRow();
            if (_rowNumber % CancellationCheckInterval == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            _rowNumber++;
            xml.WriteStartElement(new Row { RowIndex = (uint)_rowNumber });
            _rowOpen = true;
            _row.Reset(_rowNumber);
            return _row;
        }

        // A row without a cell, only to leave a gap.
        public void EmptyRow()
        {
            CloseRow();
            _rowNumber++;
        }

        public void Finish()
        {
            CloseRow();
            xml.WriteEndElement(); // sheetData
            xml.WriteEndElement(); // worksheet
        }

        private void CloseRow()
        {
            if (_rowOpen)
            {
                xml.WriteEndElement();
                _rowOpen = false;
            }
        }

        public sealed class RowWriter(OpenXmlWriter xml)
        {
            private int _rowNumber;
            private int _column;

            public void Reset(int rowNumber)
            {
                _rowNumber = rowNumber;
                _column = 0;
            }

            // A null or empty text leaves the cell out, so an empty column costs nothing.
            public RowWriter Text(string? value, uint style = StyleNormal)
            {
                _column++;
                if (string.IsNullOrEmpty(value))
                {
                    return this;
                }

                xml.WriteStartElement(new Cell { CellReference = Reference(), DataType = CellValues.InlineString, StyleIndex = style });
                xml.WriteStartElement(new InlineString());
                string clean = RemoveInvalidXmlCharacters(value);
                var element = new DocumentFormat.OpenXml.Spreadsheet.Text(clean);
                if (char.IsWhiteSpace(clean[0]) || char.IsWhiteSpace(clean[^1]))
                {
                    element.Space = SpaceProcessingModeValues.Preserve;
                }

                xml.WriteElement(element);
                xml.WriteEndElement();
                xml.WriteEndElement();
                return this;
            }

            public RowWriter Number(double? value, uint style = StyleNormal)
            {
                _column++;
                if (value is null)
                {
                    return this;
                }

                xml.WriteStartElement(new Cell { CellReference = Reference(), StyleIndex = style });
                xml.WriteElement(new CellValue(value.Value.ToString("R", CultureInfo.InvariantCulture)));
                xml.WriteEndElement();
                return this;
            }

            public RowWriter Number(int value, uint style = StyleNormal) => Number((double)value, style);

            private string Reference() => ColumnName(_column) + _rowNumber.ToString(CultureInfo.InvariantCulture);

            // 1 -> A, 26 -> Z, 27 -> AA.
            private static string ColumnName(int column)
            {
                Span<char> buffer = stackalloc char[3];
                int position = buffer.Length;
                for (int rest = column; rest > 0; rest = (rest - 1) / 26)
                {
                    buffer[--position] = (char)('A' + ((rest - 1) % 26));
                }

                return new string(buffer[position..]);
            }

            // The names of files and sheets can hold characters that XML 1.0 forbids; the writer would throw on them.
            private static string RemoveInvalidXmlCharacters(string value)
            {
                StringBuilder? builder = null;
                for (int index = 0; index < value.Length; index++)
                {
                    char character = value[index];
                    bool valid = XmlConvert.IsXmlChar(character)
                        || (char.IsHighSurrogate(character) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                        || (char.IsLowSurrogate(character) && index > 0 && char.IsHighSurrogate(value[index - 1]));
                    if (valid)
                    {
                        builder?.Append(character);
                    }
                    else
                    {
                        builder ??= new StringBuilder(value.Length).Append(value, 0, index);
                    }
                }

                return builder is null ? value : builder.ToString();
            }
        }
    }
}
