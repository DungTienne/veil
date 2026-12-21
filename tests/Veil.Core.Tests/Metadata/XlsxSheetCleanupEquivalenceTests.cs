using System.Text;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Metadata;

/// <summary>
/// The rules of the sheets (printer links, hidden rows and columns) can be applied while the worksheets are written, so the
/// metadata step does not write them again. The result must be the same as the old way: write without them, then clean.
/// </summary>
public sealed class XlsxSheetCleanupEquivalenceTests : XlsxApplyTestBase
{
    private const string PrinterMarker = "PRINTER-OF-AN-NGUYEN";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static MetadataOptions Options(bool enabled, bool unhide, bool comments) =>
        new(enabled, Authors: true, CompanyManager: true, comments, CustomProperties: false, unhide);

    private static XlsxSheetCleanup? CleanupOf(MetadataOptions options) =>
        options.Enabled ? new XlsxSheetCleanup(RemovePrinterLinks: true, Unhide: options.UnhideSheets) : null;

    // A workbook of the sample that has every kind of part (tables, hyperlinks, header and footer, pivot table, chart), with an
    // outline sheet (collapsed groups, a column of width 0), a chart sheet and printer settings: on two sheets and in a custom view.
    private string CreateRichSource()
    {
        XlsxTestFileBuilder builder = XlsxTestFileBuilder.CreateFullSample();
        XlsxTestFileBuilder.SheetSpec outline = builder.AddSheet("Outline");
        outline.ColumnsXml = "<cols><col min=\"1\" max=\"1\" width=\"0\" customWidth=\"1\" hidden=\"1\" collapsed=\"1\"/>"
            + "<col min=\"2\" max=\"2\" width=\"12\" customWidth=\"1\" outlineLevel=\"1\" hidden=\"true\"/>"
            + "<col min=\"3\" max=\"3\" width=\"0\" customWidth=\"1\"/>"
            + "<col min=\"4\" max=\"4\" width=\"8\" customWidth=\"1\" hidden=\"0\"/></cols>";
        outline.Rows.Add($"<row r=\"1\" spans=\"1:3\" outlineLevel=\"1\" hidden=\"1\">{builder.Shared("A1", "Grouped one")}</row>");
        outline.Rows.Add($"<row r=\"2\" outlineLevel=\"1\" hidden=\"true\">{builder.Shared("A2", "Grouped two")}</row>");
        outline.Rows.Add($"<row r=\"3\" collapsed=\"1\" hidden=\"0\">{builder.Shared("A3", "Collapsed summary")}</row>");
        outline.AddRow(4, builder.Shared("A4", "Visible"));
        builder.AddChartSheet("Chart sheet", new XlsxTestFileBuilder.ChartSpec("Chart title", "Axis title"));
        string path = builder.Save(PathOf("rich.xlsx"));

        using var document = SpreadsheetDocument.Open(path, true);
        WorkbookPart workbook = document.WorkbookPart!;
        foreach ((string name, string marker, bool customView) in new[] { ("Data", "<headerFooter", false), ("Outline", "</worksheet>", true) })
        {
            Sheet sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().First(candidate => candidate.Name == name);
            var part = (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!);
            SpreadsheetPrinterSettingsPart printer = part.AddNewPart<SpreadsheetPrinterSettingsPart>();
            Feed(printer, Encoding.UTF8.GetBytes(PrinterMarker));
            string id = part.GetIdOfPart(printer);
            string xml = ReadText(part);
            if (customView)
            {
                xml = xml.Replace("</sheetData>", $"</sheetData><customSheetViews><customSheetView guid=\"{{11111111-2222-3333-4444-555555555555}}\"><pageSetup paperSize=\"9\" r:id=\"{id}\"/></customSheetView></customSheetViews>", StringComparison.Ordinal);
            }

            string setup = $"<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/><pageSetup paperSize=\"9\" r:id=\"{id}\"/>";
            Feed(part, Encoding.UTF8.GetBytes(xml.Replace(marker, setup + marker, StringComparison.Ordinal)));
        }

        return path;
    }

