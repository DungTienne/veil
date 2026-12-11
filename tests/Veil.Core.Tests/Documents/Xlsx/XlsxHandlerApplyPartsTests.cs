using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed partial class XlsxHandlerApplyPartsTests : XlsxApplyTestBase
{
    private static readonly string[] _sensitiveValues = ["0912345678", "912345678", "0987654321", "a.nguyen@example.com", "tran.b@example.com"];

    [GeneratedRegex("<a:t>([^<]*)</a:t>")]
    private static partial Regex DrawingTextPattern();

    [Fact]
    public async Task ApplyAsync_PivotTable_IsEmptiedAndRefreshedOnOpenAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());

        var (output, report) = await ApplyAsync(source, []);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        Assert.DoesNotContain(parts.Keys, name => name.Contains("pivotCacheRecords", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("pivotCacheRecords", parts["[Content_Types].xml"], StringComparison.Ordinal);
        string cacheName = Assert.Single(parts.Keys, name => name.Contains("pivotCacheDefinition", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        XDocument cache = XDocument.Parse(parts[cacheName]);
        XElement definition = cache.Root!;
        Assert.Equal("1", (string?)definition.Attribute("refreshOnLoad"));
        Assert.Equal("0", (string?)definition.Attribute("saveData"));
        Assert.Null(definition.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == "id"));
        Assert.All(definition.Descendants(Main + "sharedItems"), items =>
        {
            Assert.Empty(items.Elements());
            Assert.Null(items.Attribute("count"));
            Assert.Null(items.Attribute("minValue"));
            Assert.Null(items.Attribute("maxValue"));
        });
        Assert.DoesNotContain("Nguyen Van A", parts[cacheName], StringComparison.Ordinal);

        string tableName = Assert.Single(parts.Keys, name => name.Contains("pivotTable", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        XDocument table = XDocument.Parse(parts[tableName]);
        Assert.Empty(table.Descendants(Main + "rowItems"));
        Assert.Empty(table.Descendants(Main + "colItems"));
        Assert.All(table.Descendants(Main + "pivotField").Select(field => field.Element(Main + "items")).Where(items => items is not null), items =>
            Assert.Equal("default", (string?)Assert.Single(items!.Elements()).Attribute("t")));
        Assert.True(report.HasPivotTables);
        Assert.Empty(report.RemovedPivotTables);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
        Assert.Equal("Nguyen Van A", CellSegment(await ExtractAsync(output), "Pivot", "A4").Text);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ApplyAsync_PivotPartFailsValidation_RemovesThePivotTableAndItsCacheAsync(bool cacheInvalid, bool tableInvalid)
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var handler = new XlsxHandler(new XlsxWriter(_ => part =>
            !((cacheInvalid && part is PivotTableCacheDefinitionPart) || (tableInvalid && part is PivotTablePart))));

        var (output, report) = await ApplyAsync(source, [], handler);

        Assert.Equal(["Pivot"], report.RemovedPivotTables);
        Assert.True(report.HasPivotTables);
        Dictionary<string, string> parts = PackageText(output.FilePath!);
        Assert.DoesNotContain(parts.Keys, name => name.Contains("pivotTable", StringComparison.OrdinalIgnoreCase) || name.Contains("pivotCache", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("pivot", parts["[Content_Types].xml"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pivotCache", parts["xl/workbook.xml"], StringComparison.Ordinal);
        Assert.DoesNotContain("pivot", string.Concat(parts.Where(entry => entry.Key.EndsWith(".rels", StringComparison.Ordinal)).Select(entry => entry.Value)), StringComparison.OrdinalIgnoreCase);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);

        // The cells that showed the table stay as plain values.
        Assert.Equal("Tran Thi B", CellSegment(await ExtractAsync(output), "Pivot", "A5").Text);
    }

    [Fact]
    public async Task ApplyAsync_Chart_LosesItsCachesAndEmbeddedWorkbookButKeepsFormulasAndTitlesAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        Assert.Contains(EntryNames(source.FilePath!), name => name.Contains("embeddings/", StringComparison.Ordinal));

        var (output, report) = await ApplyAsync(source, []);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        string chartName = Assert.Single(parts.Keys, name => name.Contains("charts/chart", StringComparison.Ordinal) && !name.Contains("_rels", StringComparison.Ordinal));
        string chart = parts[chartName];
        Assert.DoesNotContain("strCache", chart, StringComparison.Ordinal);
        Assert.DoesNotContain("numCache", chart, StringComparison.Ordinal);
        Assert.DoesNotContain("externalData", chart, StringComparison.Ordinal);
        Assert.Contains("<c:f>Pivot!$A$4:$A$5</c:f>", chart, StringComparison.Ordinal);
        Assert.Contains("Chart title text", chart, StringComparison.Ordinal);
        Assert.DoesNotContain("Nguyen Van A", chart, StringComparison.Ordinal);
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("embeddings/", StringComparison.Ordinal));
        Assert.DoesNotContain("embeddings", string.Concat(parts.Where(entry => entry.Key.EndsWith(".rels", StringComparison.Ordinal)).Select(entry => entry.Value)), StringComparison.Ordinal);
        Assert.True(report.HasCharts);
        Assert.Equal(1, report.RemovedChartWorkbooks);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_ChartSheet_EditsItsTitleAndRemovesItsCopiesAsync()
    {
        var builder = new XlsxTestFileBuilder { IncludeCalcChain = false };
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "x"));
        builder.AddChartSheet("Chart", new XlsxTestFileBuilder.ChartSpec("Report for 0912345678", "Axis", "Box 0987654321", EmbeddedWorkbook: true));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(
            source,
            [Replace(Find(segments, XlsxPart.Chart, "Report"), "0912345678", "[P]"), Replace(Find(segments, XlsxPart.Chart, "Box"), "0987654321", "[Q]")]);

        var after = await ExtractAsync(output);
        Assert.Equal("Report for [P]", Find(after, XlsxPart.Chart, "Report").Text);
        Assert.Equal("Box [Q]", Find(after, XlsxPart.Chart, "Box").Text);
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("embeddings/", StringComparison.Ordinal));
        Assert.Equal(1, report.RemovedChartWorkbooks);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_HyperlinkTargetTooltipAndDisplay_AreEditedAndTheOldTargetsDroppedAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        var hyperlinks = segments.Where(segment => Location(segment).Part == XlsxPart.Hyperlink).ToList();
        Assert.Equal(4, hyperlinks.Count);
        var edits = new List<TextEdit>
        {
            Replace(Find(hyperlinks, XlsxPart.Hyperlink, "mailto:"), "a.nguyen@example.com", "[EMAIL]"),
            Replace(Find(hyperlinks, XlsxPart.Hyperlink, "Write to"), "a.nguyen@example.com", "[EMAIL]"),
            Replace(Find(hyperlinks, XlsxPart.Hyperlink, "https://"), "0912345678", "[PHONE]"),
            Replace(Find(hyperlinks, XlsxPart.Hyperlink, "Open profile"), "profile", "link"),
        };

        var (output, _) = await ApplyAsync(source, edits);

        string relationships = PackageText(output.FilePath!)["xl/worksheets/_rels/sheet1.xml.rels"];
        Assert.Contains("mailto%3A%5BEMAIL%5D", relationships, StringComparison.Ordinal);
        Assert.Contains("profile/%5BPHONE%5D", relationships, StringComparison.Ordinal);
        Assert.DoesNotContain("a.nguyen", relationships, StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", relationships, StringComparison.Ordinal);
        using (var document = SpreadsheetDocument.Open(output.FilePath!, false))
        {
            WorksheetPart data = document.WorkbookPart!.WorksheetParts.First(part => part.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Hyperlink>().Any());
            Assert.Equal(
                ["https://example.com/profile/%5BPHONE%5D", "mailto%3A%5BEMAIL%5D"],
                data.HyperlinkRelationships.Select(relationship => relationship.Uri.OriginalString).Order(StringComparer.Ordinal));
            var links = data.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Hyperlink>().ToList();
            Assert.Equal("Write to [EMAIL]", links.Single(link => link.Reference?.Value == "C3").Tooltip?.Value);
            Assert.Equal("Open link", links.Single(link => link.Reference?.Value == "A3").Display?.Value);
            Assert.All(links.Where(link => link.Id?.Value is not null), link => Assert.NotNull(data.GetReferenceRelationship(link.Id!.Value!)));
        }

        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditedCellWithALink_MakesTheDisplayTextFollowTheCellAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "Data", "C3"), "a.nguyen@example.com", "[EMAIL]")]);

        using var document = SpreadsheetDocument.Open(output.FilePath!, false);
        var link = document.WorkbookPart!.WorksheetParts.SelectMany(part => part.Worksheet!.Descendants<DocumentFormat.OpenXml.Spreadsheet.Hyperlink>()).Single(candidate => candidate.Reference?.Value == "C3");
        Assert.Equal("[EMAIL]", link.Display?.Value);
    }

    [Fact]
    public async Task ApplyAsync_AltText_IsEditedInBothBranchesOfAlternateContentAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        var edits = new List<TextEdit>
        {
            Replace(Find(segments, XlsxPart.AltText, "Photo of"), "0912345678", "[PHONE]"),
            Replace(Find(segments, XlsxPart.AltText, "Customer photo"), "photo", "image"),
            Replace(Find(segments, XlsxPart.AltText, "Alternate alt text"), "0987654321", "[ID]"),
        };

        var (output, _) = await ApplyAsync(source, edits);

        string drawing = PackageText(output.FilePath!)["xl/drawings/drawing1.xml"];
        Assert.DoesNotContain("0987654321", drawing, StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", drawing, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(drawing, "descr=\"Alternate alt text \\[ID\\]\""));
        var after = await ExtractAsync(output);
        Assert.Equal("Photo of Nguyen Van A phone [PHONE]", Find(after, XlsxPart.AltText, "Photo of").Text);
        Assert.Equal("Customer image", Find(after, XlsxPart.AltText, "Customer").Text);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_SmartArt_IsEditedInTheDataAndInThePersistedDrawingAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(Find(segments, XlsxPart.SmartArt, "Org chart"), "Nguyen Van A", "[NAME]")]);

        Dictionary<string, string> parts = PackageText(output.FilePath!);
        string[] diagramParts = [.. parts.Keys.Where(name => name.StartsWith("xl/diagrams/", StringComparison.Ordinal) || name.StartsWith("xl/graphics/data", StringComparison.Ordinal))];
        Assert.True(diagramParts.Length >= 2);
        Assert.All(diagramParts, name => Assert.DoesNotContain("Org chart: Nguyen", parts[name], StringComparison.Ordinal));
        Assert.Equal(2, diagramParts.Count(name => parts[name].Contains("Org chart: [NAME]", StringComparison.Ordinal)));
        Assert.Equal("Org chart: [NAME]", Find(await ExtractAsync(output), XlsxPart.SmartArt, "Org chart").Text);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_NotesCommentsHeaderFooterShapesChartAndValidation_AreEditedAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        var edits = new List<TextEdit>
        {
            Replace(Find(segments, XlsxPart.Note, "call"), "0912345678", "[PHONE]"),
            Replace(Find(segments, XlsxPart.ThreadedComment, "Threaded"), "a.nguyen@example.com", "[EMAIL]"),
            Replace(Find(segments, XlsxPart.ThreadedComment, "Reply"), "Reply", "Answer"),
            Replace(Find(segments, XlsxPart.HeaderFooter, "Phone"), "0912345678", "[PHONE]"),
            Replace(Find(segments, XlsxPart.Drawing, "line 1"), "line 1", "line one"),
            Replace(Find(segments, XlsxPart.Drawing, "line 2"), "line 2", "line two"),
            Replace(Find(segments, XlsxPart.Drawing, "Alternate content"), "content", "copy"),
            Replace(Find(segments, XlsxPart.Chart, "Chart title"), "title", "heading"),
            Replace(Find(segments, XlsxPart.Chart, "Chart text box"), "text box", "note"),
            Replace(Find(segments, XlsxPart.DataValidation, "Alpha"), "Beta", "B"),
            Replace(Find(segments, XlsxPart.Formula, "Mr"), "Mr", "Dr"),
        };

        var (output, _) = await ApplyAsync(source, edits);

        var after = await ExtractAsync(output);
        Assert.Equal("Note: call [PHONE]", Find(after, XlsxPart.Note, "call").Text);
        Assert.Equal("Threaded: write to [EMAIL]", Find(after, XlsxPart.ThreadedComment, "Threaded").Text);
        Assert.Equal("Answer text", Find(after, XlsxPart.ThreadedComment, "text").Text);
        Assert.Equal("Phone [PHONE]", Find(after, XlsxPart.HeaderFooter, "Phone").Text);
        Assert.Contains("&amp;LPhone [PHONE]&amp;CPage &amp;P", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.Equal("Text box line one", Find(after, XlsxPart.Drawing, "line one").Text);
        Assert.Equal("Text box line two", Find(after, XlsxPart.Drawing, "line two").Text);
        Assert.Equal("Alternate copy text", Find(after, XlsxPart.Drawing, "Alternate").Text);
        Assert.Equal("Chart heading text", Find(after, XlsxPart.Chart, "Chart heading").Text);
        Assert.Equal("Chart note", Find(after, XlsxPart.Chart, "Chart note").Text);
        Assert.Equal("Alpha,B,Gamma", Find(after, XlsxPart.DataValidation, "Alpha").Text);
        Assert.Equal("Dr \"A\" ", Find(after, XlsxPart.Formula, "Dr").Text);

        // The Fallback branch of the alternate content is a copy of the Choice branch: it follows, so no old text stays.
        string drawing = PackageText(output.FilePath!)["xl/drawings/drawing1.xml"];
        Assert.DoesNotContain("Alternate content text", drawing, StringComparison.Ordinal);
        Assert.Equal(2, DrawingTextPattern().Matches(drawing).Count(match => match.Groups[1].Value == "Alternate copy text"));
        string allText = AllText(output.FilePath!);
        Assert.DoesNotContain("Note: call 0912345678", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("write to a.nguyen", allText, StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditedHeaderCellOfATable_RenamesTheTableColumnAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(CellSegment(segments, "Data", "B2"), "Phone", "Telephone")]);

        string tableName = Assert.Single(PackageText(output.FilePath!).Keys, name => name.StartsWith("xl/tables/", StringComparison.Ordinal));
        XDocument table = XDocument.Parse(PackageText(output.FilePath!)[tableName]);
        Assert.Equal(["Name", "Telephone", "Email"], table.Descendants(Main + "tableColumn").Select(column => (string?)column.Attribute("name")));
        Assert.Equal("Telephone", CellSegment(await ExtractAsync(output), "Data", "B2").Text);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EveryFindingOfTheDefaultProfile_LeavesNothingToFindAgainAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segments = await ExtractAsync(source);
        Profile profile = DefaultProfile.Create("test");
        var scanner = new Scanner(profile);
        var editBuilder = new EditBuilder(profile);
        var map = new PseudonymMap();
        var edits = new List<TextEdit>();
        foreach (TextSegment segment in segments)
        {
            foreach (Finding finding in scanner.Scan(segment, map.IsGenerated).Findings)
            {
                edits.Add(editBuilder.Build(finding, map));
            }
        }

        Assert.True(edits.Count >= 12, "The sample should hold many findings.");
        string before = AllText(source.FilePath!);
        Assert.All(_sensitiveValues.Where(value => value != "tran.b@example.com"), value => Assert.Contains(value, before, StringComparison.Ordinal));

        var (output, _) = await ApplyAsync(source, edits);

        // Nothing is found again, and no stored copy of a value survives in any part of the package.
        var after = await ExtractAsync(output);
        // One segment fewer: a mailto: target whose address was replaced is no longer an address, so it is no longer a mailto: link.
        Assert.Equal(segments.Count - 1, after.Count);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment, map.IsGenerated).Findings));
        string allText = AllText(output.FilePath!);
        Assert.All(_sensitiveValues, value => Assert.DoesNotContain(value, allText, StringComparison.Ordinal));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditWithoutALocationOfTheWorkbook_ThrowsArgumentExceptionAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        var segment = CellSegment(await ExtractAsync(source), "Data", "A3");
        XlsxLocation location = Location(segment);
        var handler = new XlsxHandler();

        TextEdit[][] invalid =
        [
            [new TextEdit(new TextLocation(source.DocumentId, 0), 0, 1, "x")],
            [new TextEdit(location with { DocumentId = "another.xlsx" }, 0, 1, "x")],
            [new TextEdit(location with { SheetIndex = 99 }, 0, 1, "x")],
            [new TextEdit(location with { SheetName = "Other" }, 0, 1, "x")],
            [new TextEdit(location with { CellReference = "Z99" }, 0, 1, "x")],
            [new TextEdit(location with { Part = XlsxPart.Note }, 0, 1, "x")],
            [new TextEdit(location, -1, 1, "x")],
            [new TextEdit(location, 0, -1, "x")],
            [new TextEdit(location, 5, 100, "x")],
            [new TextEdit(location, 13, 1, "x")],
            [new TextEdit(location, 0, 5, "x"), new TextEdit(location, 3, 5, "y")],
        ];

        foreach (TextEdit[] edits in invalid)
        {
            await using var stream = new MemoryStream();
            ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => handler.ApplyWithReportAsync(source, stream, edits, Token));
            Assert.DoesNotContain("Nguyen", exception.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ApplyAsync_TwoEditsOfOneSegmentInAnyOrder_AreBothAppliedAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, XlsxTestFileBuilder.Inline("A1", "0912345678 and a@example.com"));
        var source = Save(builder);
        var segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [new TextEdit(segment.Location, 15, 13, "[EMAIL]"), new TextEdit(segment.Location, 0, 10, "[PHONE]")]);

        Assert.Equal("[PHONE] and [EMAIL]", Assert.Single(await ExtractAsync(output)).Text);
    }

    [Fact]
    public async Task ApplyAsync_BadArguments_AreRejectedAtTheCallAsync()
    {
        var handler = new XlsxHandler();
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(null!, stream, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(source, null!, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(source, stream, null!, Token); });
        Assert.Throws<ArgumentException>(() => { _ = handler.ApplyWithReportAsync(DocumentSource.FromText("text"), stream, [], Token); });
        await Assert.ThrowsAsync<ArgumentException>(() => handler.ApplyWithReportAsync(source, new NonSeekableStream(), [], Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyWithReportAsync(source, stream, [null!], Token));
    }

    [Fact]
    public async Task ApplyAsync_CancelledToken_ThrowsOperationCanceledAsync()
    {
        var source = Save(XlsxTestFileBuilder.CreateFullSample());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var stream = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new XlsxHandler().ApplyWithReportAsync(source, stream, [], cts.Token));
    }

    [Fact]
    public async Task ApplyAsync_EncryptedOrDamagedSource_ThrowsDocumentReadExceptionAsync()
    {
        string encrypted = PathOf("encrypted.xlsx");
        await File.WriteAllBytesAsync(encrypted, CompoundFileTestBuilder.Create("EncryptionInfo", "EncryptedPackage"), Token);
        string damaged = PathOf("damaged.xlsx");
        await File.WriteAllBytesAsync(damaged, [.. "PK"u8, .. new byte[40]], Token);
        using var stream = new MemoryStream();

        var first = await Assert.ThrowsAsync<DocumentReadException>(() => new XlsxHandler().ApplyWithReportAsync(DocumentSource.FromFile(encrypted), stream, [], Token));
        var second = await Assert.ThrowsAsync<DocumentReadException>(() => new XlsxHandler().ApplyWithReportAsync(DocumentSource.FromFile(damaged), stream, [], Token));

        Assert.Equal(FileErrorCode.PasswordProtected, first.Code);
        Assert.Equal(FileErrorCode.Corrupted, second.Code);
    }

    [Fact]
    public async Task ApplyAsync_DamagedSheetXml_ThrowsCorruptedWithoutContentAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").RawXml = "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>secret text</t></is></c></row></worksheet";
        var source = Save(builder);
        using var stream = new MemoryStream();

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => new XlsxHandler().ApplyWithReportAsync(source, stream, [], Token));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    private sealed class NonSeekableStream : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
