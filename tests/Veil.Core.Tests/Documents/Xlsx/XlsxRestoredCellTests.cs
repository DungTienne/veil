using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>
/// A restore edit that replaces the whole text of a cell and carries the cell it came from is written back as a number or a date
/// (plan 24, ADR-019), keeping the style of the cell. Every other edit is text. All data is fake.
/// </summary>
public sealed class XlsxRestoredCellTests : XlsxApplyTestBase
{
    private const string Code = "[STK_001]";

    private static readonly OriginalCell _number = new(OriginalCellKind.Number, "912345678");

    private static readonly OriginalCell _date = new(OriginalCellKind.Date, "36692.75");

    private static XlsxTestFileBuilder CreateWorkbook()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(
            1,
            builder.Shared("A1", Code, XlsxTestFileBuilder.StyleBold),
            XlsxTestFileBuilder.Inline("B1", Code, XlsxTestFileBuilder.StyleBold),
            XlsxTestFileBuilder.StringValue("C1", Code),
            builder.Shared("D1", Code),
            builder.Shared("E1", $"Gọi {Code} nhé"));
        data.AddRow(2, builder.Shared("A2", "[NGÀY_SINH_001]", XlsxTestFileBuilder.StyleDateCustom), builder.Shared("B2", "[EMAIL_001]"));
        return builder;
    }

    private static TextEdit Whole(TextSegment segment, string replacement, OriginalCell? cell) =>
        new(segment.Location, 0, segment.Text.Length, replacement) { RestoredCell = cell };

    private static string SharedStringsXml(string path) => PackageText(path)["xl/sharedStrings.xml"];

    [Fact]
    public async Task ApplyAsync_WholeCellOfEverySharedStorage_BecomesANumberWithItsStyleAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        (var output, _) = await ApplyAsync(
            file.Source,
            [Whole(CellSegment(file.Segments, "Data", "A1"), "912345678", _number), Whole(CellSegment(file.Segments, "Data", "B1"), "912345678", _number), Whole(CellSegment(file.Segments, "Data", "C1"), "912345678", _number)]);

        AssertNoNewValidationErrors(file.Source.FilePath!, output.FilePath!);
        XDocument sheet = SheetXml(output.FilePath!, "Data");
        foreach (string reference in new[] { "A1", "B1", "C1" })
        {
            XElement cell = CellElement(sheet, reference);
            Assert.Null(cell.Attribute("t"));
            Assert.Equal("912345678", Assert.Single(cell.Elements()).Value);
            Assert.Equal("v", Assert.Single(cell.Elements()).Name.LocalName);
        }

        // The style of the cell is the one the file had (here the bold style of the AI), not the one of the original cell.
        Assert.Equal("3", (string?)CellElement(sheet, "A1").Attribute("s"));
        Assert.Equal("3", (string?)CellElement(sheet, "B1").Attribute("s"));
        Assert.Null(CellElement(sheet, "C1").Attribute("s"));
    }

    [Fact]
    public async Task ApplyAsync_WholeDateCell_BecomesTheOriginalSerialAndKeepsTheStyleAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        (var output, _) = await ApplyAsync(file.Source, [Whole(CellSegment(file.Segments, "Data", "A2"), "15/06/2000", _date)]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A2");
        Assert.Null(cell.Attribute("t"));
        Assert.Equal(XlsxTestFileBuilder.StyleDateCustom.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)cell.Attribute("s"));
        Assert.Equal("36692.75", Assert.Single(cell.Elements()).Value);
    }

    [Theory]
    [InlineData(XlsxTestFileBuilder.StyleDateBuiltIn)]
    [InlineData(XlsxTestFileBuilder.StyleDateCustom)]
    [InlineData(XlsxTestFileBuilder.StyleDateLocale)]
    [InlineData(XlsxTestFileBuilder.StyleElapsed)]
    public async Task ApplyAsync_DateCellWithADateFormat_BecomesTheSerialAsync(uint style)
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, XlsxTestFileBuilder.Inline("A1", "[NGÀY_SINH_001]", style));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        (var output, _) = await ApplyAsync(source, [Whole(CellSegment(segments, "Data", "A1"), "15/06/2000", _date)]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Null(cell.Attribute("t"));
        Assert.Equal(style.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)cell.Attribute("s"));
        Assert.Equal("36692.75", Assert.Single(cell.Elements()).Value);
    }

    [Theory]
    [InlineData(XlsxTestFileBuilder.StyleGeneral)]
    [InlineData(XlsxTestFileBuilder.StyleBold)]
    [InlineData(XlsxTestFileBuilder.StyleCurrency)]
    [InlineData(XlsxTestFileBuilder.StyleScientific)]
    public async Task ApplyAsync_DateCellWithAnotherFormat_BecomesTheDateAsTextAsync(uint style)
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, XlsxTestFileBuilder.Inline("A1", "[NGÀY_SINH_001]", style));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        (var output, _) = await ApplyAsync(source, [Whole(CellSegment(segments, "Data", "A1"), "15/06/2000", _date)]);

        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal("15/06/2000", cell.Value);
        Assert.Equal(style.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)cell.Attribute("s"));
    }

    [Fact]
    public async Task ApplyAsync_DateCellOfASharedStringWithAnotherFormat_BecomesTheDateAsTextAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        // A1 is a shared string with the bold style of the AI, which is not a date format.
        (var output, _) = await ApplyAsync(file.Source, [Whole(CellSegment(file.Segments, "Data", "A1"), "15/06/2000", _date)]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Equal("s", (string?)cell.Attribute("t"));
        Assert.Contains("15/06/2000", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_NumberCellWithADateFormat_StaysANumberAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, XlsxTestFileBuilder.Inline("A1", Code, XlsxTestFileBuilder.StyleDateBuiltIn));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        (var output, _) = await ApplyAsync(source, [Whole(CellSegment(segments, "Data", "A1"), "912345678", _number)]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Null(cell.Attribute("t"));
        Assert.Equal("912345678", Assert.Single(cell.Elements()).Value);
    }

    [Fact]
    public async Task ApplyAsync_RestoredSharedString_IsEmptiedWhenNoCellUsesItAnymoreAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        // A1 and D1 share the item "[STK_001]"; both are restored as numbers, so the item has no cell left.
        (var output, _) = await ApplyAsync(
            file.Source,
            [Whole(CellSegment(file.Segments, "Data", "A1"), "912345678", _number), Whole(CellSegment(file.Segments, "Data", "D1"), "912345678", _number)]);

        Assert.DoesNotContain(">" + Code + "<", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
        Assert.Contains("[EMAIL_001]", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_SharedStringStillUsedByAnotherCell_IsKeptAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        (var output, _) = await ApplyAsync(file.Source, [Whole(CellSegment(file.Segments, "Data", "A1"), "912345678", _number)]);

        XDocument sheet = SheetXml(output.FilePath!, "Data");
        Assert.Null(CellElement(sheet, "A1").Attribute("t"));
        Assert.Equal("s", (string?)CellElement(sheet, "D1").Attribute("t"));
        Assert.Contains(">" + Code + "<", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_CodeInsideOtherText_StaysTextEvenWithACellAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();
        TextSegment segment = CellSegment(file.Segments, "Data", "E1");
        int start = segment.Text.IndexOf(Code, StringComparison.Ordinal);

        (var output, _) = await ApplyAsync(file.Source, [new TextEdit(segment.Location, start, Code.Length, "912345678") { RestoredCell = _number }]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "E1");
        Assert.Equal("s", (string?)cell.Attribute("t"));
        Assert.Contains("Gọi 912345678 nhé", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_TwoEditsInOneCell_StayTextAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "[STK_001][STK_001]"));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);
        TextSegment segment = CellSegment(segments, "Data", "A1");

        (var output, _) = await ApplyAsync(
            source,
            [
                new TextEdit(segment.Location, 0, 9, "912345678") { RestoredCell = _number },
                new TextEdit(segment.Location, 9, 9, "912345678") { RestoredCell = _number },
            ]);

        Assert.Equal("s", (string?)CellElement(SheetXml(output.FilePath!, "Data"), "A1").Attribute("t"));
        Assert.Contains("912345678912345678", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ValueThatIsNotANumber_FallsBackToTextAsync()
    {
        DocumentSourceAndSegments file = await OpenAsync();

        (var output, _) = await ApplyAsync(file.Source, [Whole(CellSegment(file.Segments, "Data", "B1"), "abc", new OriginalCell(OriginalCellKind.Number, "abc"))]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "B1");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal("abc", cell.Value);
    }

    [Fact]
    public async Task ApplyAsync_FormulaLiteralAndNote_AreTextWhateverTheCellAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, XlsxTestFileBuilder.Formula("A1", $"CONCATENATE(\"Gọi \",\"{Code}\")", $"Gọi {Code}"));
        data.Notes.Add(("A1", $"Note {Code}"));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);
        TextSegment literal = Find(segments, XlsxPart.Formula, Code);
        TextSegment note = Find(segments, XlsxPart.Note, Code);

        (var output, _) = await ApplyAsync(
            source,
            [
                new TextEdit(literal.Location, 0, Code.Length, "912345678") { RestoredCell = _number },
                new TextEdit(note.Location, note.Text.IndexOf(Code, StringComparison.Ordinal), Code.Length, "912345678") { RestoredCell = _number },
            ]);

        string all = AllText(output.FilePath!);
        Assert.Contains("\"912345678\"", all, StringComparison.Ordinal);
        Assert.Contains("Note 912345678", all, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_HeaderCellOfATable_StaysTextAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", Code), builder.Shared("B1", "Tên"));
        data.AddRow(2, builder.Shared("A2", "x"), builder.Shared("B2", "y"));
        data.Tables.Add(new XlsxTestFileBuilder.TableSpec("Bang", "A1:B2", [Code, "Tên"]));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        (var output, _) = await ApplyAsync(source, [Whole(CellSegment(segments, "Data", "A1"), "912345678", _number)]);

        Assert.Equal("s", (string?)CellElement(SheetXml(output.FilePath!, "Data"), "A1").Attribute("t"));
        Assert.Contains("912345678", SharedStringsXml(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_EditWithoutACell_KeepsTheExportBehaviorAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, XlsxTestFileBuilder.Number("A1", "912345678", XlsxTestFileBuilder.StyleBold));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        (var output, _) = await ApplyAsync(source, [Whole(CellSegment(segments, "Data", "A1"), "[SĐT_001]", null)]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal("[SĐT_001]", cell.Value);
        Assert.Equal("3", (string?)cell.Attribute("s"));
    }

    [Fact]
    public void ToString_DoesNotPrintTheReplacementOrTheRawValue()
    {
        var edit = new TextEdit(new XlsxLocation("doc", 0, "Data", XlsxPart.Cell, "A1"), 0, 9, "0912 345 678") { RestoredCell = _number };

        string printed = edit.ToString();

        Assert.DoesNotContain("0912", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("912345678", printed, StringComparison.Ordinal);
        Assert.Contains("Number", printed, StringComparison.Ordinal);
    }

    private async Task<DocumentSourceAndSegments> OpenAsync()
    {
        DocumentSource source = Save(CreateWorkbook());
        return new DocumentSourceAndSegments(source, await ExtractAsync(source));
    }

    private sealed record DocumentSourceAndSegments(DocumentSource Source, List<TextSegment> Segments);
}