    private static string ReadText(OpenXmlPart part)
    {
        using var reader = new StreamReader(part.GetStream(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void Feed(OpenXmlPart part, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        part.FeedData(stream);
    }

    private string CreateSource(bool rich) =>
        rich ? CreateRichSource() : MetadataXlsxFixture.Create(PathOf("fixture.xlsx"), "Gọi 0912345678", "an.nguyen@example.com", "0987654321");

    private static async Task<List<TextEdit>> EditsOfAsync(string source)
    {
        List<TextSegment> segments = await ExtractAsync(DocumentSource.FromFile(source));
        return XlsxMetadataCleanerTests.BuildDefaultEdits(segments, out _, out _);
    }

    // The old way: the writer copies the sheets, then the cleaner writes every one of them again.
    private async Task<(string Path, MetadataReport Report)> ExportOldWayAsync(string source, IReadOnlyList<TextEdit> edits, MetadataOptions options)
    {
        string path = PathOf("old.xlsx");
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        _ = await new XlsxHandler().ApplyWithReportAsync(DocumentSource.FromFile(source), stream, edits, Token);
        MetadataReport report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, options, Token);
        return (path, report);
    }

    // The new way: the writer applies the rules, the cleaner only does what the writer could not.
    private async Task<(string Path, MetadataReport Report, XlsxApplyReport Written)> ExportNewWayAsync(string source, IReadOnlyList<TextEdit> edits, MetadataOptions options)
    {
        string path = PathOf("new.xlsx");
        XlsxSheetCleanup? cleanup = CleanupOf(options);
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        XlsxApplyReport written = await new XlsxHandler().ApplyWithReportAsync(DocumentSource.FromFile(source), stream, edits, cleanup, Token);
        MetadataReport report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, options, cleanup is null ? null : written.ShownRowsAndColumns, Token);
        return (path, report, written);
    }

    // The packages are compared as XML: the SDK writes the namespace declarations in no fixed order and gives new relationships
    // random ids, so the text of two runs of the same export differs. A relationship id of a part is replaced by what it points at.
    private static void AssertSamePackage(string oldPath, string newPath)
    {
        Assert.Equal(EntryNames(oldPath).Order(StringComparer.Ordinal), EntryNames(newPath).Order(StringComparer.Ordinal));
        Dictionary<string, string> oldParts = PackageText(oldPath);
        Dictionary<string, string> newParts = PackageText(newPath);
        Assert.Equal(oldParts.Keys.Order(StringComparer.Ordinal), newParts.Keys.Order(StringComparer.Ordinal));
        foreach (string name in oldParts.Keys)
        {
            string expected = Canonical(name, oldParts);
            string actual = Canonical(name, newParts);
            Assert.True(string.Equals(expected, actual, StringComparison.Ordinal), $"The part {name} differs.\nOLD: {expected}\nNEW: {actual}");
        }
    }

    private static string Canonical(string name, Dictionary<string, string> parts)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(parts[name]);
        }
        catch (System.Xml.XmlException)
        {
            return parts[name];
        }

        bool isRelationships = name.EndsWith(".rels", StringComparison.Ordinal);
        Dictionary<string, string> targets = [];
        if (!isRelationships)
        {
            string folder = name.Contains('/', StringComparison.Ordinal) ? name[..name.LastIndexOf('/')] : string.Empty;
            string relsName = $"{(folder.Length > 0 ? folder + "/" : string.Empty)}_rels/{name[(folder.Length > 0 ? folder.Length + 1 : 0)..]}.rels";
            if (parts.TryGetValue(relsName, out string? rels))
            {
                foreach (XElement relationship in XDocument.Parse(rels).Descendants())
                {
                    if (relationship.Attribute("Id") is { } id)
                    {
                        targets[id.Value] = $"{(string?)relationship.Attribute("Type")}|{(string?)relationship.Attribute("Target")}";
                    }
                }
            }
        }

