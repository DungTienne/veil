using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

public sealed class XlsHandlerExtractTests : XlsTestBase
{
    private const string Customers = "Khách hàng";

    private static TextSegment Cell(IEnumerable<TextSegment> segments, string sheet, string cell, XlsxPart part = XlsxPart.Cell) =>
        Assert.Single(segments, segment => Location(segment) is { } location && location.SheetName == sheet && location.Part == part && location.CellReference == cell);

    private static List<Finding> Scan(IEnumerable<TextSegment> segments, Profile profile)
    {
        var scanner = new Scanner(profile);
        return [.. segments.SelectMany(segment => scanner.Scan(segment).Findings)];
    }

    [Fact]
    public void Type_IsXls()
    {
        Assert.Equal(DocumentType.Xls, new XlsHandler().Type);
    }

    [Fact]
    public async Task ExtractAsync_BasicFixture_GivesXlsxLocationsWithTheXlsPathAsync()
    {
        DocumentSource source = Fixture("basic.xls");

        var segments = await ExtractAsync(source);

        Assert.NotEmpty(segments);
        Assert.All(segments, segment => Assert.Equal(source.FilePath, Location(segment).DocumentId));
        Assert.Equal(["Khách hàng", "Đơn hàng", "Sheet ẩn", "Sheet rất ẩn"], segments.Select(segment => Location(segment).SheetName).Distinct());
        Assert.Equal([0, 1, 2, 3], segments.Select(segment => Location(segment).SheetIndex).Distinct());
    }

