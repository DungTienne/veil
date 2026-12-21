using System.Globalization;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;
using S = DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// Plan 24 decisions 13 and 14 on a workbook: a value that is first seen in a number cell and later in text comes back in text
/// with the spelling of the text, and a date goes back as a date only into a cell with a date format. All data is fake.
/// </summary>
public sealed class RestoreServiceXlsxSpellingTests : RestoreTestBase
{
    private const string Sheet = "Khách hàng";
    private const string TextPhone = "0912345678";
    private const string NumberPhone = "912345678";
    private const string Date = "15/06/2000";

    private sealed record Scenario(string AiFile, RecoveryKey Key, string PhoneCode, string DateCode);

    // The number cell with the phone comes first, so the number was the first spelling the export met; the sentence comes after.
    private async Task<Scenario> CreateAiFileAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet(Sheet);
        data.AddRow(
            1,
            builder.Shared("A1", "Họ tên"),
            builder.Shared("B1", "Số điện thoại"),
            builder.Shared("C1", "Ngày sinh"),
            builder.Shared("E1", "Ghi chú"));
        data.AddRow(
            2,
            builder.Shared("A2", "An"),
            XlsxTestFileBuilder.Number("B2", NumberPhone),
            XlsxTestFileBuilder.Number("C2", "36692.75", XlsxTestFileBuilder.StyleDateCustom),
            builder.Shared("E2", $"Gọi {TextPhone} sau 5h"));
        string original = builder.Save(PathOf(@"in\khach-hang.xlsx"));
        (IReadOnlyList<FileExportResult> files, RecoveryKey key) = await ExportWithKeyAsync(original);

        string ai = CopyAsAiFile(files[0].OutputPath!, @"ai\ket-qua.xlsx");
        var scenario = new Scenario(ai, key, CodeOf(key, TextPhone), CodeOf(key, Date));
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

        // The date goes to a cell with a bold (not date) format and to a cell with a date format; the phone to a cell of its own.
        data.Elements<S.Row>().Single(row => row.RowIndex!.Value == 2).Append(
            Inline("G2", scenario.DateCode, XlsxTestFileBuilder.StyleBold),
            Inline("H2", scenario.DateCode, XlsxTestFileBuilder.StyleDateBuiltIn),
            Inline("I2", scenario.PhoneCode, XlsxTestFileBuilder.StyleBold));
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

    private static XDocument SheetXml(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        WorkbookPart workbook = document.WorkbookPart!;
        S.Sheet sheet = workbook.Workbook!.Sheets!.Elements<S.Sheet>().First(candidate => candidate.Name == Sheet);
        using Stream stream = ((WorksheetPart)workbook.GetPartById(sheet.Id!.Value!)).GetStream();
        return XDocument.Load(stream);
    }

    private static string StyleOf(uint style) => style.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public async Task Export_ValueFirstSeenInANumberCell_KeepsTheSpellingOfTheTextAndTheCellAsync()
    {
        Scenario scenario = await CreateAiFileAsync();

        RecoveryEntry phone = scenario.Key.Entries[scenario.PhoneCode];

        Assert.Equal(TextPhone, phone.Original);
        Assert.Equal(NumberPhone, phone.Cell!.RawValue);
    }

    [Fact]
    public async Task RestoreAsync_PhoneSeenFirstAsANumber_ComesBackWithItsLeadingZeroInTextAndAsANumberInACellAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        XDocument sheet = SheetXml(result.Files[0].OutputPath!);
        XElement number = CellElement(sheet, "B2");
        Assert.Null(number.Attribute("t"));
        Assert.Equal(NumberPhone, Assert.Single(number.Elements()).Value);
        XElement bold = CellElement(sheet, "I2");
        Assert.Null(bold.Attribute("t"));
        Assert.Equal(NumberPhone, Assert.Single(bold.Elements()).Value);
        Assert.Equal(StyleOf(XlsxTestFileBuilder.StyleBold), (string?)bold.Attribute("s"));
        Assert.Contains($"Gọi {TextPhone} sau 5h", await TextsAsync(result.Files[0].OutputPath!));

        // Cells went back to numbers, so Excel is asked to calculate the formulas that may depend on them.
        Assert.Equal("1", (string?)ReadPart(result.Files[0].OutputPath!, "xl/workbook.xml").Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad"));
    }

    [Fact]
    public async Task RestoreAsync_DateInACell_IsADateOnlyWhereTheAiGaveADateFormatAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        XDocument sheet = SheetXml(result.Files[0].OutputPath!);

        // The cell that stayed a date and the cell the AI gave a date format: the serial, with the style of the AI.
        XElement kept = CellElement(sheet, "C2");
        Assert.Null(kept.Attribute("t"));
        Assert.Equal("36692.75", Assert.Single(kept.Elements()).Value);
        XElement dated = CellElement(sheet, "H2");
        Assert.Null(dated.Attribute("t"));
        Assert.Equal("36692.75", Assert.Single(dated.Elements()).Value);
        Assert.Equal(StyleOf(XlsxTestFileBuilder.StyleDateBuiltIn), (string?)dated.Attribute("s"));

        // The cell the AI formatted as bold would show the serial as a plain number: it gets the date as text.
        XElement text = CellElement(sheet, "G2");
        Assert.Equal("inlineStr", (string?)text.Attribute("t"));
        Assert.Equal(Date, text.Value);
        Assert.Equal(StyleOf(XlsxTestFileBuilder.StyleBold), (string?)text.Attribute("s"));
    }
}
