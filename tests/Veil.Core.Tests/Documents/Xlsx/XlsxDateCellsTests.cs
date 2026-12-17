using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>
/// Date-formatted cells are scanned only under a birth date header (decision 6 of #22): the cell is read as dd/MM/yyyy,
/// and an edited one is written back as a text cell. Everywhere else dates stay unscanned and untouched.
/// </summary>
public sealed class XlsxDateCellsTests : XlsxApplyTestBase
{
    // 1990-01-01, 1996-01-01 and 2000-06-15 in the 1900 date system.
    private const string Serial1990 = "32874";
    private const string Serial1996 = "35065";
    private const string Serial2000 = "36692";

    // MaskAll replaces letters and digits and keeps separators.
    private static string Masked(string text) => string.Concat(text.Select(ch => char.IsLetterOrDigit(ch) ? '*' : ch));

    private static string DateText(string serial, bool date1904 = false) =>
        (date1904 ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 30)).AddDays(int.Parse(serial, System.Globalization.CultureInfo.InvariantCulture)).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static Profile DateOfBirthProfile(RedactionMethod method = RedactionMethod.MaskAll)
    {
        Profile profile = DefaultProfile.Create("test");
        return profile with
        {
            Rules = [.. profile.Rules.Where(rule => rule is BuiltInRule { Kind: FindingKind.DateOfBirth }).Select(rule => rule with { Redaction = new RedactionOptions(method) })],
        };
    }

    private static XlsxTestFileBuilder CreateWorkbook(bool date1904 = false)
    {
        var builder = new XlsxTestFileBuilder { Date1904 = date1904 };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Ngày sinh"), builder.Shared("C1", "Ngày ký"), builder.Shared("D1", "Điện thoại"));
        data.AddRow(
            2,
            builder.Shared("A2", "An"),
            XlsxTestFileBuilder.Number("B2", Serial1990, XlsxTestFileBuilder.StyleDateBuiltIn),
            XlsxTestFileBuilder.Number("C2", Serial1996, XlsxTestFileBuilder.StyleDateBuiltIn),
            builder.Shared("D2", "0912345678"));
        data.AddRow(
            3,
            builder.Shared("A3", "Bình"),
            XlsxTestFileBuilder.Number("B3", Serial2000 + ".75", XlsxTestFileBuilder.StyleDateCustom),
            XlsxTestFileBuilder.Number("C3", Serial2000, XlsxTestFileBuilder.StyleDateCustom),
            builder.Shared("D3", "0987654321"));
        return builder;
    }

    private static bool HasDateOfBirth(IEnumerable<TextSegment> segments, Profile profile)
    {
        var scanner = new Scanner(profile);
        return segments.Any(segment => scanner.Scan(segment).Findings.Any(finding => finding.Kind == FindingKind.DateOfBirth));
    }

    private static List<TextEdit> BuildEdits(List<TextSegment> segments, Profile profile)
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

    [Fact]
    public async Task ExtractAsync_DateCellsUnderABirthHeader_AreReadAsDdMmYyyyAndTheOthersSkippedAsync()
    {
        var segments = await ExtractAsync(Save(CreateWorkbook()));

        TextSegment first = CellSegment(segments, "Data", "B2");
        Assert.Equal(DateText(Serial1990), first.Text);
        Assert.Equal("01/01/1990", first.Text);
        Assert.Equal("Ngày sinh", first.Context);
        Assert.Equal("15/06/2000", CellSegment(segments, "Data", "B3").Text);
        Assert.DoesNotContain(segments, segment => Location(segment).CellReference is "C2" or "C3");

        // The date is a cell of its row, like any other value cell under the header.
        Assert.Contains(first.Row!, cell => cell.Header == "Ngày sinh" && cell.Text == "01/01/1990");
    }

    [Fact]
    public async Task ExtractAsync_NotACalendarDateInABirthColumn_IsSkippedAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Ngày sinh"));
        data.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", "0.5", XlsxTestFileBuilder.StyleDateBuiltIn)); // Time of day
        data.AddRow(3, builder.Shared("A3", "Bình"), XlsxTestFileBuilder.Number("B3", "60", XlsxTestFileBuilder.StyleDateBuiltIn)); // 1900-02-29 never existed
        data.AddRow(4, builder.Shared("A4", "Châu"), XlsxTestFileBuilder.Number("B4", "99999999", XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(5, builder.Shared("A5", "Dung"), XlsxTestFileBuilder.Number("B5", "abc", XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(6, builder.Shared("A6", "Em"), XlsxTestFileBuilder.Number("B6", "-5", XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(7, builder.Shared("A7", "Giang"), XlsxTestFileBuilder.Number("B7", string.Empty, XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(8, builder.Shared("A8", "Hà"), XlsxTestFileBuilder.IsoDate("B8", "1990-01-01T00:00:00"));
        data.AddRow(9, builder.Shared("A9", "Khoa"), XlsxTestFileBuilder.Number("B9", "59", XlsxTestFileBuilder.StyleDateBuiltIn)); // 1900-02-28
        data.AddRow(10, builder.Shared("A10", "Lan"), XlsxTestFileBuilder.Number("B10", "61", XlsxTestFileBuilder.StyleDateBuiltIn)); // 1900-03-01

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(["B9", "B10"], segments.Where(segment => Location(segment).CellReference?.StartsWith('B') == true && Location(segment).CellReference != "B1").Select(segment => Location(segment).CellReference));
        Assert.Equal("28/02/1900", CellSegment(segments, "Data", "B9").Text);
        Assert.Equal("01/03/1900", CellSegment(segments, "Data", "B10").Text);
    }

    [Fact]
    public async Task ExtractAsync_Workbook1904_CountsDaysFromTheOtherEpochAsync()
    {
        var builder = new XlsxTestFileBuilder { Date1904 = true };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "DOB"));
        data.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", "31000", XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(3, builder.Shared("A3", "Bình"), XlsxTestFileBuilder.Number("B3", "0.25", XlsxTestFileBuilder.StyleDateBuiltIn));

        var segments = await ExtractAsync(Save(builder));

        string expected = new DateTime(1904, 1, 1).AddDays(31000).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, CellSegment(segments, "Data", "B2").Text);
        Assert.NotEqual(DateText("31000"), expected);
        Assert.DoesNotContain(segments, segment => Location(segment).CellReference == "B3");
    }

    [Fact]
    public async Task ExtractAsync_DatesAboveAndBesideTheHeader_DoNotChangeTheHeaderGuessAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");

        // A date cell in the header row counts as neither text nor number: row 1 stays the header, as it always was.
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Năm sinh"), XlsxTestFileBuilder.Number("C1", Serial1996, XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", Serial1990, XlsxTestFileBuilder.StyleDateBuiltIn), XlsxTestFileBuilder.Number("C2", Serial1996, XlsxTestFileBuilder.StyleDateBuiltIn));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal("Họ tên", CellSegment(segments, "Data", "A2").Context);
        Assert.Equal("01/01/1990", CellSegment(segments, "Data", "B2").Text);

        // The date of the header row has no header itself, and the one under no header is not scanned.
        Assert.DoesNotContain(segments, segment => Location(segment).CellReference is "C1" or "C2");
    }

    [Fact]
    public async Task ExtractAsync_DateRowBeforeTheHeader_IsNotTakenForNumbersAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");

        // Row 1 has only one text cell and a date: not a header. Row 2 is. A date counted as a number would not change that,
        // and a date counted as text would make row 1 the header; neither happens.
        data.AddRow(1, builder.Shared("A1", "Báo cáo"), XlsxTestFileBuilder.Number("B1", Serial1996, XlsxTestFileBuilder.StyleDateBuiltIn));
        data.AddRow(2, builder.Shared("A2", "Họ tên"), builder.Shared("B2", "Ngày sinh"));
        data.AddRow(3, builder.Shared("A3", "An"), XlsxTestFileBuilder.Number("B3", Serial1990, XlsxTestFileBuilder.StyleDateBuiltIn));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal("Ngày sinh", CellSegment(segments, "Data", "B3").Context);
        Assert.Equal("01/01/1990", CellSegment(segments, "Data", "B3").Text);
        Assert.Null(CellSegment(segments, "Data", "A1").Context);
        Assert.DoesNotContain(segments, segment => Location(segment).CellReference == "B1");
    }

    [Fact]
    public async Task ApplyAsync_BirthDateCell_IsMaskedAndBecomesTextWhileOtherDatesStayNumbersAsync()
    {
        DocumentSource source = Save(CreateWorkbook());
        Profile profile = DateOfBirthProfile();
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, BuildEdits(segments, profile));

        Assert.NotNull(report);
        var after = SheetXml(output.FilePath!, "Data");
        var masked = CellElement(after, "B2");
        Assert.Equal("inlineStr", (string?)masked.Attribute("t"));
        Assert.Equal(Masked("01/01/1990"), masked.Descendants(Main + "t").Single().Value);
        Assert.Null(masked.Element(Main + "v"));
        Assert.Equal(Masked("15/06/2000"), CellElement(after, "B3").Descendants(Main + "t").Single().Value);

        // The date of another column and the text cells keep their value and number type.
        Assert.Equal(Serial1996, CellElement(after, "C2").Element(Main + "v")!.Value);
        Assert.Null(CellElement(after, "C2").Attribute("t"));
        Assert.Equal(Serial2000, CellElement(after, "C3").Element(Main + "v")!.Value);

        // The package keeps no trace of the birth dates.
        string all = AllText(output.FilePath!);
        Assert.DoesNotContain("<v>" + Serial1990 + "</v>", all, StringComparison.Ordinal);
        Assert.DoesNotContain(Serial2000 + ".75", all, StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);

        // Checked again, the output has nothing left to report.
        var rescanned = await ExtractAsync(output);
        Assert.False(HasDateOfBirth(rescanned, profile));
        Assert.Equal(Masked("01/01/1990"), CellSegment(rescanned, "Data", "B2").Text);
        Assert.Equal("0912345678", CellSegment(rescanned, "Data", "D2").Text);
    }

    [Fact]
    public async Task ApplyAsync_Workbook1904_MasksTheDateReadInThatSystemAsync()
    {
        var builder = new XlsxTestFileBuilder { Date1904 = true };
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Ngày sinh"));
        data.AddRow(2, builder.Shared("A2", "An"), XlsxTestFileBuilder.Number("B2", "31000", XlsxTestFileBuilder.StyleDateBuiltIn));
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);
        Assert.True(HasDateOfBirth(segments, DateOfBirthProfile()));

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, DateOfBirthProfile()));

        var cell = CellElement(SheetXml(output.FilePath!, "Data"), "B2");
        Assert.Equal("inlineStr", (string?)cell.Attribute("t"));
        Assert.Equal(Masked(DateText("31000", date1904: true)), cell.Descendants(Main + "t").Single().Value);
        Assert.Contains("date1904=\"1\"", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_FakeDate_IsATextCellThatIsNotReportedAgainAsync()
    {
        DocumentSource source = Save(CreateWorkbook());
        Profile profile = DateOfBirthProfile(RedactionMethod.Fake);
        var segments = await ExtractAsync(source);
        var scanner = new Scanner(profile);
        var editBuilder = new EditBuilder(profile);
        var map = new PseudonymMap();
        List<TextEdit> edits = [.. segments.SelectMany(segment => scanner.Scan(segment, map.IsGenerated).Findings).Select(finding => editBuilder.Build(finding, map))];

        var (output, _) = await ApplyAsync(source, edits);

        var rescanned = await ExtractAsync(output);
        string fake = CellSegment(rescanned, "Data", "B2").Text;
        Assert.NotEqual("01/01/1990", fake);
        Assert.Matches(@"^\d{2}/\d{2}/\d{4}$", fake);

        // The fake is one of the values the run generated, so the check after the export skips it.
        Assert.Empty(new Scanner(profile).Scan(CellSegment(rescanned, "Data", "B2"), map.IsGenerated).Findings);
    }

    [Fact]
    public async Task ApplyAsync_ColumnRuleForBirthDateColumn_NowCoversDateCellsButNotOtherDateColumnsAsync()
    {
        DocumentSource source = Save(CreateWorkbook());
        Profile profile = new(
            "test",
            [
                new ColumnRule("rule.birth", "Birth", true, new RedactionOptions(RedactionMethod.MaskAll), "Ngày sinh"),
                new ColumnRule("rule.signed", "Signed", true, new RedactionOptions(RedactionMethod.MaskAll), "Ngày ký"),
            ],
            []);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, profile));

        var after = SheetXml(output.FilePath!, "Data");
        Assert.Equal(Masked("01/01/1990"), CellElement(after, "B2").Descendants(Main + "t").Single().Value);

        // "Ngày ký" is not a birth header: its date cells are never scanned, so even a rule on that column leaves them alone.
        Assert.Equal(Serial1996, CellElement(after, "C2").Element(Main + "v")!.Value);
    }

    [Fact]
    public async Task ApplyAsync_NoEditForDateCells_LeavesTheWorksheetCellsUntouchedAsync()
    {
        DocumentSource source = Save(CreateWorkbook());
        var segments = await ExtractAsync(source);
        TextSegment phone = CellSegment(segments, "Data", "D2");

        var (output, _) = await ApplyAsync(source, [Replace(phone, "0912345678", "[SĐT]")]);

        var after = SheetXml(output.FilePath!, "Data");
        Assert.Equal(Serial1990, CellElement(after, "B2").Element(Main + "v")!.Value);
        Assert.Null(CellElement(after, "B2").Attribute("t"));
    }
}