    [Fact]
    public async Task ExtractAsync_BasicFixture_ReadsTextAndNumberCellsButNotDatesBooleansOrErrorsAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));

        Assert.Equal("0912 345 678", Cell(segments, Customers, "B2").Text);
        Assert.Equal("912345678", Cell(segments, Customers, "B3").Text);
        Assert.Equal("lien he: a.nguyen@example.com", Cell(segments, Customers, "H2").Text);
        Assert.Equal("52", Cell(segments, Customers, "I2").Text);
        Assert.DoesNotContain(segments, segment => Location(segment) is { SheetName: Customers, CellReference: "E2" or "F2" or "F3" or "G2" });

        // Hidden rows, hidden columns and hidden sheets are read too.
        Assert.Equal("Phạm Thu Dung", Cell(segments, Customers, "A5").Text);
        Assert.Equal("0944 555 666", Cell(segments, Customers, "K2").Text);
        Assert.Equal("khoi.vo@example.com", Cell(segments, "Sheet ẩn", "B2").Text);
        Assert.Equal("0901 222 333", Cell(segments, "Sheet rất ẩn", "B2").Text);
    }

    [Fact]
    public async Task ExtractAsync_BasicFixture_ReadsHeaderAndFooterTextAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));

        // The header is "&CHotline ..." (slot 0, center section: index 1), the footer "&Lcskh@..." (slot 1, left section: index 3).
        Assert.Single(segments, segment => Location(segment) is { SheetName: Customers, Part: XlsxPart.HeaderFooter, Index: 1 } && segment.Text == "Hotline 0912 345 678");
        Assert.Single(segments, segment => Location(segment) is { SheetName: Customers, Part: XlsxPart.HeaderFooter, Index: 3 } && segment.Text == "cskh@example.com");
    }

    [Fact]
    public async Task ExtractAsync_DefaultProfile_FindsThePhoneStoredAsANumberAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));

        List<Finding> findings = Scan(segments, DefaultProfile.Create("test"));

        Finding number = Assert.Single(findings, finding => Location(new TextSegment(finding.Location, string.Empty)) is { SheetName: Customers, CellReference: "B3" });
        Assert.Equal(FindingKind.Phone, number.Kind);
        Assert.Equal("912345678", number.Value);
    }

    [Fact]
    public async Task ExtractAsync_DefaultProfile_FindsTheEmailInAFormulaResultAndThePhoneInTheHeaderAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));

        List<Finding> findings = Scan(segments, DefaultProfile.Create("test"));

        Assert.Contains(findings, finding => finding.Kind == FindingKind.Email && finding.Value == "a.nguyen@example.com" && Location(new TextSegment(finding.Location, string.Empty)).CellReference == "H2");
        Assert.Contains(findings, finding => finding.Kind == FindingKind.Phone && finding.Value == "0912 345 678" && Location(new TextSegment(finding.Location, string.Empty)).Part == XlsxPart.HeaderFooter);
        Assert.Contains(findings, finding => finding.Kind == FindingKind.Email && finding.Value == "cskh@example.com" && Location(new TextSegment(finding.Location, string.Empty)).Part == XlsxPart.HeaderFooter);
    }

    [Fact]
    public async Task ExtractAsync_BasicFixture_CarriesTheHeaderRowContextAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));

        TextSegment phone = Cell(segments, Customers, "B3");
        Assert.Equal("SĐT", phone.Context);
        Assert.Equal("Email", Cell(segments, Customers, "C3").Context);
        Assert.Equal("SĐT", Cell(segments, "Sheet rất ẩn", "B2").Context);
        Assert.NotNull(phone.Row);
        Assert.Contains(phone.Row!, cell => cell.Header == "Họ tên" && cell.Text == "Trần Thị Bình");
    }

    [Fact]
    public async Task ExtractAsync_ColumnRuleOnTheHeader_AppliesToEveryCellOfTheColumnAsync()
    {
        var segments = await ExtractAsync(Fixture("basic.xls"));
        var profile = new Profile(
            "test",
            [new ColumnRule("rule.phone-column", "Phone column", true, new RedactionOptions(RedactionMethod.MaskAll), "SĐT")],
            []);

        HashSet<string> cells = [.. Scan(segments, profile)
            .Select(finding => Location(new TextSegment(finding.Location, string.Empty)))
            .Select(location => $"{location.SheetName}!{location.CellReference}")];

        // The header of the second sheet, "SĐT liên hệ", contains the rule header too, and so does a text under the header in row 8.
        Assert.True(
            cells.SetEquals(["Khách hàng!B2", "Khách hàng!B3", "Khách hàng!B4", "Khách hàng!B5", "Khách hàng!B8", "Đơn hàng!C2", "Đơn hàng!C3", "Sheet rất ẩn!B2"]),
            string.Join(", ", cells.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task ExtractAsync_TwiceOnTheSameFile_GivesTheSameSegmentsAsync()
    {
        DocumentSource source = Fixture("basic.xls");

        var first = await ExtractAsync(source);
        var second = await ExtractAsync(source);

        Assert.Equal(first.Select(segment => (segment.Location, segment.Text)), second.Select(segment => (segment.Location, segment.Text)));
    }

    [Fact]
    public async Task ExtractAsync_EmptyFixture_GivesNoSegmentsAsync()
    {
        Assert.Empty(await ExtractAsync(Fixture("empty.xls")));
    }

    [Fact]
    public async Task ExtractAsync_Excel95Fixture_ReadsTheTextAsync()
    {
        var segments = await ExtractAsync(Fixture("excel95.xls"));

        Assert.Equal("an.nguyen@example.com", Cell(segments, "Khach hang", "C2").Text);
        Assert.Equal("0987 654 321", Cell(segments, "Khach hang", "B3").Text);
    }

    [Fact]
    public async Task ExtractAsync_SpecialFixture_GivesTheEscapedControlCharactersAsync()
    {
        var segments = await ExtractAsync(Fixture("special.xls"));

        // The text is the stored one (see the converter): a control character shows as its _xHHHH_ escape.
        Assert.Equal("ctl:_x0001__x001F_:end", Cell(segments, "Đặc biệt", "B2").Text);
        Assert.Equal("  padded  ", Cell(segments, "Đặc biệt", "B4").Text);
    }

    [Fact]
    public async Task ExtractAsync_LostPartsFixture_DoesNotReadWhatTheCopyDoesNotKeepAsync()
    {
        var segments = await ExtractAsync(Fixture("lost-parts.xls"));

        Assert.DoesNotContain(segments, segment => Location(segment).Part is not (XlsxPart.Cell or XlsxPart.HeaderFooter));
        Assert.DoesNotContain(segments, segment => segment.Text.Contains("0988 777 666", StringComparison.Ordinal) || segment.Text.Contains("hop.thu@example.com", StringComparison.Ordinal));
    }

    [Fact]
    public void ExtractAsync_WrongSourceType_ThrowsAtTheCall()
    {
        string path = PathOf("book.xlsx");
        File.WriteAllBytes(path, [1, 2, 3]);
        var handler = new XlsHandler();

        Assert.Throws<ArgumentException>(() => handler.ExtractAsync(DocumentSource.FromFile(path), Token));
        Assert.Throws<ArgumentException>(() => handler.ExtractAsync(DocumentSource.FromText("text"), Token));
        Assert.Throws<ArgumentNullException>(() => handler.ExtractAsync(null!, Token));
    }

    [Fact]
    public async Task ExtractAsync_CancelledToken_ThrowsAsync()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TextSegment unused in new XlsHandler().ExtractAsync(Fixture("basic.xls"), cancelled.Token))
            {
                _ = unused;
            }
        });
    }

    [Fact]
    public async Task ExtractAsync_DoesNotChangeTheSourceFileAsync()
    {
        DocumentSource source = Fixture("basic.xls");
        string before = Hash(source.FilePath!);

        _ = await ExtractAsync(source);

        Assert.Equal(before, Hash(source.FilePath!));
    }
}
