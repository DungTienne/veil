using System.IO.Compression;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Model;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// Restoring files that carry stored copies of data (plan 24, decision 15): an embedded object, a chart with caches and a workbook,
/// a pivot cache, stored results of formulas. A restore changes only the text of the codes, so all of them stay; only the stored
/// result of a formula that holds a code is dropped. All data is fake.
/// </summary>
public sealed class RestoreServiceStoredDataTests : RestoreTestBase
{
    private const string Code = "[SĐT_001]";
    private const string Phone = "0912 345 678";

    private static PseudonymLookup Lookup() =>
        PseudonymLookup.From(new RecoveryKey(Guid.NewGuid(), DateTimeOffset.UtcNow, [], new Dictionary<string, RecoveryEntry>(StringComparer.Ordinal) { [Code] = new RecoveryEntry(Phone) }));

    private static async Task<string> RestoreAsync(string aiFile)
    {
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([aiFile], Lookup(), Parallel, ct: Token);
        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);
        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        return file.OutputPath!;
    }

    private static List<string> EntryNames(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return [.. zip.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal)];
    }

    private static string Entry(string path, string part)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        using var reader = new StreamReader((zip.GetEntry(part) ?? throw new InvalidOperationException(part)).Open());
        return reader.ReadToEnd();
    }

    private static HashSet<string> Errors(OpenXmlPackage package) =>
        [.. new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Microsoft365).Validate(package).Select(error => $"{error.Path?.PartUri}|{error.Path?.XPath}|{error.Description}")];

    [Fact]
    public async Task RestoreAsync_WorkbookWithChartPivotAndStoredResults_KeepsThemAndDropsOnlyTheStaleOneAsync()
    {
        var builder = new XlsxTestFileBuilder { ExternalLinkCachedText = "Cached link text" };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(
            1,
            builder.Shared("A1", $"Gọi {Code} nhé"),
            XlsxTestFileBuilder.Formula("B1", "\"x\"&\"y\"", "xy"),
            XlsxTestFileBuilder.Formula("C1", $"\"Số \"&\"{Code}\"", $"Số {Code}"),
            XlsxTestFileBuilder.Formula("D1", "LEN(A1)", "13", cachedIsText: false));
        data.Chart = new XlsxTestFileBuilder.ChartSpec($"Báo cáo {Code}", "Trục", EmbeddedWorkbook: true);
        XlsxTestFileBuilder.SheetSpec pivot = builder.AddSheet("Pivot");
        pivot.AddRow(3, builder.Shared("A3", "Row Labels"), builder.Shared("B3", "Sum of Amount"));
        pivot.AddRow(4, builder.Shared("A4", "Nguyen Van A"), XlsxTestFileBuilder.Number("B4", "10"));
        pivot.AddRow(5, builder.Shared("A5", "Tran Thi B"), XlsxTestFileBuilder.Number("B5", "20"));
        pivot.HasPivotTable = true;
        string ai = builder.Save(PathOf(@"ai\ket-qua.xlsx"));

        string output = await RestoreAsync(ai);

        // The codes are back, in the cell, in the literal of the formula and in the title of the chart.
        List<string> texts = await TextsAsync(output);
        Assert.Contains($"Gọi {Phone} nhé", texts);
        Assert.Contains($"Báo cáo {Phone}", texts);
        Assert.Contains(Phone, texts);

        // Every part is still there: calculation chain, pivot cache and its records, chart and its workbook, external link.
        Assert.Equal(EntryNames(ai), EntryNames(output));
        Assert.Contains("numCache", string.Concat(EntryNames(output).Where(name => name.Contains("charts/chart", StringComparison.Ordinal)).Select(name => Entry(output, name))), StringComparison.Ordinal);
        Assert.Equal(Entry(ai, "pivotCache/pivotCacheRecords1.xml"), Entry(output, "pivotCache/pivotCacheRecords1.xml"));
        Assert.Equal(Entry(ai, "pivotCache/pivotCacheDefinition1.xml"), Entry(output, "pivotCache/pivotCacheDefinition1.xml"));
        Assert.Equal(Entry(ai, "xl/calcChain.xml"), Entry(output, "xl/calcChain.xml"));
        string link = EntryNames(output).Single(name => name.Contains("external", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".xml", StringComparison.Ordinal) && !name.Contains("_rels", StringComparison.Ordinal));
        Assert.Equal(Entry(ai, link), Entry(output, link));

        // The stored results: the one that held the code is gone, the others stay as the AI file had them; Excel is asked to calculate.
        XDocument sheet = ReadPart(output, EntryNames(output).First(name => name.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal)));
        XElement Cell(string reference) => sheet.Descendants(Main + "c").Single(cell => (string?)cell.Attribute("r") == reference);
        Assert.Equal("xy", Cell("B1").Element(Main + "v")!.Value);
        Assert.Null(Cell("C1").Element(Main + "v"));
        Assert.NotNull(Cell("C1").Element(Main + "f"));
        Assert.Equal("13", Cell("D1").Element(Main + "v")!.Value);
        Assert.Equal("1", (string?)ReadPart(output, "xl/workbook.xml").Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));

        using var before = SpreadsheetDocument.Open(ai, false);
        using var after = SpreadsheetDocument.Open(output, false);
        HashSet<string> known = Errors(before);
        Assert.All(Errors(after), error => Assert.Contains(error, known));
    }

    [Fact]
    public async Task RestoreAsync_WorkbookWithoutAStaleResult_DoesNotAskExcelToCalculateAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", $"Gọi {Code} nhé"), XlsxTestFileBuilder.Formula("B1", "\"x\"&\"y\"", "xy"));
        string ai = builder.Save(PathOf(@"ai\ket-qua.xlsx"));

        string output = await RestoreAsync(ai);

        Assert.Null(ReadPart(output, "xl/workbook.xml").Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
        Assert.Equal(Entry(ai, "xl/calcChain.xml"), Entry(output, "xl/calcChain.xml"));
        Assert.Contains($"Gọi {Phone} nhé", await TextsAsync(output));
    }

    [Fact]
    public async Task RestoreAsync_DocumentWithObjectChartAndTrackedChanges_KeepsThemAndReplacesTheCodesAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(
            DocxTestFileBuilder.ParaText($"Gọi {Code} nhé"),
            DocxTestFileBuilder.Para(builder.OleObject("sheet", $"WORKBOOK-CONTENT {Code}", asPackage: true)),
            DocxTestFileBuilder.Para(
                DocxTestFileBuilder.Run("Thêm: "),
                $"<w:ins w:id=\"1\" w:author=\"AI\" w:date=\"2026-12-01T00:00:00Z\">{DocxTestFileBuilder.Run(Code)}</w:ins>",
                $"<w:del w:id=\"2\" w:author=\"AI\" w:date=\"2026-12-01T00:00:00Z\"><w:r><w:delText>{Code}</w:delText></w:r></w:del>"));
        builder.AddChart($"Doanh thu {Code}", "Trục", cachedCategory: $"Cached {Code}", workbookContent: $"WORKBOOK {Code}");
        string ai = builder.Save(PathOf(@"ai\ket-qua.docx"));

        string output = await RestoreAsync(ai);

        List<string> texts = await TextsAsync(output);
        Assert.Contains($"Gọi {Phone} nhé", texts);
        Assert.Contains($"Doanh thu {Phone}", texts);
        Assert.Contains($"Thêm: {Phone}", texts);
        Assert.Contains(Phone, texts);

        // The embedded object and its file, the chart with its cache and workbook, and the tracked changes are all still there.
        Assert.Equal(EntryNames(ai), EntryNames(output));
        string all = AllText(output);
        Assert.Contains("OLEObject", all, StringComparison.Ordinal);
        Assert.Contains("strCache", all, StringComparison.Ordinal);
        XDocument body = ReadPart(output, "word/document.xml");
        Assert.Single(body.Descendants(W + "ins"));
        Assert.Single(body.Descendants(W + "del"));

        using var before = WordprocessingDocument.Open(ai, false);
        using var after = WordprocessingDocument.Open(output, false);
        HashSet<string> known = Errors(before);
        Assert.All(Errors(after), error => Assert.Contains(error, known));
    }
}
