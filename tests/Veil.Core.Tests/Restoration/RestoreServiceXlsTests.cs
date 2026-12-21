using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Restoration;
using Veil.Core.Tests.Performance;
using Xunit;
using S = DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// An .xls file that an AI returned (or that the user saved again): its codes are restored and the copy is an .xlsx file next to it,
/// the same as for an export. All data is fake.
/// </summary>
public sealed class RestoreServiceXlsTests : RestoreTestBase
{
    private const string Phone = "0912 345 678";

    private static RecoveryKey Key() => new(
        Guid.NewGuid(),
        RecoveryTestData.CreatedAt,
        ["goc.xls"],
        new Dictionary<string, RecoveryEntry>
        {
            ["[SĐT_001]"] = new(Phone),
            ["[STK_001]"] = new("1234567890123", new OriginalCell(OriginalCellKind.Number, "1234567890123")),
            ["[EMAIL_001]"] = new("a.nguyen@example.com"),
        });

    private string CreateAiXls()
    {
        string path = PathOf(@"ai\ket-qua.xls");
        LargeXlsWriter.WriteTexts(
            path,
            [
                ["Họ tên", "SĐT", "Số tài khoản", "Ghi chú"],
                ["An", "[SĐT_001]", "[STK_001]", "mail [email_001] nhé"],
                ["Bình", "[SĐT_099]", "[STK_001]", "Gọi [SĐT_001] sau 5h"],
            ]);
        return path;
    }

    [Fact]
    public async Task RestoreAsync_Xls_WritesAnXlsxCopyNextToItWithTypedCellsAndTheTextsBackAsync()
    {
        string ai = CreateAiXls();
        string aiHash = Hash(ai);
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], PseudonymLookup.From(Key()), Parallel, ct: Token);

        RestoreFileAnalysis read = Assert.Single(analysis.Files);
        Assert.Equal(DocumentType.Xls, read.Type);
        Assert.Equal(4, read.ExactCount);
        Assert.Equal("email_001", Assert.Single(read.Pending).MatchedText.Trim('[', ']'));
        Assert.Equal("[SĐT_099]", Assert.Single(read.Unknown).Text);
        Assert.Empty(analysis.LostPseudonyms);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        Assert.Equal(DocumentType.Xls, file.Type);
        Assert.Equal(PathOf(@"ai\ket-qua_restored.xlsx"), file.OutputPath);
        Assert.Equal(aiHash, Hash(ai));
        Assert.Empty(TemporaryFiles());

        List<string> texts = await TextsAsync(file.OutputPath!);
        Assert.Contains(Phone, texts);
        Assert.Contains("mail a.nguyen@example.com nhé", texts);
        Assert.Contains($"Gọi {Phone} sau 5h", texts);
        Assert.Contains("[SĐT_099]", texts);

        // The account number cell that held only the code is a number again.
        using var document = SpreadsheetDocument.Open(file.OutputPath!, false);
        WorkbookPart workbook = document.WorkbookPart!;
        S.Sheet sheet = workbook.Workbook!.Sheets!.Elements<S.Sheet>().First();
        using Stream stream = ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).GetStream();
        XElement cell = XDocument.Load(stream).Descendants(Main + "c").Single(candidate => (string?)candidate.Attribute("r") == "C2");
        Assert.Null(cell.Attribute("t"));
        Assert.Equal("1234567890123", Assert.Single(cell.Elements()).Value);
    }

    [Fact]
    public async Task RestoreAsync_XlsWhoseXlsxNameIsTaken_NumbersTheNameAsync()
    {
        string ai = CreateAiXls();
        File.WriteAllText(PathOf(@"ai\ket-qua_restored.xlsx"), "taken");
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([ai], PseudonymLookup.From(Key()), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        Assert.Equal(PathOf(@"ai\ket-qua_restored (2).xlsx"), result.Files[0].OutputPath);
        Assert.Equal("taken", File.ReadAllText(PathOf(@"ai\ket-qua_restored.xlsx")));
    }
}
