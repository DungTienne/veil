using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>End to end: the scanner with column and row condition rules, and the built-in detectors, on a generated document.</summary>
public sealed class DocxColumnRulesTests : DocxExtractTestBase
{
    private const string AddressRuleId = "rule.address";
    private const string InternalRuleId = "rule.internal";

    private static Profile CreateProfile() => new(
        "test",
        [
            new RowConditionRule(InternalRuleId, "Internal rows", true, new RedactionOptions(RedactionMethod.Remove), "Phân loại", "Nội bộ"),
            new ColumnRule(AddressRuleId, "Address", true, new RedactionOptions(RedactionMethod.MaskAll), "Địa chỉ"),
        ],
        []);

    private DocumentSource CreateDocument()
    {
        string deleted = "<w:del w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"><w:r><w:delText>deleted-note</w:delText></w:r></w:del>";
        var builder = new DocxTestFileBuilder();
        builder.Add(
            ParaText("Địa chỉ"),
            ParaText("Số 9 Nguyễn Huệ"),
            Table(
                TextRow("Họ tên", "Địa chỉ liên hệ", "Phân loại", "Ghi chú"),
                TextRow("An", "Số 1 Lê Lợi", "Công khai", "keep-note"),
                Row([CellText("Bình"), CellText("Số 2 Trần Hưng Đạo"), CellText("  nội  BỘ "), Cell(Para(Run("secret-note"), deleted))]),
                TextRow("Châu", "Số 3 Hai Bà Trưng", "Công khai", "other")));
        return Save(builder);
    }

    [Fact]
    public async Task Scan_ColumnAndRowRules_FindOnlyTheSelectedCellsOfTheTableAsync()
    {
        var segments = await ExtractAsync(CreateDocument());
        var scanner = new Scanner(CreateProfile());

        var found = segments
            .SelectMany(segment => scanner.Scan(segment).Findings)
            .ToList();

        // The address column of every row, and every cell of the "Nội bộ" row (once each); never the header row, the
        // paragraphs outside the table or the deleted text.
        var cells = found.Select(finding => ((DocxLocation)finding.Location).Cell!.Value).Select(cell => (cell.Row, cell.Column)).Order().ToList();
        Assert.Equal([(1, 1), (2, 0), (2, 1), (2, 2), (2, 3), (3, 1)], cells);
        Assert.All(found, finding => Assert.Equal(DocxContent.Paragraph, ((DocxLocation)finding.Location).Content));
        Assert.DoesNotContain(found, finding => finding.Value is "keep-note" or "other" or "deleted-note" or "Họ tên" or "Số 9 Nguyễn Huệ");
        Assert.Equal(InternalRuleId, found.Single(finding => finding.Value == "Bình").RuleId);
        Assert.Equal(InternalRuleId, found.Single(finding => finding.Value == "Số 2 Trần Hưng Đạo").RuleId);
        Assert.Equal(AddressRuleId, found.Single(finding => finding.Value == "Số 1 Lê Lợi").RuleId);
    }

    [Fact]
    public async Task Scan_RowRuleOnly_SelectsEveryValueOfTheRowAndNothingElseAsync()
    {
        var segments = await ExtractAsync(CreateDocument());
        var scanner = new Scanner(CreateProfile() with { Rules = [CreateProfile().Rules[0]] });

        var found = segments.SelectMany(segment => scanner.Scan(segment).Findings).ToList();

        Assert.Equal(["Bình", "Số 2 Trần Hưng Đạo", "nội  BỘ", "secret-note"], found.Select(finding => finding.Value));
    }

    [Fact]
    public async Task Scan_SplitRunPhoneAndEmail_AreFoundByTheDefaultProfileAsync()
    {
        var source = SaveBody(
            ParaRuns("Liên hệ: 0912", " 345", "678 hoặc an.nguyen@", "example.com"),
            Para(Run("Giá trị "), "<w:r><w:t>0987</w:t></w:r>", "<w:ins w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"><w:r><w:t>654321</w:t></w:r></w:ins>"));
        var segments = await ExtractAsync(source);
        var scanner = new Scanner(DefaultProfile.Create("Test"));

        var values = segments.SelectMany(segment => scanner.Scan(segment).Findings).Select(finding => finding.Value).ToList();

        Assert.Equal(["0912 345678", "an.nguyen@example.com", "0987654321"], values);
    }

    [Fact]
    public async Task Scan_FindingOffsets_PointIntoTheJoinedParagraphTextAsync()
    {
        var source = SaveBody(ParaRuns("Gọi 0912", "345678 ngay"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        Finding finding = Assert.Single(new Scanner(DefaultProfile.Create("Test")).Scan(segment).Findings);

        Assert.Equal("Gọi 0912345678 ngay"[finding.Start..(finding.Start + finding.Length)], finding.Value);
        Assert.Equal(4, finding.Start);
    }
}
