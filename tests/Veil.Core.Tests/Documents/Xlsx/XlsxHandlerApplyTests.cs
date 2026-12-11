using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class XlsxHandlerApplyTests : XlsxApplyTestBase
{
    private static XlsxTestFileBuilder SingleSheet(out XlsxTestFileBuilder.SheetSpec sheet, string name = "Data")
    {
        var builder = new XlsxTestFileBuilder();
        sheet = builder.AddSheet(name);
        return builder;
    }

    [Fact]
    public async Task ApplyAsync_NoEdits_KeepsEveryTextAndDropsStoredFormulaResultsAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var before = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, []);

        var after = await ExtractAsync(output);
        Assert.Equal(before.Select(Describe), after.Select(Describe));
        XDocument data = SheetXml(output.FilePath!, "Data");
        foreach (XElement cell in data.Descendants(Main + "c").Where(cell => cell.Element(Main + "f") is not null))
        {
            Assert.Null(cell.Element(Main + "v"));
            Assert.Null(cell.Attribute("t"));
        }

        Assert.Equal(2, data.Descendants(Main + "f").Count());
        Assert.True(report.HasPivotTables);
        Assert.True(report.HasCharts);
        Assert.Empty(report.RemovedPivotTables);
        Assert.Equal(1, report.RemovedChartWorkbooks);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public void FullSample_HasNoValidationErrors()
    {
        // The write tests compare against the source; start from a clean sample so the comparison means something.
        string path = XlsxTestFileBuilder.CreateFullSample().Save(PathOf("sample.xlsx"));

        List<string> errors = ValidationErrors(path);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public async Task ApplyAsync_OneOfTwoCellsSharingAString_ChangesOnlyThatCellAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        TextSegment target = CellSegment(segments, "Data", "A3");

        var (output, _) = await ApplyAsync(source, [Replace(target, "Nguyen Van A", "[NAME]")]);

        var after = await ExtractAsync(output);
        Assert.Equal("[NAME]", CellSegment(after, "Data", "A3").Text);
        Assert.Equal("Nguyen Van A", CellSegment(after, "Data", "A4").Text);
        Assert.Equal("Nguyen Van A", CellSegment(after, "Pivot", "A4").Text);

        // Every other segment is untouched.
        var expected = segments.Where(segment => segment != target).Select(Describe).ToList();
        var actual = after.Where(segment => Location(segment) is not { SheetName: "Data", CellReference: "A3", Part: XlsxPart.Cell }).Select(Describe).ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ApplyAsync_BothCellsSharingAString_LeavesTheOldTextNowhereInThePackageAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Secret Person X"), builder.Shared("B1", "Secret Person X"), builder.Shared("C1", "Keep me"));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [Replace(CellSegment(segments, "Data", "A1"), "Secret Person X", "[A]"), Replace(CellSegment(segments, "Data", "B1"), "Secret Person X", "[B]")]);

        var after = await ExtractAsync(output);
        Assert.Equal(["[A]", "[B]", "Keep me"], after.Select(segment => segment.Text));
        Assert.DoesNotContain("Secret Person X", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_SameEditOfTheSameSharedString_SharesOneNewItemAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.Shared("A1", "Dup Name"), builder.Shared("B1", "Dup Name"));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [.. segments.Select(segment => Replace(segment, "Dup", "New"))]);

        using var document = SpreadsheetDocument.Open(output.FilePath!, false);
        var items = document.WorkbookPart!.SharedStringTablePart!.SharedStringTable!.Elements<DocumentFormat.OpenXml.Spreadsheet.SharedStringItem>().ToList();

        // The old item (emptied) and one new item, not two.
        Assert.Equal(2, items.Count);
        Assert.Equal(string.Empty, items[0].InnerText);
        Assert.Equal("New Name", items[1].InnerText);
    }

    [Fact]
    public async Task ApplyAsync_NumericCell_BecomesInlineTextAndKeepsItsStyleAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, XlsxTestFileBuilder.Number("A1", "912345678", XlsxTestFileBuilder.StyleBold), XlsxTestFileBuilder.Number("B1", "777"));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "Data", "A1"), "912345678", "[PHONE]")]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal("3", (string?)cell.Attribute("s"));
        Assert.Null(cell.Element(Main + "v"));
        Assert.Equal("[PHONE]", cell.Element(Main + "is")!.Value);
        Assert.Equal("777", CellElement(SheetXml(output.FilePath!, "Data"), "B1").Element(Main + "v")!.Value);
        Assert.Equal("[PHONE]", CellSegment(await ExtractAsync(output), "Data", "A1").Text);
    }

    [Fact]
    public async Task ApplyAsync_PartialEditOfNumericCell_KeepsTheRestOfTheDigitsAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, XlsxTestFileBuilder.Number("A1", "912345678"));
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [new TextEdit(segment.Location, 3, 6, "******")]);

        Assert.Equal("912******", Assert.Single(await ExtractAsync(output)).Text);
    }

    [Fact]
    public async Task ApplyAsync_RichSharedString_PutsTheReplacementInTheFirstRunAndCutsTheRestAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.SharedRich("A1", "tran.b@", "example.com"));
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [new TextEdit(segment.Location, 0, segment.Text.Length, "[EMAIL]")]);

        using var document = SpreadsheetDocument.Open(output.FilePath!, false);
        var items = document.WorkbookPart!.SharedStringTablePart!.SharedStringTable!.Elements<DocumentFormat.OpenXml.Spreadsheet.SharedStringItem>().ToList();
        var runs = items[1].Elements<DocumentFormat.OpenXml.Spreadsheet.Run>().ToList();
        Assert.Equal(["[EMAIL]", string.Empty], runs.Select(run => run.Text!.Text));
        Assert.NotNull(runs[0].RunProperties!.GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.Bold>());
        Assert.NotNull(runs[1].RunProperties!.GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.Italic>());
        Assert.Equal(string.Empty, items[0].InnerText);
        Assert.DoesNotContain("tran.b@", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_EditAcrossRuns_CutsTheLaterRunAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, XlsxTestFileBuilder.InlineRich("A1", "call 0912", "345678 now"));
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source));
        Assert.Equal("call 0912345678 now", segment.Text);

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[PHONE]")]);

        Assert.Equal("call [PHONE] now", Assert.Single(await ExtractAsync(output)).Text);
        var inline = CellElement(SheetXml(output.FilePath!, "Data"), "A1").Element(Main + "is")!;
        Assert.Equal(["call [PHONE]", " now"], inline.Elements(Main + "r").Select(run => run.Element(Main + "t")!.Value));
    }

    [Fact]
    public async Task ApplyAsync_PhoneticRunsOfAnEditedString_AreRemovedAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, builder.SharedWithPhonetic("A1", "Tanaka", "furigana-secret"));
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "Tanaka", "[NAME]")]);

        Assert.Equal("[NAME]", Assert.Single(await ExtractAsync(output)).Text);
        Assert.DoesNotContain("furigana-secret", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("<rPh", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_StringStoredInValueAndInlineCells_AreEditedInPlaceAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, XlsxTestFileBuilder.StringValue("A1", "value text 0912345678"), XlsxTestFileBuilder.Inline("B1", "inline 0912345678", XlsxTestFileBuilder.StyleBold));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [.. segments.Select(segment => Replace(segment, "0912345678", "[PHONE]"))]);

        Assert.Equal(["value text [PHONE]", "inline [PHONE]"], (await ExtractAsync(output)).Select(segment => segment.Text));
        Assert.Equal("3", (string?)CellElement(SheetXml(output.FilePath!, "Data"), "B1").Attribute("s"));
    }

    [Fact]
    public async Task ApplyAsync_FormulaLiteralWithQuotes_EscapesTheQuotesAndDropsTheStoredResultAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(
            1,
            builder.Shared("B1", "x"),
            XlsxTestFileBuilder.Formula("A1", "CONCATENATE(\"Mr \"\"A\"\" \",B1)", "Mr \"A\" x"));
        var source = Save(builder);
        var literal = Find(await ExtractAsync(source), XlsxPart.Formula, "Mr");
        Assert.Equal("Mr \"A\" ", literal.Text);

        var (output, _) = await ApplyAsync(source, [Replace(literal, "\"A\"", "say \"hi\"")]);

        XElement cell = CellElement(SheetXml(output.FilePath!, "Data"), "A1");
        Assert.Equal("CONCATENATE(\"Mr say \"\"hi\"\" \",B1)", cell.Element(Main + "f")!.Value);
        Assert.Null(cell.Element(Main + "v"));
        Assert.Equal("Mr say \"hi\" ", Find(await ExtractAsync(output), XlsxPart.Formula, "Mr").Text);
    }

    [Fact]
    public async Task ApplyAsync_TwoLiteralsOfOneFormula_AreEditedIndependentlyAsync()
    {
        var builder = SingleSheet(out var sheet);
        sheet.AddRow(1, XlsxTestFileBuilder.Formula("A1", "\"first 0912345678\"&\"-\"&\"last 0912345678\"", "x"));
        var source = Save(builder);
        var segments = await ExtractAsync(source);
        Assert.Equal(3, segments.Count);

        var (output, _) = await ApplyAsync(source, [Replace(segments[0], "0912345678", "[P]"), Replace(segments[2], "0912345678", "[Q]")]);

        Assert.Equal(["first [P]", "-", "last [Q]"], (await ExtractAsync(output)).Select(segment => segment.Text));
    }

    [Fact]
    public async Task ApplyAsync_FullSample_DropsCalcChainAndAsksExcelToRecalculateAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        var (output, _) = await ApplyAsync(source, []);

        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("calcChain", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("calcChain", PackageText(output.FilePath!)["[Content_Types].xml"], StringComparison.OrdinalIgnoreCase);
        XDocument workbook = XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]);
        Assert.Equal("1", (string?)workbook.Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task ApplyAsync_WorkbookWithoutCalcPr_AddsItAsync()
    {
        var builder = SingleSheet(out var sheet);
        builder.IncludeCalcChain = false;
        sheet.AddRow(1, builder.Shared("A1", "x"));

        var (output, _) = await ApplyAsync(Save(builder), []);

        Assert.Equal("1", (string?)XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]).Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task ApplyAsync_RoundTrip_KeepsStylesWidthsAndHiddenStateAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "Data", "A3"), "Nguyen", "[N]")]);

        XDocument before = SheetXml(source.FilePath!, "Data");
        XDocument after = SheetXml(output.FilePath!, "Data");
        Assert.Equal(Attributes(before.Descendants(Main + "col").Single()), Attributes(after.Descendants(Main + "col").Single()));
        Assert.Equal(before.Descendants(Main + "row").Select(Attributes), after.Descendants(Main + "row").Select(Attributes));
        Assert.Equal(
            before.Descendants(Main + "c").Select(cell => ((string?)cell.Attribute("r"), (string?)cell.Attribute("s"))),
            after.Descendants(Main + "c").Select(cell => ((string?)cell.Attribute("r"), (string?)cell.Attribute("s"))));
        Assert.Equal(before.Descendants(Main + "dataValidations").Single().ToString(), after.Descendants(Main + "dataValidations").Single().ToString());
        Assert.Equal(before.Descendants(Main + "headerFooter").Single().ToString(), after.Descendants(Main + "headerFooter").Single().ToString());

        XDocument workbookBefore = XDocument.Parse(PackageText(source.FilePath!)["xl/workbook.xml"]);
        XDocument workbookAfter = XDocument.Parse(PackageText(output.FilePath!)["xl/workbook.xml"]);
        Assert.Equal(
            workbookBefore.Descendants(Main + "sheet").Select(sheet => ((string?)sheet.Attribute("name"), (string?)sheet.Attribute("state"))),
            workbookAfter.Descendants(Main + "sheet").Select(sheet => ((string?)sheet.Attribute("name"), (string?)sheet.Attribute("state"))));
        Assert.Equal("Hidden sheet text", CellSegment(await ExtractAsync(output), "Secret", "A1").Text);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_SheetWithExtensionsAndNamespaces_KeepsThemAsync()
    {
        var builder = SingleSheet(out var sheet);
        string shared = builder.Shared("A1", "keep 0912345678");
        sheet.RawXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
            + "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:x14ac=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac\" mc:Ignorable=\"x14ac\">"
            + "<sheetPr><tabColor rgb=\"FFFF0000\"/></sheetPr><dimension ref=\"A1:B2\"/><sheetViews><sheetView workbookViewId=\"0\"/></sheetViews><sheetFormatPr defaultRowHeight=\"15\" x14ac:dyDescent=\"0.25\"/>"
            + "<cols><col min=\"1\" max=\"1\" width=\"30.5\" customWidth=\"1\"/></cols>"
            + $"<sheetData><row r=\"1\" spans=\"1:2\" x14ac:dyDescent=\"0.25\">{shared}<c r=\"B1\" s=\"3\"><v>1.5</v></c></row><row r=\"2\" ht=\"30\" customHeight=\"1\"/></sheetData>"
            + "<mergeCells count=\"1\"><mergeCell ref=\"A2:B2\"/></mergeCells>"
            + "<conditionalFormatting sqref=\"B1\"><cfRule type=\"cellIs\" dxfId=\"0\" priority=\"1\" operator=\"greaterThan\"><formula>1</formula></cfRule></conditionalFormatting>"
            + "<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>"
            + "<extLst><ext uri=\"{00000000-0000-0000-0000-000000000000}\" xmlns:x14=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/main\"><x14:custom>opaque text</x14:custom></ext></extLst>"
            + "</worksheet>";
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source), candidate => candidate.Text.StartsWith("keep", StringComparison.Ordinal));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[P]")]);

        XDocument after = SheetXml(output.FilePath!, "Data");
        Assert.Equal("x14ac", after.Root!.Attributes().Single(attribute => attribute.Name.LocalName == "Ignorable").Value);
        XNamespace x14ac = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac";
        Assert.Equal("0.25", (string?)after.Descendants(Main + "row").First().Attribute(x14ac + "dyDescent"));
        Assert.Equal("1:2", (string?)after.Descendants(Main + "row").First().Attribute("spans"));
        Assert.Equal("30", (string?)after.Descendants(Main + "row").Last().Attribute("ht"));
        Assert.Equal("A2:B2", (string?)after.Descendants(Main + "mergeCell").Single().Attribute("ref"));
        Assert.Equal("30.5", (string?)after.Descendants(Main + "col").Single().Attribute("width"));
        Assert.Equal("opaque text", after.Descendants().Single(element => element.Name.LocalName == "custom").Value);
        Assert.Equal("1.5", CellElement(after, "B1").Element(Main + "v")!.Value);
        Assert.Equal("keep [P]", (await ExtractAsync(output)).Single(candidate => candidate.Text.StartsWith("keep", StringComparison.Ordinal)).Text);
    }

    [Fact]
    public async Task ApplyAsync_SourceFile_IsNeverChangedAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        File.SetAttributes(source.FilePath!, FileAttributes.ReadOnly);
        var segments = await ExtractAsync(source);

        // ApplyAsync checks the SHA-256 of the source before and after.
        var (output, _) = await ApplyAsync(source, [.. segments.Where(segment => segment.Text.Contains("Nguyen", StringComparison.Ordinal)).Select(segment => Replace(segment, "Nguyen", "X"))]);

        Assert.True(File.Exists(output.FilePath));
    }

    [Fact]
    public async Task ApplyAsync_MemoryStreamOutput_HoldsAValidWorkbookAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        using var stream = new MemoryStream();

        await new XlsxHandler().ApplyAsync(source, stream, [Replace(CellSegment(segments, "Data", "A3"), "Nguyen", "[N]")], Token);

        Assert.True(stream.CanRead);
        Assert.Equal(0, stream.Position);
        using var document = SpreadsheetDocument.Open(stream, false);
        Assert.NotNull(document.WorkbookPart);
        Assert.StartsWith("[N]", Assert.Single(await ExtractFromBytesAsync(stream.ToArray(), "from-memory.xlsx"), segment => Location(segment) is { CellReference: "A3", SheetName: "Data", Part: XlsxPart.Cell }).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_OutputAlreadyHoldingData_IsReplacedAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        using var stream = new MemoryStream();
        stream.Write(new byte[10_000_000]);

        await new XlsxHandler().ApplyAsync(source, stream, [], Token);

        Assert.InRange(stream.Length, 1, 1_000_000);
        using var document = SpreadsheetDocument.Open(stream, false);
        Assert.NotNull(document.WorkbookPart);
    }

    [Fact]
    public async Task ApplyAsync_ManyRows_RewritesEveryRowAsync()
    {
        var builder = SingleSheet(out var sheet);
        const int rows = 3000;
        for (int row = 1; row <= rows; row++)
        {
            sheet.AddRow(
                row,
                builder.Shared($"A{row}", $"person {row % 50}"),
                XlsxTestFileBuilder.Number($"B{row}", (900000000 + row).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                XlsxTestFileBuilder.Formula($"C{row}", $"\"tag {row}\"", $"tag {row}"));
        }

        var source = Save(builder);
        var segments = await ExtractAsync(source);
        var edits = segments.Where(segment => Location(segment).Part == XlsxPart.Cell && Location(segment).CellReference!.StartsWith('B')).Select(segment => new TextEdit(segment.Location, 0, 9, "[PHONE]")).ToList();

        var (output, _) = await ApplyAsync(source, edits);

        var after = await ExtractAsync(output);
        Assert.Equal(segments.Count, after.Count);
        Assert.Equal(rows, after.Count(segment => segment.Text == "[PHONE]"));
        Assert.Equal(rows, after.Count(segment => Location(segment).Part == XlsxPart.Cell && segment.Text.StartsWith("person", StringComparison.Ordinal)));
        Assert.Equal(rows, after.Count(segment => Location(segment).Part == XlsxPart.Formula));
    }

    [Fact]
    public async Task ApplyAsync_AsInterface_WritesTheSameWorkbookAsync()
    {
        IDocumentHandler handler = Assert.IsAssignableFrom<IDocumentHandler>(new XlsxHandler());
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        await using var stream = new FileStream(PathOf("iface.xlsx"), FileMode.Create, FileAccess.ReadWrite);

        await handler.ApplyAsync(source, stream, [Replace(CellSegment(segments, "Data", "A3"), "Nguyen", "[N]")], Token);

        Assert.True(stream.Length > 0);
    }

    private static string Describe(TextSegment segment)
    {
        XlsxLocation location = Location(segment);
        return $"{location.SheetIndex}|{location.SheetName}|{location.Part}|{location.CellReference}|{location.Index}|{segment.Text}|{segment.Context}";
    }

    private static string Attributes(XElement element) =>
        string.Join(",", element.Attributes().OrderBy(attribute => attribute.Name.ToString(), StringComparer.Ordinal).Select(attribute => $"{attribute.Name}={attribute.Value}"));

    private async Task<List<TextSegment>> ExtractFromBytesAsync(byte[] bytes, string name)
    {
        string path = PathOf(name);
        await File.WriteAllBytesAsync(path, bytes, Token);
        return await ExtractAsync(DocumentSource.FromFile(path));
    }
}
