using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

/// <summary>End to end: extract an .xls, scan, build edits, write the .xlsx copy, read the copy back.</summary>
public sealed class XlsHandlerApplyTests : XlsTestBase
{
    private static readonly Profile _defaultProfile = DefaultProfile.Create("test");

    private static List<TextEdit> BuildEdits(IEnumerable<TextSegment> segments, Profile profile)
    {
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

        return edits;
    }

    /// <summary>Applies the edits to a new .xlsx file and checks that the source did not change.</summary>
    private async Task<(DocumentSource Output, XlsApplyReport Report)> ApplyAsync(
        DocumentSource source, IReadOnlyList<TextEdit> edits, string name = "out.xlsx")
    {
        string path = PathOf(name);
        string before = Hash(source.FilePath!);
        XlsApplyReport report;
        await using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new XlsHandler().ApplyWithReportAsync(source, stream, edits, Token);
        }

        Assert.Equal(before, Hash(source.FilePath!));
        return (DocumentSource.FromFile(path), report);
    }

    private static async Task<List<TextSegment>> ExtractXlsxAsync(DocumentSource output)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in new XlsxHandler().ExtractAsync(output, Token))
        {
            list.Add(segment);
        }

        return list;
    }

    [Fact]
    public async Task ApplyAsync_DefaultProfileOnBasicFixture_RedactsEverythingAndLeavesNothingToFindAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);
        List<TextEdit> edits = BuildEdits(segments, _defaultProfile);
        Assert.True(edits.Count >= 12, "The fixture should hold many findings.");

        var (output, _) = await ApplyAsync(source, edits);

        // The copy is a valid .xlsx file, nothing is found in it again, and no original value is left in any part.
        List<string> errors = ValidationErrors(output.FilePath!);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
        var after = await ExtractXlsxAsync(output);
        var scanner = new Scanner(_defaultProfile);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment).Findings));

        string allText = AllText(output.FilePath!);
        string[] sensitiveValues =
        [
            "0912 345 678", "912345678", "0912345678", "0987.654.321", "0933 111 222", "0944 555 666", "0901 222 333",
            "an.nguyen@example.com", "binh.tran@example.org", "cuong.le@example.net", "dung.pham@example.com", "khoi.vo@example.com",
            "cskh@example.com", "001201012345", "079301098765", "034201055555", "052301077777",
        ];
        Assert.All(sensitiveValues, value => Assert.DoesNotContain(value, allText, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApplyAsync_DefaultProfileOnBasicFixture_KeepsTheSectionCodesOfTheHeaderAndFooterAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, _defaultProfile));

        // The stored header is "&CHotline 0912 345 678" and the footer "&Lcskh@example.com": the values go, the codes stay.
        XElement headerFooter = SheetXml(File.ReadAllBytes(output.FilePath!), "Khách hàng").Descendants(Main + "headerFooter").Single();
        string header = headerFooter.Element(Main + "oddHeader")!.Value;
        string footer = headerFooter.Element(Main + "oddFooter")!.Value;
        Assert.StartsWith("&CHotline ", header, StringComparison.Ordinal);
        Assert.DoesNotContain("0912", header, StringComparison.Ordinal);
        Assert.StartsWith("&L", footer, StringComparison.Ordinal);
        Assert.DoesNotContain("cskh", footer, StringComparison.Ordinal);
        Assert.DoesNotContain("example", footer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_DefaultProfileOnBasicFixture_KeepsEverythingThatIsNotSensitiveAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);
        var scanner = new Scanner(_defaultProfile);
        var untouched = segments.Where(segment => scanner.Scan(segment).Findings.Count == 0).ToList();

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, _defaultProfile));

        // Every text without a finding is still there, in the same cell of the copy.
        var after = await ExtractXlsxAsync(output);
        Assert.NotEmpty(untouched);
        foreach (TextSegment segment in untouched)
        {
            XlsxLocation location = Location(segment);
            Assert.Contains(after, candidate => Location(candidate) is { } found
                && found.SheetName == location.SheetName && found.Part == location.Part && found.CellReference == location.CellReference
                && found.Index == location.Index && candidate.Text == segment.Text);
        }

        // Dates, booleans and errors were not scanned and are not touched; the number formats and merged cells stay.
        byte[] bytes = File.ReadAllBytes(output.FilePath!);
        var sheet = SheetXml(bytes, "Khách hàng");
        Assert.Equal("45430", CellValue(CellElement(sheet, "E2")));
        Assert.Equal("#N/A", CellValue(CellElement(sheet, "G2")));
        Assert.Equal("A7:D7", (string?)sheet.Descendants(Main + "mergeCell").Single().Attribute("ref"));
        Assert.Equal("1", (string?)WorkbookXml(bytes).Descendants(Main + "workbookView").Single().Attribute("activeTab"));
    }

    [Fact]
    public async Task ApplyAsync_NoEdits_ReproducesEveryTextOfTheSourceAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var before = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, []);

        var after = await ExtractXlsxAsync(output);
        Assert.Equal(
            before.Select(segment => (Location(segment).SheetName, Location(segment).Part, Location(segment).CellReference, segment.Text)),
            after.Select(segment => (Location(segment).SheetName, Location(segment).Part, Location(segment).CellReference, segment.Text)));
        Assert.Empty(ValidationErrors(output.FilePath!));
    }

    [Fact]
    public async Task ApplyAsync_ColumnRuleOnANumericPhoneColumn_ReplacesTheNumberCellAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);
        var profile = new Profile(
            "test",
            [new ColumnRule("rule.phone-column", "Phone column", true, new RedactionOptions(RedactionMethod.MaskAll), "SĐT")],
            []);

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, profile));

        var after = await ExtractXlsxAsync(output);
        TextSegment masked = Assert.Single(after, segment => Location(segment) is { SheetName: "Khách hàng", CellReference: "B3" });
        Assert.Equal("*********", masked.Text);
        Assert.DoesNotContain("912345678", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.Empty(ValidationErrors(output.FilePath!));
    }

    [Fact]
    public async Task ApplyAsync_LostPartsFixture_WritesNoCommentsDrawingsOrLinksAndKeepsNoOriginalValueAsync()
    {
        DocumentSource source = Fixture("lost-parts.xls");
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, BuildEdits(segments, _defaultProfile));

        Assert.Equal(new XlsLostContent(true, 0, 1, 3, 1, 1, 1, 1, false), report.Lost);
        Assert.Empty(ValidationErrors(output.FilePath!));
        List<string> entries = EntryNames(output.FilePath!);
        Assert.DoesNotContain(entries, name => name.Contains("comments", StringComparison.OrdinalIgnoreCase)
            || name.Contains("drawing", StringComparison.OrdinalIgnoreCase)
            || name.Contains("vml", StringComparison.OrdinalIgnoreCase)
            || name.Contains("chart", StringComparison.OrdinalIgnoreCase)
            || name.Contains("media", StringComparison.OrdinalIgnoreCase));

        string allText = AllText(output.FilePath!);
        Assert.DoesNotContain("<hyperlink", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("<dataValidation", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("<definedName", allText, StringComparison.Ordinal);
        string[] sensitiveValues = ["0911 222 333", "0922 333 444", "0933 444 555", "lien.he@example.com", "0988 777 666", "hop.thu@example.com", "mailto:"];
        Assert.All(sensitiveValues, value => Assert.DoesNotContain(value, allText, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApplyWithReportAsync_Fixtures_ReportTheSameAsInspectAsync()
    {
        var handler = new XlsHandler();
        foreach (string fixture in new[] { "basic.xls", "lost-parts.xls", "excel95.xls", "empty.xls" })
        {
            DocumentSource source = Fixture(fixture);
            using var output = new MemoryStream();

            XlsApplyReport report = await handler.ApplyWithReportAsync(source, output, [], Token);

            Assert.Equal(await handler.InspectAsync(source, Token), report.Lost);
            Assert.True(report.Lost.IsKnown, fixture);
        }
    }

    [Fact]
    public async Task ApplyWithReportAsync_BasicFixture_ReportsTheFormulasAsync()
    {
        using var output = new MemoryStream();

        XlsApplyReport report = await new XlsHandler().ApplyWithReportAsync(Fixture("basic.xls"), output, [], Token);

        Assert.Equal(new XlsLostContent(true, 3, 0, 0, 0, 0, 0, 0, false), report.Lost);
        Assert.True(report.Lost.HasAny);
    }

    [Fact]
    public async Task ApplyAsync_Excel95Fixture_RedactsTheBiff5TextAsync()
    {
        DocumentSource source = Fixture("excel95.xls");
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, BuildEdits(segments, _defaultProfile));

        Assert.True(report.Lost.IsKnown);
        string allText = AllText(output.FilePath!);
        Assert.DoesNotContain("0912 345 678", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("binh.tran@example.org", allText, StringComparison.Ordinal);
        Assert.Contains("Nguyen Van An", allText, StringComparison.Ordinal);
        Assert.Empty(ValidationErrors(output.FilePath!));
    }

    [Fact]
    public async Task ApplyAsync_SpecialFixtureWithoutEdits_KeepsTheEscapedControlCharactersAsync()
    {
        var (output, _) = await ApplyAsync(Fixture("special.xls"), []);

        byte[] bytes = File.ReadAllBytes(output.FilePath!);
        Assert.Contains("ctl:_x0001__x001F_:end", SharedStrings(bytes));
        Assert.Empty(ValidationErrors(bytes));
    }

    [Fact]
    public async Task ApplyAsync_EmptyFixture_WritesAnEmptyWorkbookAsync()
    {
        var (output, report) = await ApplyAsync(Fixture("empty.xls"), []);

        Assert.False(report.Lost.HasAny);
        Assert.Empty(await ExtractXlsxAsync(output));
        Assert.Empty(ValidationErrors(output.FilePath!));
    }

    [Fact]
    public async Task ApplyAsync_ThroughTheInterface_WritesTheCopyAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);
        using var output = new MemoryStream();

        await ((IDocumentHandler)new XlsHandler()).ApplyAsync(source, output, BuildEdits(segments, _defaultProfile), Token);

        Assert.True(output.Length > 0);
        Assert.Equal(0, output.Position);
    }

    [Fact]
    public async Task ApplyAsync_EditOfAnotherDocument_ThrowsArgumentExceptionAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        var segments = await ExtractAsync(source);
        XlsxLocation location = Location(segments[0]);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(() => new XlsHandler().ApplyAsync(
            source, output, [new TextEdit(location with { DocumentId = "another.xls" }, 0, 1, "x")], Token));
    }

    [Fact]
    public async Task ApplyAsync_WrongArguments_ThrowAtTheCallAsync()
    {
        var handler = new XlsHandler();
        DocumentSource source = Fixture("basic.xls");
        using var output = new MemoryStream();
        string xlsxPath = PathOf("book.xlsx");
        File.WriteAllBytes(xlsxPath, [1, 2, 3]);

        Assert.Throws<ArgumentException>(() => { _ = handler.ApplyWithReportAsync(DocumentSource.FromFile(xlsxPath), output, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(null!, output, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(source, null!, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyWithReportAsync(source, output, null!, Token); });
        await using var readOnly = new MemoryStream([1, 2, 3], writable: false);
        Assert.Throws<ArgumentException>(() => { _ = handler.ApplyWithReportAsync(source, readOnly, [], Token); });
    }

    [Fact]
    public async Task ApplyAsync_CancelledToken_ThrowsAsync()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new XlsHandler().ApplyAsync(Fixture("basic.xls"), output, [], cancelled.Token));
    }

    [Fact]
    public async Task InspectAsync_LostPartsFixture_CountsEachKindAsync()
    {
        XlsLostContent lost = await new XlsHandler().InspectAsync(Fixture("lost-parts.xls"), Token);

        Assert.Equal(new XlsLostContent(true, 0, 1, 3, 1, 1, 1, 1, false), lost);
    }

    [Fact]
    public async Task InspectAsync_AutoFilterFixture_CountsNoDrawingObjectsAsync()
    {
        XlsLostContent lost = await new XlsHandler().InspectAsync(Fixture("autofilter.xls"), Token);

        Assert.True(lost.IsKnown);
        Assert.Equal(0, lost.DrawingObjects);
    }

    [Fact]
    public async Task InspectAsync_DamagedOrEncryptedFile_IsUnknownAsync()
    {
        string garbage = PathOf("garbage.xls");
        File.WriteAllBytes(garbage, new byte[2000]);
        var handler = new XlsHandler();

        Assert.False((await handler.InspectAsync(DocumentSource.FromFile(garbage), Token)).IsKnown);
        Assert.False((await handler.InspectAsync(Fixture("encrypted.xls"), Token)).IsKnown);
    }

    [Fact]
    public void InspectAsync_WrongSourceType_ThrowsAtTheCall()
    {
        Assert.Throws<ArgumentException>(() => { _ = new XlsHandler().InspectAsync(DocumentSource.FromText("text"), Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = new XlsHandler().InspectAsync(null!, Token); });
    }

    [Fact]
    public async Task InspectAsync_CancelledToken_ThrowsAsync()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new XlsHandler().InspectAsync(Fixture("basic.xls"), cancelled.Token));
    }
}
