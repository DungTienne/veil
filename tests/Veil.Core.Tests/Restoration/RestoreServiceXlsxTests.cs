using System.Globalization;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;
using S = DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// End to end on Excel files: export with a recovery key, change the clean file the way an AI would (styles, a new row, a new
/// sheet, a code moved to another cell or split over rich text runs, bent, lost and made-up codes), then analyze and restore.
/// Cells that were numbers or dates come back as numbers or dates. All data is fake.
/// </summary>
public sealed class RestoreServiceXlsxTests : RestoreTestBase
{
    private const string Sheet = "Khách hàng";
    private const string SecondSheet = "Tóm tắt";
    private const string Phone = "0987654321";
    private const string Email = "a.nguyen@example.com";

    // The style indexes of XlsxTestFileBuilder that the AI puts on the cells (bold, and a currency format).
    private const uint BoldStyle = XlsxTestFileBuilder.StyleBold;
    private const uint CurrencyStyle = XlsxTestFileBuilder.StyleCurrency;

    private sealed record Scenario(
        string AiFile,
        RecoveryKey Key,
        string PhoneCode,
        string NumberPhoneCode,
        string FirstDateCode,
        string SecondDateCode,
        string FirstAccountCode,
        string SecondAccountCode);

    private async Task<Scenario> CreateAiFileAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet(Sheet);
        data.AddRow(
            1,
            builder.Shared("A1", "Họ tên"),
            builder.Shared("B1", "Số điện thoại"),
            builder.Shared("C1", "Ngày sinh"),
            builder.Shared("D1", "Số tài khoản"),
            builder.Shared("E1", "Ghi chú"));
        data.AddRow(
            2,
            builder.Shared("A2", "An"),
            XlsxTestFileBuilder.Number("B2", "912345678"),
            XlsxTestFileBuilder.Number("C2", "36692.75", XlsxTestFileBuilder.StyleDateCustom),
            XlsxTestFileBuilder.Number("D2", "1234567890123"),
            builder.Shared("E2", $"Gọi {Phone} sau 5h"),
            XlsxTestFileBuilder.Formula("F2", $"CONCATENATE(\"Liên hệ: \",\"{Phone}\")", $"Liên hệ: {Phone}"));
        data.AddRow(
            3,
            builder.Shared("A3", "Bình"),
            builder.Shared("B3", Phone),
            XlsxTestFileBuilder.Number("C3", "32874", XlsxTestFileBuilder.StyleDateBuiltIn),
            XlsxTestFileBuilder.Number("D3", "1234567890124"),
            builder.Shared("E3", Email));
        data.Notes.Add(("A2", $"Ghi chú: gọi {Phone}"));
        data.HeaderFooterXml = $"<oddHeader>&amp;LĐT {Phone}</oddHeader>";
        string original = builder.Save(PathOf(@"in\khach-hang.xlsx"));
        (IReadOnlyList<FileExportResult> files, RecoveryKey key) = await ExportWithKeyAsync(original);

