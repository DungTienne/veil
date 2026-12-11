using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The report file: three sheets, no value of a document, safe text, atomic write. All data is fake.</summary>
public sealed class ReportWriterTests : IDisposable
{
    private readonly ReportFlow _flow = new();
    private readonly StubReportText _text = new();

    public void Dispose() => _flow.Dispose();

    private static CancellationToken Token => ReportFlow.Token;

    private string ReportPath(string name = "report.xlsx") => _flow.PathOf(Path.Combine("out", name));

    private IEnumerable<string> TemporaryFiles() => Directory.EnumerateFiles(_flow.Folder, "~veil-*", SearchOption.AllDirectories);

    private static JobReport EmptyReport(string profileName = "test", FileReport[]? files = null, IReadOnlyList<ReportLocation>? locations = null) =>
        new(
            new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero),
            profileName,
            TimeSpan.FromSeconds(2.5),
            files?.Length ?? 0,
            0,
            0,
            0,
            new Dictionary<FindingKind, int>(),
            new Dictionary<FindingKind, int>(),
            0,
            0,
            0,
            files ?? [],
            [],
            locations ?? []);

    private static FileReport FileOf(string sourcePath, string? outputPath = null) =>
        new(
            sourcePath,
            outputPath,
            DocumentType.Docx,
            ConvertedFromXls: false,
            FileExportStatus.Exported,
            Error: null,
            new Dictionary<FindingKind, int>(),
            ReplacementCount: 0,
            SkippedCount: 0,
            AllowedCount: 0,
            VerificationStatus.Clean,
            RemainingCount: 0,
            SkippedFound: 0,
            Metadata: null,
            OutputSize: 2048,
            Warnings: []);

    private static List<ValidationErrorInfo> Validate(SpreadsheetDocument document) =>
        [.. new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document, Token)];

    // The text of every part of a package.
    private static string AllText(string path)
    {
        var builder = new StringBuilder();
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            builder.Append(reader.ReadToEnd()).Append('\n');
        }

        return builder.ToString();
    }

    private static string Entry(string path, string name)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    // The cells of a sheet as text, row by row (numbers as written, inline strings as text).
    private static List<List<string>> ReadSheet(string path, int sheetNumber)
    {
        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        WorksheetPart part = (WorksheetPart)document.WorkbookPart!.GetPartById(document.WorkbookPart.Workbook!.Descendants<Sheet>().ElementAt(sheetNumber - 1).Id!);
        var rows = new List<List<string>>();
        foreach (Row row in part.Worksheet!.Descendants<Row>())
        {
            rows.Add([.. row.Elements<Cell>().Select(cell => cell.DataType?.Value == CellValues.InlineString ? cell.InlineString!.Text!.Text : cell.CellValue!.Text)]);
        }

        return rows;
    }

    // ---- structure ----

    [Fact]
    public async Task WriteAsync_RealFlow_WritesThreeSheetsInOrderAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx], PipelineTestData.WithRules([ReportFlow.AddressColumn()]));
        string path = ReportPath();

        await new ReportWriter().WriteAsync(run.Report, path, _text, Token);

        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        Assert.Equal(
            ["L.SummarySheet", "L.FilesSheet", "L.LocationsSheet"],
            document.WorkbookPart!.Workbook!.Descendants<Sheet>().Select(sheet => sheet.Name!.Value));
        Assert.Empty(Validate(document));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task WriteAsync_RealFlow_SheetsHoldTheNumbersOfTheReportAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx], PipelineTestData.WithRules([ReportFlow.AddressColumn()]));
        JobReport report = run.Report;
        string path = ReportPath();

        await new ReportWriter().WriteAsync(report, path, _text, Token);

        List<List<string>> summary = ReadSheet(path, 1);
        Assert.Equal("L.Title", summary[0][0]);
        string[] values = summary.Select(row => string.Join('|', row)).ToArray();
        Assert.Contains($"L.FileCount|{report.FileCount}", values);
        Assert.Contains($"L.ExportedCount|{report.ExportedCount}", values);
        Assert.Contains($"L.Replacements|{report.TotalReplacements}", values);
        Assert.Contains($"L.DistinctValues|{report.TotalDistinctValues}", values);
        Assert.Contains($"L.MetadataRemoved|{report.MetadataRemovedTotal}", values);
        Assert.Contains($"K:Phone|{report.CountsByKind[FindingKind.Phone]}|{report.DistinctValuesByKind[FindingKind.Phone]}", values);
        Assert.Contains($"W:SheetWithoutHeader:No Header:0:None", ReadSheet(path, 2).Select(row => row[^1]));

        List<List<string>> files = ReadSheet(path, 2);
        Assert.Equal(1 + report.Files.Count, files.Count);
        Assert.Equal(report.Files[0].SourcePath, files[1][0]);
        Assert.Equal(report.Files[0].OutputPath, files[1][1]);
        Assert.Equal("S:Exported", files[1][3]);

        List<List<string>> locations = ReadSheet(path, 3);
        Assert.Equal(1 + report.Locations.Count, locations.Count);
        Assert.Equal(report.Locations[0].File, locations[1][0]);
        Assert.StartsWith("D:Body:", locations[1][1], StringComparison.Ordinal);
        Assert.Equal("K:Phone", locations[1][2]);
        Assert.Equal("builtin.phone", locations[1][3]);
        Assert.Equal("M:Pseudonym", locations[1][4]);
    }

    [Fact]
    public async Task WriteAsync_FilesAndLocationsSheets_HaveAFrozenBoldHeaderRowAsync()
    {
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(), path, _text, Token);

        foreach (string sheet in new[] { "xl/worksheets/sheet2.xml", "xl/worksheets/sheet3.xml" })
        {
            string xml = Entry(path, sheet);
            Assert.Contains("state=\"frozen\"", xml, StringComparison.Ordinal);
            Assert.Contains("s=\"1\"", xml, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("state=\"frozen\"", Entry(path, "xl/worksheets/sheet1.xml"), StringComparison.Ordinal);
        Assert.Contains("<x:cols>", Entry(path, "xl/worksheets/sheet3.xml"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_ExistingReport_IsReplacedAndNoTemporaryFileStaysAsync()
    {
        string path = ReportPath();
        await File.WriteAllTextAsync(path, "old", Token);

        await new ReportWriter().WriteAsync(EmptyReport("first"), path, _text, Token);
        await new ReportWriter().WriteAsync(EmptyReport("second"), path, _text, Token);

        Assert.Contains("second", ReadSheet(path, 1).SelectMany(row => row));
        Assert.DoesNotContain("first", ReadSheet(path, 1).SelectMany(row => row));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task WriteAsync_MissingFolder_IsCreatedAsync()
    {
        string path = Path.Combine(_flow.Folder, "a", "b", "report.xlsx");

        await new ReportWriter().WriteAsync(EmptyReport(), path, _text, Token);

        Assert.True(File.Exists(path));
    }

    // ---- no value of a document ----

    [Fact]
    public async Task WriteAsync_RealFlow_ReportFileHoldsNoOriginalValueAndNoReplacementAsync()
    {
        string docx = _flow.CreateDocx(@"in\letter.docx");
        string xlsx = _flow.CreateWorkbook(@"in\book.xlsx");
        string xls = _flow.CopyXls(@"in\old.xls", "basic.xls");
        ReportFlow.Run run = await ReportFlow.RunAsync([docx, xlsx, xls], PipelineTestData.WithRules([ReportFlow.AddressColumn()]));
        string path = ReportPath();

        await new ReportWriter().WriteAsync(run.Report, path, _text, Token);

        string text = AllText(path);
        Assert.NotEmpty(run.Report.Locations);
        foreach (string value in ReportFlow.OriginalValues)
        {
            Assert.DoesNotContain(value, text, StringComparison.Ordinal);
        }

        // What the values were replaced with in the new files.
        foreach (FileExportResult file in run.Result.Files)
        {
            foreach (string replacement in ReplacementTexts(file.OutputPath!))
            {
                Assert.DoesNotContain(replacement, text, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain("[SĐT_", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[EMAIL_", text, StringComparison.Ordinal);
        Assert.DoesNotContain("************", text, StringComparison.Ordinal);
    }

    // The pseudonyms and the masks found in a new file.
    private static IEnumerable<string> ReplacementTexts(string outputPath)
    {
        string text = AllText(outputPath);
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, @"\[(?:SĐT|EMAIL)_\d+\]|\*{6,}"))
        {
            yield return match.Value;
        }
    }

    // ---- safe text ----

    [Fact]
    public async Task WriteAsync_TextThatLooksLikeAFormula_IsWrittenAsAStringAsync()
    {
        string[] dangerous = ["=HYPERLINK(\"http://x\")", "+SUM(1)", "-2+3", "@SUM(1)"];
        FileReport[] files = [.. dangerous.Select(text => FileOf(text, text + ".out"))];
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(dangerous[0], files), path, _text, Token);

        string all = AllText(path);
        Assert.DoesNotContain("<f>", all, StringComparison.Ordinal);
        Assert.DoesNotContain("<f ", all, StringComparison.Ordinal);
        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        foreach (WorksheetPart part in document.WorkbookPart!.WorksheetParts)
        {
            Assert.Empty(part.Worksheet!.Descendants<CellFormula>());
        }

        List<List<string>> rows = ReadSheet(path, 2);
        Assert.Equal(dangerous, rows.Skip(1).Select(row => row[0]));
        Assert.Contains(dangerous[0], ReadSheet(path, 1).SelectMany(row => row));
        using var reopened = SpreadsheetDocument.Open(path, isEditable: false);
        Row first = ((WorksheetPart)reopened.WorkbookPart!.GetPartById(reopened.WorkbookPart.Workbook!.Descendants<Sheet>().ElementAt(1).Id!)).Worksheet!.Descendants<Row>().ElementAt(1);
        Assert.Equal(CellValues.InlineString, first.Elements<Cell>().First().DataType!.Value);
    }

    [Fact]
    public async Task WriteAsync_CharactersXmlForbids_AreLeftOutAsync()
    {
        FileReport file = FileOf("in\\a\u0001b\u0008.docx", "out\\a\uD800b.docx");
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(files: [file]), path, _text, Token);

        List<List<string>> rows = ReadSheet(path, 2);
        Assert.Equal("in\\ab.docx", rows[1][0]);
        Assert.Equal("out\\ab.docx", rows[1][1]);
    }

    [Fact]
    public async Task WriteAsync_TextWithLeadingSpace_KeepsItAsync()
    {
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(files: [FileOf("  spaced.docx ")]), path, _text, Token);

        Assert.Equal("  spaced.docx ", ReadSheet(path, 2)[1][0]);
    }

    [Fact]
    public async Task WriteAsync_SheetNamesThatExcelRefuses_AreFixedAsync()
    {
        var text = new StubReportText
        {
            LabelOverride = label => label switch
            {
                ReportLabel.SummarySheet => "Same",
                ReportLabel.FilesSheet => "same",
                ReportLabel.LocationsSheet => "A[b]:c*d?e/f\\g and a very long name that is over thirty-one characters",
                _ => null,
            },
        };
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(), path, text, Token);

        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        string[] names = [.. document.WorkbookPart!.Workbook!.Descendants<Sheet>().Select(sheet => sheet.Name!.Value!)];
        Assert.Equal(3, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.InRange(name.Length, 1, 31));
        Assert.All(names, name => Assert.True(name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) < 0));
        Assert.Empty(Validate(document));
    }

    [Fact]
    public async Task WriteAsync_ReportWithNothing_IsAValidWorkbookAsync()
    {
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(), path, _text, Token);

        using var document = SpreadsheetDocument.Open(path, isEditable: false);
        Assert.Empty(Validate(document));
        Assert.Single(ReadSheet(path, 2));
        Assert.Single(ReadSheet(path, 3));
    }

    [Fact]
    public async Task WriteAsync_RemovedMetadata_IsSummedPerGroupOnTheSummaryAsync()
    {
        MetadataReport First() => new(new Dictionary<MetadataCategory, int> { [MetadataCategory.Authors] = 2, [MetadataCategory.Comments] = 1 });
        MetadataReport Second() => new(new Dictionary<MetadataCategory, int> { [MetadataCategory.Authors] = 3 });
        FileReport[] files = [FileOf("a.docx", "a_cleaned.docx") with { Metadata = First() }, FileOf("b.docx", "b_cleaned.docx") with { Metadata = Second() }];
        string path = ReportPath();

        await new ReportWriter().WriteAsync(EmptyReport(files: files) with { MetadataRemovedTotal = 6 }, path, _text, Token);

        string[] rows = [.. ReadSheet(path, 1).Select(row => string.Join('|', row))];
        Assert.Contains("L.MetadataRemoved|6", rows);
        Assert.Contains("G:Authors|5", rows);
        Assert.Contains("G:Comments|1", rows);
        Assert.DoesNotContain(rows, row => row.StartsWith("G:Paths", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_JobWarnings_AreListedOnTheSummaryAsync()
    {
        JobReport report = EmptyReport() with
        {
            Warnings = [new ReportWarning(ReportWarningKind.InvalidRule, "custom.broken", RuleError: Veil.Core.Detection.CustomRuleError.InvalidRegex), new ReportWarning(ReportWarningKind.RuleTimedOut, "custom.slow")],
        };
        string path = ReportPath();

        await new ReportWriter().WriteAsync(report, path, _text, Token);

        List<string> cells = [.. ReadSheet(path, 1).SelectMany(row => row)];
        Assert.Contains("L.WarningSection", cells);
        Assert.Contains("W:InvalidRule:custom.broken:0:InvalidRegex", cells);
        Assert.Contains("W:RuleTimedOut:custom.slow:0:None", cells);
    }

    // ---- many rows ----

    [Fact]
    public async Task WriteAsync_TwentyThousandLocations_AreWrittenQuicklyAndCompletelyAsync()
    {
        const int Count = 20_000;
        string documentId = "doc";
        var locations = new List<ReportLocation>(Count);
        for (int i = 0; i < Count; i++)
        {
            locations.Add(new ReportLocation(
                @"C:\out\book_cleaned.xlsx",
                new XlsxLocation(documentId, 0, "Sheet 1", XlsxPart.Cell, "B" + (i + 1)),
                FindingKind.Phone,
                "builtin.phone",
                RedactionMethod.Pseudonym));
        }

        string path = ReportPath();
        var watch = Stopwatch.StartNew();
        await new ReportWriter().WriteAsync(EmptyReport(locations: locations), path, _text, Token);
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Writing took {watch.Elapsed}.");
        int rows = 0;
        string? lastCell = null;
        using (var document = SpreadsheetDocument.Open(path, isEditable: false))
        {
            WorksheetPart part = (WorksheetPart)document.WorkbookPart!.GetPartById(document.WorkbookPart.Workbook!.Descendants<Sheet>().ElementAt(2).Id!);
            using var reader = OpenXmlReader.Create(part);
            while (reader.Read())
            {
                if (reader.ElementType == typeof(Row) && reader.IsStartElement)
                {
                    rows++;
                }
                else if (reader.ElementType == typeof(Text) && reader.IsStartElement)
                {
                    lastCell = reader.GetText();
                }
            }
        }

        Assert.Equal(Count + 1, rows);
        Assert.Equal("M:Pseudonym", lastCell);
        Assert.Empty(TemporaryFiles());
    }

    // ---- cancel ----

    [Fact]
    public async Task WriteAsync_AlreadyCancelled_ThrowsAndLeavesNothingAsync()
    {
        string path = ReportPath();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ReportWriter().WriteAsync(EmptyReport(), path, _text, cancellation.Token));

        Assert.False(File.Exists(path));
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task WriteAsync_CancelledWhileWriting_RemovesTheTemporaryFileAndKeepsTheOldReportAsync()
    {
        string path = ReportPath();
        await File.WriteAllTextAsync(path, "old report", Token);
        var locations = Enumerable.Range(0, 5_000)
            .Select(i => new ReportLocation("out.xlsx", new TextLocation("d", i), FindingKind.Email, "builtin.email", RedactionMethod.Remove))
            .ToList();
        using var cancellation = new CancellationTokenSource();
        int formatted = 0;
        var text = new StubReportText
        {
            OnFormatLocation = () =>
            {
                if (Interlocked.Increment(ref formatted) == 1_000)
                {
                    cancellation.Cancel();
                }
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ReportWriter().WriteAsync(EmptyReport(locations: locations), path, text, cancellation.Token));

        Assert.Empty(TemporaryFiles());
        Assert.Equal("old report", await File.ReadAllTextAsync(path, Token));
        Assert.True(formatted < 5_000);
    }
}
