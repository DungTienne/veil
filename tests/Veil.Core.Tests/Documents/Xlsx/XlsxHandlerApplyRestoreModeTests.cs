using System.IO.Compression;
using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>
/// Writing as a restore of an AI file (plan 24, decision 15): only the text of the codes changes. The stored results of formulas,
/// the calculation chain and the caches of charts, pivot tables and external links stay as the file has them. The one exception is
/// the stored result of a formula cell that holds a code: it is dropped, and Excel calculates it when the file opens. The export,
/// which cleans all of these, is covered by the other apply tests. All data is fake.
/// </summary>
public sealed class XlsxHandlerApplyRestoreModeTests : XlsxApplyTestBase
{
    private const string Code = "[SĐT_001]";

    private static readonly RestoreWriteMode _mode = new() { HoldsCode = text => text.Contains(Code, StringComparison.Ordinal) };

    private static XlsxTestFileBuilder CreateSample() =>
        new() { ExternalLinkCachedText = "Cached 0912345678" };

    // The bytes of every part of a package, by name.
    private static Dictionary<string, byte[]> Parts(string path)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var memory = new MemoryStream();
            using (Stream stream = entry.Open())
            {
                stream.CopyTo(memory);
            }

            parts[entry.FullName] = memory.ToArray();
        }

        return parts;
    }

    private static XlsxTestFileBuilder FullSample()
    {
        XlsxTestFileBuilder builder = XlsxTestFileBuilder.CreateFullSample();
        builder.ExternalLinkCachedText = "Cached 0912345678";
        return builder;
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithoutEdits_KeepsEveryPartButTheSheetsByteForByteAsync()
    {
        DocumentSource source = Save(FullSample());

        (DocumentSource output, _) = await ApplyAsync(source, [], restore: _mode);

        Dictionary<string, byte[]> before = Parts(source.FilePath!);
        Dictionary<string, byte[]> after = Parts(output.FilePath!);
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), after.Keys.Order(StringComparer.Ordinal));

        // The calculation chain, the caches of the pivot table (definition and records), the chart with its caches and its embedded
        // workbook, and the cached cells of the external link: none of them is touched.
        string[] kept = [.. before.Keys.Where(name => !name.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal))];
        Assert.Contains(kept, name => name.Contains("calcChain", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(kept, name => name.Contains("pivotCacheRecords", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(kept, name => name.Contains("charts/chart", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(kept, name => name.Contains("embeddings/", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(kept, name => name.Contains("external", StringComparison.OrdinalIgnoreCase));
        foreach (string name in kept)
        {
            Assert.True(before[name].AsSpan().SequenceEqual(after[name]), $"The part {name} changed.");
        }

        Assert.Null(XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithoutEdits_KeepsTheStoredResultsOfTheFormulasAsync()
    {
        DocumentSource source = Save(FullSample());

        (DocumentSource output, _) = await ApplyAsync(source, [], restore: _mode);

        XDocument sheet = SheetXml(output.FilePath!, "Data");
        XElement text = CellElement(sheet, "H3");
        Assert.Equal("str", (string?)text.Attribute("t"));
        Assert.Equal("Mr \"A\" Nguyen Van A", text.Element(Main + "v")!.Value);
        XElement number = CellElement(sheet, "I3");
        Assert.Equal("1824691356", number.Element(Main + "v")!.Value);
        Assert.NotNull(number.Element(Main + "f"));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithEdits_ReplacesTheCodesAndLeavesTheCachesAsync()
    {
        XlsxTestFileBuilder builder = CreateSample();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", $"Gọi {Code} nhé"), XlsxTestFileBuilder.Formula("B1", "UPPER(\"abc\")", "ABC"));
        data.Chart = new XlsxTestFileBuilder.ChartSpec($"Báo cáo {Code}", "Trục", EmbeddedWorkbook: true);
        DocumentSource source = Save(builder);
        List<TextSegment> segments = await ExtractAsync(source);

        (DocumentSource output, _) = await ApplyAsync(
            source,
            [Replace(Find(segments, XlsxPart.Cell, Code), Code, "0912345678"), Replace(Find(segments, XlsxPart.Chart, Code), Code, "0912345678")],
            restore: _mode);

        List<TextSegment> after = await ExtractAsync(output);
        Assert.Contains("Gọi 0912345678 nhé", after.Select(segment => segment.Text));
        Assert.Contains("Báo cáo 0912345678", after.Select(segment => segment.Text));

        // The chart keeps its value caches and its embedded workbook; the stored result of the formula (no code in it) stays.
        string chart = PackageText(output.FilePath!).Single(entry => entry.Key.Contains("charts/chart", StringComparison.Ordinal)).Value;
        Assert.Contains("numCache", chart, StringComparison.Ordinal);
        Assert.Contains("strCache", chart, StringComparison.Ordinal);
        Assert.Contains(EntryNames(output.FilePath!), name => name.Contains("embeddings/", StringComparison.Ordinal));
        Assert.Equal("ABC", CellElement(SheetXml(output.FilePath!, "Data"), "B1").Element(Main + "v")!.Value);
        Assert.Null(XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_FormulaWithACodeInItsStoredResult_DropsOnlyThatResultAndAsksForACalculationAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(
            1,
            builder.Shared("A1", Code),
            XlsxTestFileBuilder.Formula("B1", "A1", Code),
            XlsxTestFileBuilder.Formula("C1", "\"ab\"&\"cd\"", "abcd"),
            XlsxTestFileBuilder.Formula("D1", "\"Gọi \"&\"" + Code + "\"", "Gọi " + Code),
            XlsxTestFileBuilder.Formula("E1", "LEN(A1)", "9", cachedIsText: false),
            XlsxTestFileBuilder.Formula("F1", "\"" + Code + "\"&1", "no code here"));
        DocumentSource source = Save(builder);
        List<TextSegment> segments = await ExtractAsync(source);
        TextSegment literal = Assert.Single(segments, segment => segment.Location is XlsxLocation { Part: XlsxPart.Formula, CellReference: "D1" } && segment.Text.Contains(Code, StringComparison.Ordinal));
        TextSegment otherLiteral = Assert.Single(segments, segment => segment.Location is XlsxLocation { Part: XlsxPart.Formula, CellReference: "F1" });

        (DocumentSource output, _) = await ApplyAsync(
            source,
            [Replace(Find(segments, XlsxPart.Cell, Code), Code, "0912345678"), Replace(literal, Code, "0912345678"), Replace(otherLiteral, Code, "0912345678")],
            restore: _mode);

        XDocument sheet = SheetXml(output.FilePath!, "Data");

        // The result with the code (B1), and the results of the formulas whose literal was put back (D1, F1), are gone; the
        // formulas stay. The results that hold no code and that no restored literal touches are kept as they were.
        foreach (string reference in new[] { "B1", "D1", "F1" })
        {
            XElement cell = CellElement(sheet, reference);
            Assert.NotNull(cell.Element(Main + "f"));
            Assert.Null(cell.Element(Main + "v"));
            Assert.Null(cell.Attribute("t"));
        }

        Assert.Equal("abcd", CellElement(sheet, "C1").Element(Main + "v")!.Value);
        Assert.Equal("9", CellElement(sheet, "E1").Element(Main + "v")!.Value);

        // Excel is asked to calculate when the file opens, and the calculation chain, which lists the same formulas, stays.
        XDocument workbook = XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]);
        Assert.Equal("1", (string?)workbook.Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
        Assert.Contains(EntryNames(output.FilePath!), name => name.Contains("calcChain", StringComparison.OrdinalIgnoreCase));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithoutAPredicate_DropsOnlyTheResultsOfEditedLiteralsAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", Code), XlsxTestFileBuilder.Formula("B1", "A1", Code));
        DocumentSource source = Save(builder);
        List<TextSegment> segments = await ExtractAsync(source);

        (DocumentSource output, _) = await ApplyAsync(source, [Replace(Find(segments, XlsxPart.Cell, Code), Code, "0912345678")], restore: RestoreWriteMode.Default);

        Assert.Equal(Code, CellElement(SheetXml(output.FilePath!, "Data"), "B1").Element(Main + "v")!.Value);
        Assert.Null(XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task ApplyAsync_RestoreWritesANumberBack_AsksForACalculationAndKeepsTheRestAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "[STK_001]"), XlsxTestFileBuilder.Formula("B1", "LEN(A1)", "9", cachedIsText: false), XlsxTestFileBuilder.Formula("C1", "\"ab\"&\"cd\"", "abcd"));
        DocumentSource source = Save(builder);
        List<TextSegment> segments = await ExtractAsync(source);
        TextSegment cell = Find(segments, XlsxPart.Cell, "[STK_001]");

        (DocumentSource output, _) = await ApplyAsync(
            source,
            [new TextEdit(cell.Location, 0, cell.Text.Length, "912345678") { RestoredCell = new OriginalCell(OriginalCellKind.Number, "912345678") }],
            restore: _mode);

        XDocument sheet = SheetXml(output.FilePath!, "Data");
        Assert.Equal("912345678", CellElement(sheet, "A1").Element(Main + "v")!.Value);

        // The formula that depends on the restored cell is calculated again when Excel opens the file; the results stay, and so does the chain.
        Assert.Equal("1", (string?)XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
        Assert.Equal("9", CellElement(sheet, "B1").Element(Main + "v")!.Value);
        Assert.Equal("abcd", CellElement(sheet, "C1").Element(Main + "v")!.Value);
        Assert.Contains(EntryNames(output.FilePath!), name => name.Contains("calcChain", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ApplyAsync_RestoreWritesADateAsText_DoesNotAskForACalculationAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "[NGÀY_SINH_001]", XlsxTestFileBuilder.StyleBold));
        DocumentSource source = Save(builder);
        List<TextSegment> segments = await ExtractAsync(source);
        TextSegment cell = Find(segments, XlsxPart.Cell, "[NGÀY");

        (DocumentSource output, _) = await ApplyAsync(
            source,
            [new TextEdit(cell.Location, 0, cell.Text.Length, "15/06/2000") { RestoredCell = new OriginalCell(OriginalCellKind.Date, "36692.75") }],
            restore: _mode);

        Assert.Null(XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task ApplyAsync_Export_StillCleansEverythingAsync()
    {
        DocumentSource source = Save(FullSample());

        (DocumentSource output, _) = await ApplyAsync(source, []);

        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("calcChain", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("pivotCacheRecords", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("embeddings/", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("1", (string?)XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
        Assert.Null(CellElement(SheetXml(output.FilePath!, "Data"), "H3").Element(Main + "v"));
    }
}