        string ai = CopyAsAiFile(files[0].OutputPath!, @"ai\ket-qua.xlsx");
        var scenario = new Scenario(
            ai,
            key,
            CodeOf(key, Phone),
            CodeOf(key, "912345678"),
            CodeOf(key, "15/06/2000"),
            CodeOf(key, "01/01/1990"),
            CodeOf(key, "1234567890123"),
            CodeOf(key, "1234567890124"));
        ChangeLikeAnAi(ai, scenario);
        return scenario;
    }

    private static void ChangeLikeAnAi(string path, Scenario scenario)
    {
        using SpreadsheetDocument document = SpreadsheetDocument.Open(path, true);
        WorkbookPart workbook = document.WorkbookPart!;
        S.Sheet sheet = workbook.Workbook!.Sheets!.Elements<S.Sheet>().Single(candidate => candidate.Name == Sheet);
        var part = (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!);
        S.SheetData data = part.Worksheet!.GetFirstChild<S.SheetData>()!;
        S.Row Row(int number) => data.Elements<S.Row>().Single(row => row.RowIndex!.Value == number);
        S.Cell CellOf(string reference) => data.Descendants<S.Cell>().Single(cell => cell.CellReference!.Value == reference);

        // The AI formats cells: a bold style on the phone cell, a currency format on the account cell.
        CellOf("B2").StyleIndex = BoldStyle;
        CellOf("D2").StyleIndex = CurrencyStyle;

        // The AI moves the second birth date to another cell (with a date style) and drops the second account number.
        CellOf("C3").Remove();
        CellOf("D3").Remove();
        Row(3).Append(Inline("H3", scenario.SecondDateCode, XlsxTestFileBuilder.StyleDateBuiltIn));

        // A code split over two formatted runs; a formula with the code in a literal; a code in lower case that is the whole
        // cell of an account number; a code in lower case in a sentence; a made-up code.
        Row(2).Append(
            new S.Cell(new S.InlineString(
                new S.Run(new S.RunProperties(new S.Bold()), new S.Text(scenario.PhoneCode[..5])),
                new S.Run(new S.RunProperties(new S.Italic()), new S.Text(scenario.PhoneCode[5..]))))
            { CellReference = "I2", DataType = S.CellValues.InlineString },
            new S.Cell { CellReference = "J2", CellFormula = new S.CellFormula($"CONCATENATE(\"Gọi \",\"{scenario.PhoneCode}\")") },
            Inline("K2", $"Số {scenario.PhoneCode.ToLowerInvariant()} nhé", 0),
            Inline("L2", "[SĐT_099]", 0),
            Inline("M2", scenario.FirstAccountCode.ToLowerInvariant(), BoldStyle));

        // A row and a sheet the AI adds.
        data.Append(new S.Row(Inline("A10", "Tổng kết của AI", BoldStyle)) { RowIndex = 10 });
        WorksheetPart added = workbook.AddNewPart<WorksheetPart>();
        added.Worksheet = new S.Worksheet(new S.SheetData(
            new S.Row(Inline("A1", $"Liên hệ {scenario.PhoneCode} ngay", BoldStyle), Inline("B1", scenario.PhoneCode, 0)) { RowIndex = 1 }));
        workbook.Workbook.Sheets!.Append(new S.Sheet { Name = SecondSheet, SheetId = 99, Id = workbook.GetIdOfPart(added) });
        document.Save();
    }

    private static S.Cell Inline(string reference, string text, uint style) =>
        new(new S.InlineString(new S.Text(text) { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve }))
        {
            CellReference = reference,
            DataType = S.CellValues.InlineString,
            StyleIndex = style,
        };

    private static XElement CellElement(XDocument sheet, string reference) =>
        sheet.Descendants(Main + "c").Single(cell => (string?)cell.Attribute("r") == reference);

    private static XDocument SheetXml(string path, string sheetName)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        WorkbookPart workbook = document.WorkbookPart!;
        S.Sheet sheet = workbook.Workbook!.Sheets!.Elements<S.Sheet>().First(candidate => candidate.Name == sheetName);
        using Stream stream = ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).GetStream();
        return XDocument.Load(stream);
    }

    private static string Style(XElement cell) => (string?)cell.Attribute("s") ?? string.Empty;

    private static string StyleOf(uint style) => style.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public async Task AnalyzeAsync_AiEditedWorkbook_CountsExactBentUnknownAndLostCodesAsync()
    {
        Scenario scenario = await CreateAiFileAsync();

        RestoreAnalysis analysis = await CreateService().AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreFileAnalysis file = Assert.Single(analysis.Files);
        Assert.True(file.IsRead);

        // 14 exact codes: phone, birth date, account, two texts with the phone, formula literal, email, note, header (the first sheet);
        // the moved date, the split code, the formula of the AI, two cells of the new sheet (nine in the original cells, five of the AI).
        Assert.Equal(14, file.ExactCount);
        Assert.Equal(
            ["K2", "M2"],
            file.Pending.Select(item => Assert.IsType<XlsxLocation>(item.Location).CellReference));
        Assert.All(file.Pending, item => Assert.Equal(Sheet, ((XlsxLocation)item.Location).SheetName));
        Assert.Equal("[SĐT_099]", Assert.Single(file.Unknown).Text);
        Assert.Equal([scenario.SecondAccountCode], analysis.LostPseudonyms);
    }

    [Fact]
    public async Task RestoreAsync_NumbersAndDates_ComeBackTypedWithTheStyleOfTheAiAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        string aiHash = Hash(scenario.AiFile);
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        Assert.Equal(PathOf(@"ai\ket-qua_restored.xlsx"), file.OutputPath);
        Assert.Equal(aiHash, Hash(scenario.AiFile));
        Assert.Empty(TemporaryFiles());

        XDocument sheet = SheetXml(file.OutputPath!, Sheet);
        string Raw(string code) => scenario.Key.Entries[code].Cell!.RawValue;

        // The phone that was a number cell is a number again, with the bold style the AI gave it.
        XElement phone = CellElement(sheet, "B2");
        Assert.Null(phone.Attribute("t"));
        Assert.Equal("912345678", Assert.Single(phone.Elements()).Value);
        Assert.Equal(StyleOf(BoldStyle), Style(phone));

        // The date that stayed is the original serial with its time of day; the account number keeps the format of the AI.
        XElement date = CellElement(sheet, "C2");
        Assert.Null(date.Attribute("t"));
        Assert.Equal("36692.75", Assert.Single(date.Elements()).Value);
        Assert.Equal("36692.75", Raw(scenario.FirstDateCode));
        XElement account = CellElement(sheet, "D2");
        Assert.Null(account.Attribute("t"));
        Assert.Equal("1234567890123", Assert.Single(account.Elements()).Value);
        Assert.Equal(StyleOf(CurrencyStyle), Style(account));

        // The date the AI moved is a date in the new cell, with the date style the AI gave that cell.
        XElement moved = CellElement(sheet, "H3");
        Assert.Null(moved.Attribute("t"));
        Assert.Equal(Raw(scenario.SecondDateCode), Assert.Single(moved.Elements()).Value);
        Assert.Equal(StyleOf(XlsxTestFileBuilder.StyleDateBuiltIn), Style(moved));

        // A bent code that the user accepted and that is a whole cell is a number too.
        XElement bent = CellElement(sheet, "M2");
        Assert.Null(bent.Attribute("t"));
        Assert.Equal("1234567890123", Assert.Single(bent.Elements()).Value);
        Assert.Equal(StyleOf(BoldStyle), Style(bent));
    }

    [Fact]
    public async Task RestoreAsync_TextCodes_ComeBackAsTextInEveryPlaceAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        string output = result.Files[0].OutputPath!;
        List<string> texts = await TextsAsync(output);
        Assert.Contains($"Gọi {Phone} sau 5h", texts);
        Assert.Contains(Phone, texts);
        Assert.Contains(Email, texts);
        Assert.Contains($"Ghi chú: gọi {Phone}", texts);
        Assert.Contains($"ĐT {Phone}", texts);
        Assert.Contains($"Liên hệ {Phone} ngay", texts);
        Assert.Contains($"Số {Phone} nhé", texts);
        Assert.Contains("Tổng kết của AI", texts);

        // The formula literals, the one of the export and the one the AI wrote.
        string all = AllText(output);
        Assert.Contains($"CONCATENATE(\"Liên hệ: \",\"{Phone}\")", all, StringComparison.Ordinal);
        Assert.Contains($"CONCATENATE(\"Gọi \",\"{Phone}\")", all, StringComparison.Ordinal);

        // The split code is in the first run (bold), the second run (italic) is left empty: both formats stay.
        XElement split = CellElement(SheetXml(output, Sheet), "I2");
        Assert.Equal("inlineStr", (string?)split.Attribute("t"));
        XElement[] runs = [.. split.Descendants(Main + "r")];
        Assert.Equal(2, runs.Length);
        Assert.Equal(Phone, runs[0].Element(Main + "t")!.Value);
        Assert.NotNull(runs[0].Descendants(Main + "b").SingleOrDefault());
        Assert.NotNull(runs[1].Descendants(Main + "i").SingleOrDefault());

        // Made-up code stays; the lost value does not come back.
        Assert.Contains("[SĐT_099]", texts);
        Assert.DoesNotContain("1234567890124", all, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreAsync_StructureAndStylesOfTheAi_StayTheSameAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        string output = result.Files[0].OutputPath!;

        // The styles are the ones of the AI file, the sheets are all there (the one the AI added too), and so are the rows it added.
        Assert.True(XNode.DeepEquals(ReadPart(scenario.AiFile, "xl/styles.xml"), ReadPart(output, "xl/styles.xml")));
        using (var document = SpreadsheetDocument.Open(output, false))
        {
            Assert.Equal([Sheet, SecondSheet], document.WorkbookPart!.Workbook!.Sheets!.Elements<S.Sheet>().Select(sheet => sheet.Name!.Value!));
        }

        XDocument sheet = SheetXml(output, Sheet);
        Assert.Equal(
            SheetXml(scenario.AiFile, Sheet).Descendants(Main + "c").Select(cell => (string?)cell.Attribute("r")),
            sheet.Descendants(Main + "c").Select(cell => (string?)cell.Attribute("r")));
        Assert.Equal(StyleOf(BoldStyle), Style(CellElement(sheet, "A10")));
        Assert.Equal(StyleOf(BoldStyle), Style(CellElement(SheetXml(output, SecondSheet), "A1")));
    }

    [Fact]
    public async Task RestoreAsync_NoFuzzyAccepted_LeavesTheBentCodesAndKeepsTheirCellsAsTextAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        RestoreFileResult file = result.Files[0];
        Assert.Equal(2, file.SkippedFuzzyCount);
        XDocument sheet = SheetXml(file.OutputPath!, Sheet);
        Assert.Equal(scenario.FirstAccountCode.ToLowerInvariant(), CellElement(sheet, "M2").Value);
        Assert.Equal("inlineStr", (string?)CellElement(sheet, "M2").Attribute("t"));
        Assert.Contains($"Số {scenario.PhoneCode.ToLowerInvariant()} nhé", await TextsAsync(file.OutputPath!));
    }
}