        var builder = new StringBuilder();
        Write(document.Root!, builder, isRelationships || name == "[Content_Types].xml", isRelationships, targets);
        return builder.ToString();
    }

    private static void Write(XElement element, StringBuilder builder, bool sortChildren, bool dropIds, Dictionary<string, string> targets)
    {
        builder.Append('<').Append(element.Name);
        foreach (XAttribute attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && !(dropIds && attribute.Name.LocalName == "Id")).OrderBy(attribute => attribute.Name.ToString(), StringComparer.Ordinal))
        {
            string value = attribute.Name.NamespaceName == RelationshipsNamespace && targets.TryGetValue(attribute.Value, out string? target) ? target : attribute.Value;
            builder.Append(' ').Append(attribute.Name).Append('=').Append(value);
        }

        builder.Append('>');
        var children = new List<string>();
        foreach (XNode node in element.Nodes())
        {
            if (node is XElement child)
            {
                var childBuilder = new StringBuilder();
                Write(child, childBuilder, sortChildren, dropIds, targets);
                children.Add(childBuilder.ToString());
            }
            else if (node is XText text)
            {
                children.Add(text.Value);
            }
        }

        if (sortChildren)
        {
            children.Sort(StringComparer.Ordinal);
        }

        builder.AppendJoin(string.Empty, children).Append("</").Append(element.Name).Append('>');
    }
    private static void AssertSameReport(MetadataReport expected, MetadataReport actual)
    {
        Assert.All(Enum.GetValues<MetadataCategory>(), category => Assert.Equal(expected.Count(category), actual.Count(category)));
    }

    // Every relationship id that a sheet uses must be in the relationships of the sheet (no link to a removed part).
    private static void AssertNoDanglingRelationshipIds(string path)
    {
        Dictionary<string, string> parts = PackageText(path);
        foreach ((string name, string xml) in parts.Where(part => part.Key.StartsWith("xl/worksheets/", StringComparison.Ordinal) && part.Key.EndsWith(".xml", StringComparison.Ordinal) && !part.Key.Contains("_rels", StringComparison.Ordinal)))
        {
            string relsName = $"xl/worksheets/_rels/{System.IO.Path.GetFileName(name)}.rels";
            HashSet<string> known = parts.TryGetValue(relsName, out string? rels)
                ? [.. XDocument.Parse(rels).Descendants().Select(element => (string?)element.Attribute("Id")).OfType<string>()]
                : [];
            foreach (XAttribute attribute in XDocument.Parse(xml).Descendants().Attributes().Where(attribute => attribute.Name.NamespaceName == RelationshipsNamespace))
            {
                Assert.Contains(attribute.Value, known);
            }
        }
    }

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, false)]
    public async Task ApplyWithCleanup_AnyOptions_GivesTheSamePackageAndReportAsTheOldWayAsync(bool rich, bool enabled, bool unhide, bool comments)
    {
        string source = CreateSource(rich);
        string hashBefore = Hash(source);
        List<TextEdit> edits = await EditsOfAsync(source);
        Assert.NotEmpty(edits);
        MetadataOptions options = Options(enabled, unhide, comments);

        (string oldPath, MetadataReport oldReport) = await ExportOldWayAsync(source, edits, options);
        (string newPath, MetadataReport newReport, _) = await ExportNewWayAsync(source, edits, options);

        AssertSamePackage(oldPath, newPath);
        AssertSameReport(oldReport, newReport);
        Assert.Equal(hashBefore, Hash(source));
        AssertNoNewValidationErrors(source, newPath);
        if (enabled)
        {
            Assert.DoesNotContain(EntryNames(newPath), name => name.Contains("printerSettings", StringComparison.Ordinal));
            Assert.DoesNotContain(PrinterMarker, AllText(newPath), StringComparison.Ordinal);
            AssertNoDanglingRelationshipIds(newPath);
            Assert.All(PackageText(newPath).Where(part => part.Key.StartsWith("xl/worksheets/", StringComparison.Ordinal) && part.Key.EndsWith(".xml", StringComparison.Ordinal)), part =>
                Assert.All(XDocument.Parse(part.Value).Descendants().Where(element => element.Name.LocalName == "pageSetup"), pageSetup => Assert.Null(pageSetup.Attribute(XName.Get("id", RelationshipsNamespace)))));
        }
    }

    [Fact]
    public async Task ApplyWithCleanup_UnhideOn_ShowsRowsAndColumnsInTheWriterAndCountsThemOnceAsync()
    {
        string source = CreateSource(rich: true);

        (string path, MetadataReport report, XlsxApplyReport written) = await ExportNewWayAsync(source, [], Options(enabled: true, unhide: true, comments: true));

        // Data: a hidden column and a hidden row; Outline: a hidden column, a hidden="true" column, two hidden rows ("hidden=0" is not counted).
        Assert.Equal(2 + 4, written.ShownRowsAndColumns);
        Assert.Equal(written.ShownRowsAndColumns + 1, report.Count(MetadataCategory.HiddenSheets));
        Assert.All(PackageText(path).Where(part => part.Key.StartsWith("xl/worksheets/", StringComparison.Ordinal) && part.Key.EndsWith(".xml", StringComparison.Ordinal)), part =>
        {
            Assert.DoesNotContain("hidden=", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("collapsed=", part.Value, StringComparison.Ordinal);
        });
        XElement[] columns = [.. SheetXml(path, "Outline").Descendants(Main + "col")];
        Assert.Equal(["9.140625", "12", "9.140625", "8"], columns.Select(column => (string?)column.Attribute("width")).ToArray());
    }

    [Fact]
    public async Task ApplyWithCleanup_UnhideOff_LeavesHiddenRowsAndColumnsButDropsThePrinterLinksAsync()
    {
        string source = CreateSource(rich: true);

        (string path, MetadataReport report, XlsxApplyReport written) = await ExportNewWayAsync(source, [], Options(enabled: true, unhide: false, comments: true));

        Assert.Equal(0, written.ShownRowsAndColumns);
        Assert.Equal(0, report.Count(MetadataCategory.HiddenSheets));
        XElement[] outlineRows = [.. SheetXml(path, "Outline").Descendants(Main + "row")];
        Assert.Equal("1", (string?)outlineRows[0].Attribute("hidden"));
        Assert.Equal("1", (string?)outlineRows[2].Attribute("collapsed"));
        Assert.Equal("0", (string?)SheetXml(path, "Outline").Descendants(Main + "col").First().Attribute("width"));
        AssertNoDanglingRelationshipIds(path);
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("printerSettings", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApplyWithCleanup_MasterSwitchOff_CopiesTheSheetsAsTheyAreAsync()
    {
        string source = CreateSource(rich: true);
        MetadataOptions options = Options(enabled: false, unhide: true, comments: true);

        (string path, _, XlsxApplyReport written) = await ExportNewWayAsync(source, [], options);

        Assert.Equal(0, written.ShownRowsAndColumns);
        Assert.Contains(EntryNames(path), name => name.Contains("printerSettings", StringComparison.Ordinal));
        Assert.Contains(SheetXml(path, "Outline").Descendants(Main + "row"), row => row.Attribute("hidden") is not null);
        AssertNoDanglingRelationshipIds(path);
    }

    [Fact]
    public async Task ApplyWithCleanup_NotesRemovedWithTheirLegacyDrawing_StillDropsTheDrawingElementAsync()
    {
        // The Second sheet of the fixture holds only notes in its VML drawing: the writer cannot know the drawing goes.
        string source = CreateSource(rich: false);

        (string path, _, _) = await ExportNewWayAsync(source, [], Options(enabled: true, unhide: true, comments: true));

        Assert.Empty(SheetXml(path, "Second").Descendants(Main + "legacyDrawing"));
        Assert.Single(SheetXml(path, "Second").Descendants(Main + "legacyDrawingHF"));
        Assert.Single(SheetXml(path, "Data").Descendants(Main + "legacyDrawing"));
        AssertNoDanglingRelationshipIds(path);
    }

    [Fact]
    public async Task CleanAsync_WorksheetNoSheetEntryPointsAt_IsStillCleanedAsync()
    {
        // The writer only writes the worksheets that the workbook lists, so a stray worksheet part is left to the cleaner.
        string source = CreateSource(rich: false);
        using (var document = SpreadsheetDocument.Open(source, true))
        {
            WorksheetPart stray = document.WorkbookPart!.AddNewPart<WorksheetPart>();
            Feed(stray, Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
                + "<sheetData><row r=\"1\" hidden=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>STRAY-MARKER</t></is></c></row></sheetData></worksheet>"));
        }

        string path = PathOf("stray.xlsx");
        File.Copy(source, path, overwrite: true);
        MetadataReport report;
        await using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, Options(enabled: true, unhide: true, comments: true), shownByWriter: 0, Token);
        }

        string strayXml = Assert.Single(PackageText(path), part => part.Value.Contains("STRAY-MARKER", StringComparison.Ordinal)).Value;
        Assert.DoesNotContain("hidden=", strayXml, StringComparison.Ordinal);
        Assert.True(report.Count(MetadataCategory.HiddenSheets) >= 1);
    }

    [Fact]
    public async Task CleanAsync_ShownByWriterNull_RewritesEverySheetLikeBeforeAsync()
    {
        string source = CreateSource(rich: false);
        string old = PathOf("old.xlsx");
        File.Copy(source, old, overwrite: true);
        MetadataReport withoutArgument;
        await using (var stream = new FileStream(old, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            withoutArgument = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, Options(enabled: true, unhide: true, comments: true), Token);
        }

        string explicitNull = PathOf("null.xlsx");
        File.Copy(source, explicitNull, overwrite: true);
        MetadataReport withNull;
        await using (var stream = new FileStream(explicitNull, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            withNull = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, Options(enabled: true, unhide: true, comments: true), shownByWriter: null, Token);
        }

        AssertSamePackage(old, explicitNull);
        AssertSameReport(withoutArgument, withNull);
        Assert.Equal(6, withoutArgument.Count(MetadataCategory.HiddenSheets));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ApplyWithCleanup_XlsSource_GivesTheSamePackageAndReportAsTheOldWayAsync(bool enabled, bool unhide)
    {
        DocumentSource source = DocumentSource.FromFile(Veil.Core.Tests.Documents.Xls.XlsFixtures.Path("basic.xls"));
        MetadataOptions options = Options(enabled, unhide, comments: true);
        string hashBefore = Hash(source.FilePath!);

        string oldPath = PathOf("old.xlsx");
        MetadataReport oldReport;
        await using (var stream = new FileStream(oldPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            _ = await new XlsHandler().ApplyWithReportAsync(source, stream, [], Token);
            oldReport = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xls, options, Token);
        }

        string newPath = PathOf("new.xlsx");
        MetadataReport newReport;
        XlsApplyReport written;
        XlsxSheetCleanup? cleanup = CleanupOf(options);
        await using (var stream = new FileStream(newPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            written = await new XlsHandler().ApplyWithReportAsync(source, stream, [], cleanup, Token);
            newReport = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xls, options, cleanup is null ? null : written.ShownRowsAndColumns, Token);
        }

        AssertSamePackage(oldPath, newPath);
        AssertSameReport(oldReport, newReport);
        Assert.Equal(hashBefore, Hash(source.FilePath!));
        if (enabled && unhide)
        {
            Assert.True(written.ShownRowsAndColumns >= 2, "A hidden row and a hidden column are expected.");
        }
    }
}
