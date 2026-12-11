using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>End to end: column and row condition rules on a generated workbook (extract, scan, edit, apply, read back).</summary>
public sealed class XlsxColumnRulesTests : XlsxApplyTestBase
{
    private const string AddressRuleId = "rule.address";
    private const string InternalRuleId = "rule.internal";

    // MaskAll keeps whitespace and replaces every other character.
    private static string Masked(string text) => string.Concat(text.Select(ch => char.IsWhiteSpace(ch) ? ch : '*'));

    private static Profile CreateProfile() => new(
        "test",
        [
            // The row rule comes first so that it wins over the column rule on the address cell of a selected row.
            new RowConditionRule(InternalRuleId, "Internal rows", true, new RedactionOptions(RedactionMethod.Remove), "Phân loại", "Nội bộ"),
            new ColumnRule(AddressRuleId, "Address", true, new RedactionOptions(RedactionMethod.MaskAll), "Địa chỉ"),
        ],
        []);

    private static XlsxTestFileBuilder CreateWorkbook()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Họ tên"), builder.Shared("B1", "Địa chỉ liên hệ"), builder.Shared("C1", "Phân loại"), builder.Shared("D1", "Ghi chú"));
        data.AddRow(2, builder.Shared("A2", "An"), builder.Shared("B2", "Số 1 Lê Lợi"), builder.Shared("C2", "Công khai"), XlsxTestFileBuilder.Formula("D2", "\"keep-note\"", "keep-note"));
        data.AddRow(3, builder.Shared("A3", "Bình"), builder.Shared("B3", "Số 2 Trần Hưng Đạo"), builder.Shared("C3", "  nội  BỘ "), XlsxTestFileBuilder.Formula("D3", "\"secret-note\"", "secret-note"));
        data.AddRow(4, builder.Shared("A4", "Châu"), builder.Shared("B4", "Số 3 Hai Bà Trưng"), builder.Shared("C4", "Công khai"));
        data.Notes.Add(("B3", "Note about Số 9 Nguyễn Huệ"));

        // No header can be guessed here (a numeric cell in every candidate row), so the rules do nothing.
        XlsxTestFileBuilder.SheetSpec noHeader = builder.AddSheet("NoHeader");
        noHeader.AddRow(1, builder.Shared("A1", "Địa chỉ"), XlsxTestFileBuilder.Number("B1", "1"));
        noHeader.AddRow(2, builder.Shared("A2", "Số 9 Nguyễn Huệ"), builder.Shared("B2", "Nội bộ"));
        return builder;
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
    public async Task Apply_ColumnAndRowRules_ProcessOnlyTheSelectedCellsAndKeepTheRestAsync()
    {
        var source = Save(CreateWorkbook());
        var segments = await ExtractAsync(source);
        var edits = BuildEdits(segments, CreateProfile());

        var (output, _) = await ApplyAsync(source, edits);

        var after = await ExtractAsync(output);

        // Address column: masked in the rows that are not selected by the row rule, same length.
        Assert.Equal(Masked("Số 1 Lê Lợi"), CellSegment(after, "Data", "B2").Text);
        Assert.Equal(Masked("Số 3 Hai Bà Trưng"), CellSegment(after, "Data", "B4").Text);

        // The selected row is emptied cell by cell (values and formula literal); the row itself stays.
        Assert.DoesNotContain(after, segment => Location(segment) is { SheetName: "Data", Part: XlsxPart.Cell or XlsxPart.Formula, CellReference: "A3" or "B3" or "C3" or "D3" });

        // Other rows and the header row keep their content.
        Assert.Equal("An", CellSegment(after, "Data", "A2").Text);
        Assert.Equal("Công khai", CellSegment(after, "Data", "C2").Text);
        Assert.Equal("keep-note", CellSegment(after, "Data", "D2", XlsxPart.Formula).Text);
        Assert.Equal("Châu", CellSegment(after, "Data", "A4").Text);
        Assert.Equal("Địa chỉ liên hệ", CellSegment(after, "Data", "B1").Text);
        Assert.Equal("Phân loại", CellSegment(after, "Data", "C1").Text);

        // A sheet without a guessable header is untouched.
        Assert.Equal("Số 9 Nguyễn Huệ", CellSegment(after, "NoHeader", "A2").Text);
        Assert.Equal("Nội bộ", CellSegment(after, "NoHeader", "B2").Text);
        Assert.Equal("Địa chỉ", CellSegment(after, "NoHeader", "A1").Text);

        // The note of the selected row is not a cell value: the rules leave it alone.
        Assert.Contains(after, segment => Location(segment).Part == XlsxPart.Note && segment.Text.Contains("Số 9 Nguyễn Huệ", StringComparison.Ordinal));

        // The edited values are gone from the whole package.
        string allText = AllText(output.FilePath!);
        foreach (string value in new[] { "Bình", "Số 2 Trần Hưng Đạo", "secret-note", "Số 1 Lê Lợi", "Số 3 Hai Bà Trưng" })
        {
            Assert.DoesNotContain(value, allText, StringComparison.Ordinal);
        }

        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task Apply_RowRuleOnly_RemovesEveryCellOfTheRowAndNothingElseAsync()
    {
        var source = Save(CreateWorkbook());
        Profile profile = CreateProfile() with { Rules = [CreateProfile().Rules[0]] };
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, BuildEdits(segments, profile));

        var after = await ExtractAsync(output);
        string[] removed = ["A3", "B3", "C3", "D3"];
        Assert.Equal(
            segments.Count - removed.Length,
            after.Count);
        Assert.DoesNotContain(after, segment => Location(segment) is { SheetName: "Data", Part: XlsxPart.Cell or XlsxPart.Formula, CellReference: { } cell } && removed.Contains(cell));
        Assert.Equal("Số 1 Lê Lợi", CellSegment(after, "Data", "B2").Text);
    }

    [Fact]
    public async Task Scan_RulesOnWorkbook_NeverFindTheHeaderRowOrNotesAsync()
    {
        var source = Save(CreateWorkbook());
        var segments = await ExtractAsync(source);
        var scanner = new Scanner(CreateProfile());

        var found = segments
            .SelectMany(segment => scanner.Scan(segment).Findings)
            .Select(finding => ((XlsxLocation)finding.Location))
            .ToList();

        Assert.All(found, location => Assert.True(location.Part is XlsxPart.Cell or XlsxPart.Formula));
        Assert.All(found, location => Assert.Equal("Data", location.SheetName));
        Assert.DoesNotContain(found, location => location.CellReference is "A1" or "B1" or "C1" or "D1");
        Assert.Equal(["A3", "B2", "B3", "B4", "C3", "D3"], found.Select(location => location.CellReference!).Order(StringComparer.Ordinal));
    }
}

