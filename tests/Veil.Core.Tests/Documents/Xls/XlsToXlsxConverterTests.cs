using System.Globalization;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

public sealed class XlsToXlsxConverterTests : XlsTestBase
{
    private const string Customers = "Khách hàng";

    [Theory]
    [InlineData("basic.xls")]
    [InlineData("lost-parts.xls")]
    [InlineData("excel95.xls")]
    [InlineData("empty.xls")]
    [InlineData("special.xls")]
    [InlineData("autofilter.xls")]
    public void Convert_Fixture_HasNoValidationErrors(string fixture)
    {
        byte[] xlsx = ConvertFixture(fixture);

        List<string> errors = ValidationErrors(xlsx);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsSheetNamesOrderAndVisibility()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        List<XElement> sheets = [.. WorkbookXml(xlsx).Descendants(Main + "sheet")];
        Assert.Equal(["Khách hàng", "Đơn hàng", "Sheet ẩn", "Sheet rất ẩn"], sheets.Select(sheet => (string)sheet.Attribute("name")!));
        Assert.Equal([null, null, "hidden", "veryHidden"], sheets.Select(sheet => (string?)sheet.Attribute("state")));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsTheActiveSheet()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        Assert.Equal("1", (string?)WorkbookXml(xlsx).Descendants(Main + "workbookView").Single().Attribute("activeTab"));
        Assert.Null(SheetXml(xlsx, Customers).Descendants(Main + "sheetView").SingleOrDefault());
        XElement view = SheetXml(xlsx, "Đơn hàng").Descendants(Main + "sheetView").Single();
        Assert.Equal("1", (string?)view.Attribute("tabSelected"));
    }

    [Fact]
    public void Convert_BasicFixture_WritesTextsNumbersBooleansErrorsAndDates()
    {
        byte[] xlsx = ConvertFixture("basic.xls");
        XDocument sheet = SheetXml(xlsx, Customers);

        Assert.Equal("Họ tên", CellString(xlsx, sheet, "A1"));
        Assert.Equal("0912 345 678", CellString(xlsx, sheet, "B2"));
        Assert.Equal("001201012345", CellString(xlsx, sheet, "D2"));

        // A phone stored as a number stays a number (the leading zero was lost in the file itself).
        XElement phone = CellElement(sheet, "B3");
        Assert.Null(phone.Attribute("t"));
        Assert.Equal("912345678", CellValue(phone));

        // Booleans, errors, formula results (text and number) and money.
        XElement flag = CellElement(sheet, "F2");
        Assert.Equal("b", (string?)flag.Attribute("t"));
        Assert.Equal("1", CellValue(flag));
        Assert.Equal("0", CellValue(CellElement(sheet, "F3")));
        XElement error = CellElement(sheet, "G2");
        Assert.Equal("e", (string?)error.Attribute("t"));
        Assert.Equal("#N/A", CellValue(error));
        Assert.Equal("lien he: a.nguyen@example.com", CellString(xlsx, sheet, "H2"));
        Assert.Equal("52", CellValue(CellElement(sheet, "I2")));
        Assert.Equal("1234567.5", CellValue(CellElement(sheet, "J2")));

        // The date is the serial number with a date format; formulas are not written.
        XElement date = CellElement(sheet, "E2");
        Assert.Equal("45430", CellValue(date));
        Assert.Empty(sheet.Descendants(Main + "f"));

        // A cell with a value in a hidden column and a hidden row is kept.
        Assert.Equal("0944 555 666", CellString(xlsx, sheet, "K2"));
        Assert.Equal("Phạm Thu Dung", CellString(xlsx, sheet, "A5"));

        // Hidden and very hidden sheets keep their data.
        Assert.Equal("khoi.vo@example.com", CellString(xlsx, SheetXml(xlsx, "Sheet ẩn"), "B2"));
        Assert.Equal("0901 222 333", CellString(xlsx, SheetXml(xlsx, "Sheet rất ẩn"), "B2"));
    }

    [Fact]
    public void Convert_BasicFixture_SharesIdenticalStringsAndSkipsEmptyCells()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        List<string> strings = SharedStrings(xlsx);
        Assert.Equal(strings.Count, strings.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(1, strings.Count(text => text == "Họ tên"));

        // Two sheets use "Họ tên" (header of sheets 1, 3 and 4): one item, three uses.
        XDocument sheet = SheetXml(xlsx, Customers);
        Assert.Null(FindCell(sheet, "E3"));
        Assert.Equal(CellValue(CellElement(sheet, "A1")), CellValue(CellElement(SheetXml(xlsx, "Sheet ẩn"), "A1")));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsNumberFormats()
    {
        byte[] xlsx = ConvertFixture("basic.xls");
        XDocument sheet = SheetXml(xlsx, Customers);

        XElement date = StyleOf(xlsx, sheet, "E2")!;
        Assert.Equal("dd/mm/yyyy", FormatCode(xlsx, date));
        Assert.Equal("1", (string?)date.Attribute("applyNumberFormat"));

        XElement money = StyleOf(xlsx, sheet, "J2")!;
        Assert.Equal("#,##0.00\\ \"đ\"", FormatCode(xlsx, money));

        // Built-in formats keep their ids and add no numFmt entry: text (49) and thousands (3).
        Assert.Equal("49", (string?)StyleOf(xlsx, sheet, "B2")!.Attribute("numFmtId"));
        Assert.Equal("3", (string?)StyleOf(xlsx, SheetXml(xlsx, "Đơn hàng"), "D2")!.Attribute("numFmtId"));
        Assert.Equal(2, StylesXml(xlsx).Descendants(Main + "numFmt").Count());

        // The converted workbook reads a date cell as a date, so it is not scanned.
        using var stream = new MemoryStream(xlsx);
        using var document = SpreadsheetDocument.Open(stream, false);
        DateStyles dateStyles = DateStyles.Load(document.WorkbookPart!);
        Assert.True(dateStyles.IsDate(uint.Parse((string)CellElement(sheet, "E2").Attribute("s")!, CultureInfo.InvariantCulture)));
        Assert.False(dateStyles.IsDate(uint.Parse((string)CellElement(sheet, "J2").Attribute("s")!, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Convert_BasicFixture_DateCellReadsAsACalendarDateInTheXlsxReader()
    {
        // The .xls date cell (a header of a birth column would make the scan read it) keeps a date number format and
        // its serial, so the xlsx cell reader gives the day it shows in Excel.
        byte[] xlsx = ConvertFixture("basic.xls");
        XDocument sheet = SheetXml(xlsx, Customers);
        using var stream = new MemoryStream(xlsx);
        using var document = SpreadsheetDocument.Open(stream, false);
        DateStyles dateStyles = DateStyles.Load(document.WorkbookPart!);
        var cell = new Cell(CellElement(sheet, "E2").ToString());

        CellTextKind kind = CellContent.TryRead(cell, null!, dateStyles, out string text, out _);

        Assert.Equal(CellTextKind.Date, kind);
        Assert.Equal("18/05/2024", text);
        Assert.False(dateStyles.Date1904);
    }

    [Fact]
    public void Convert_BasicFixture_DeduplicatesStyles()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        List<XElement> formats = [.. StylesXml(xlsx).Root!.Element(Main + "cellXfs")!.Elements(Main + "xf")];
        var keys = formats.Select(format => string.Join('|', format.Attributes().OrderBy(attribute => attribute.Name.LocalName).Select(attribute => attribute.Name.LocalName + "=" + attribute.Value)) + format.Element(Main + "alignment")?.ToString(SaveOptions.DisableFormatting)).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("0", (string?)formats[0].Attribute("numFmtId"));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsHiddenRowsColumnsHeightsAndWidths()
    {
        byte[] xlsx = ConvertFixture("basic.xls");
        XDocument sheet = SheetXml(xlsx, Customers);

        Assert.Equal("1", (string?)sheet.Descendants(Main + "row").Single(row => (string?)row.Attribute("r") == "5").Attribute("hidden"));
        XElement tall = sheet.Descendants(Main + "row").Single(row => (string?)row.Attribute("r") == "8");
        Assert.Equal("45", (string?)tall.Attribute("ht"));
        Assert.Equal("1", (string?)tall.Attribute("customHeight"));
        Assert.Null(sheet.Descendants(Main + "row").Single(row => (string?)row.Attribute("r") == "2").Attribute("ht"));

        List<XElement> columns = [.. sheet.Descendants(Main + "col")];
        Assert.Equal(["1", "2", "3", "11"], columns.Select(column => (string)column.Attribute("min")!));
        Assert.Equal(24.7109375, double.Parse((string)columns[0].Attribute("width")!, CultureInfo.InvariantCulture), 6);
        Assert.Equal(16.7109375, double.Parse((string)columns[1].Attribute("width")!, CultureInfo.InvariantCulture), 6);
        Assert.Equal(30.7109375, double.Parse((string)columns[2].Attribute("width")!, CultureInfo.InvariantCulture), 6);
        Assert.Equal("1", (string?)columns[3].Attribute("hidden"));
        Assert.All(columns.Take(3), column => Assert.Null(column.Attribute("hidden")));
        Assert.All(columns, column => Assert.Equal("1", (string?)column.Attribute("customWidth")));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsMergedCells()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        XElement merge = SheetXml(xlsx, Customers).Descendants(Main + "mergeCell").Single();
        Assert.Equal("A7:D7", (string?)merge.Attribute("ref"));
        Assert.Empty(SheetXml(xlsx, "Đơn hàng").Descendants(Main + "mergeCell"));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsAlignmentAndIndent()
    {
        byte[] xlsx = ConvertFixture("basic.xls");
        XDocument sheet = SheetXml(xlsx, Customers);

        XElement centered = StyleOf(xlsx, sheet, "A8")!.Element(Main + "alignment")!;
        Assert.Equal("center", (string?)centered.Attribute("horizontal"));
        Assert.Null(centered.Attribute("vertical"));

        XElement top = StyleOf(xlsx, sheet, "B8")!.Element(Main + "alignment")!;
        Assert.Equal("top", (string?)top.Attribute("vertical"));
        Assert.Null(top.Attribute("horizontal"));

        XElement indented = StyleOf(xlsx, sheet, "C8")!.Element(Main + "alignment")!;
        Assert.Equal("left", (string?)indented.Attribute("horizontal"));
        Assert.Equal("2", (string?)indented.Attribute("indent"));
    }

    [Fact]
    public void Convert_BasicFixture_KeepsHeaderAndFooterText()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        XElement headerFooter = SheetXml(xlsx, Customers).Descendants(Main + "headerFooter").Single();
        Assert.Equal("&CHotline 0912 345 678", headerFooter.Element(Main + "oddHeader")!.Value);
        Assert.Equal("&Lcskh@example.com", headerFooter.Element(Main + "oddFooter")!.Value);
        Assert.Null(headerFooter.Attribute("differentFirst"));
        Assert.Null(headerFooter.Attribute("differentOddEven"));
        Assert.Empty(SheetXml(xlsx, "Đơn hàng").Descendants(Main + "headerFooter"));
    }

    [Fact]
    public void Convert_BasicFixture_WritesNoDocumentProperties()
    {
        byte[] xlsx = ConvertFixture("basic.xls");

        Assert.DoesNotContain(EntryNames(xlsx), name => name.StartsWith("docProps/", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Convert_TwiceOnTheSameFile_GivesTheSameContent()
    {
        foreach (string fixture in new[] { "basic.xls", "special.xls", "lost-parts.xls" })
        {
            byte[] first = ConvertFixture(fixture);
            byte[] second = ConvertFixture(fixture);

            // The zip entries carry their time stamps and the package relationship ids are random, so the parts are compared,
            // not the file, and the package-level relationships are left out.
            List<string> names = EntryNames(first);
            Assert.Equal(names, EntryNames(second));
            foreach (string name in names.Where(static name => name != "_rels/.rels"))
            {
                Assert.Equal(ZipPartXml(first, name).ToString(SaveOptions.DisableFormatting), ZipPartXml(second, name).ToString(SaveOptions.DisableFormatting));
            }
        }
    }

    [Fact]
    public void Convert_EmptyFixture_GivesOneEmptySheet()
    {
        byte[] xlsx = ConvertFixture("empty.xls");

        XElement sheet = Assert.Single(WorkbookXml(xlsx).Descendants(Main + "sheet"));
        Assert.Equal("Sheet1", (string?)sheet.Attribute("name"));
        Assert.Empty(SheetXml(xlsx, "Sheet1").Descendants(Main + "c"));
        Assert.Empty(SharedStrings(xlsx));
    }

    [Fact]
    public void Convert_Excel95Fixture_ReadsTheBiff5Text()
    {
        byte[] xlsx = ConvertFixture("excel95.xls");

        Assert.Equal(["Khach hang", "Sheet2"], WorkbookXml(xlsx).Descendants(Main + "sheet").Select(sheet => (string)sheet.Attribute("name")!));
        XDocument sheet = SheetXml(xlsx, "Khach hang");
        Assert.Equal("Nguyen Van An", CellString(xlsx, sheet, "A2"));
        Assert.Equal("0912 345 678", CellString(xlsx, sheet, "B2"));
        Assert.Equal("binh.tran@example.org", CellString(xlsx, sheet, "C3"));
        Assert.Equal("100", CellValue(CellElement(sheet, "D2")));
        Assert.Equal("300", CellValue(CellElement(sheet, "D4")));
    }

    [Fact]
    public void Convert_LostPartsFixture_KeepsValuesAndDropsTheRest()
    {
        byte[] xlsx = ConvertFixture("lost-parts.xls");

        Assert.Equal(["Phần mất"], WorkbookXml(xlsx).Descendants(Main + "sheet").Select(sheet => (string)sheet.Attribute("name")!));
        XDocument sheet = SheetXml(xlsx, "Phần mất");
        Assert.Equal("lien.he@example.com", CellString(xlsx, sheet, "C2"));
        Assert.Equal("3", CellValue(CellElement(sheet, "E2")));
        Assert.Empty(sheet.Descendants(Main + "hyperlink"));
        Assert.Empty(sheet.Descendants(Main + "dataValidation"));
        Assert.DoesNotContain(EntryNames(xlsx), name => name.Contains("comments", StringComparison.OrdinalIgnoreCase) || name.Contains("drawing", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Convert_AutoFilterFixture_KeepsTheValues()
    {
        byte[] xlsx = ConvertFixture("autofilter.xls");

        XDocument sheet = SheetXml(xlsx, "Lọc");
        Assert.Equal("Ngô Bảo Châu", CellString(xlsx, sheet, "A2"));
        Assert.Equal("kiet.ly@example.com", CellString(xlsx, sheet, "C3"));
    }

    [Fact]
    public void Convert_SpecialFixture_EncodesControlCharactersAndLiteralEscapes()
    {
        byte[] xlsx = ConvertFixture("special.xls");
        XDocument sheet = SheetXml(xlsx, "Đặc biệt");

        // A control character that XML cannot hold is stored as _xHHHH_; a text that already looks like one is escaped.
        Assert.Equal("ctl:_x0001__x001F_:end", CellString(xlsx, sheet, "B2"));
        Assert.Equal("literal _x005F_x0041_ here", CellString(xlsx, sheet, "B3"));
        Assert.Equal("  padded  ", CellString(xlsx, sheet, "B4"));
        Assert.Equal("line one\nline two", CellString(xlsx, sheet, "B5"));
    }

    [Fact]
    public void Convert_SpecialFixture_PreservesLeadingAndTrailingSpaces()
    {
        byte[] xlsx = ConvertFixture("special.xls");

        XElement padded = ZipPartXml(xlsx, "xl/sharedStrings.xml").Descendants(Main + "t").Single(text => text.Value == "  padded  ");
        Assert.Equal("preserve", (string?)padded.Attribute(XNamespace.Xml + "space"));
    }

    [Fact]
    public void Convert_SpecialFixture_WritesTimesDatesAndExtremeNumbers()
    {
        byte[] xlsx = ConvertFixture("special.xls");
        XDocument sheet = SheetXml(xlsx, "Đặc biệt");

        // A time without a date is a fraction of a day; a date with a time is its serial number; a duration is in days.
        Assert.Equal("0.5", CellValue(CellElement(sheet, "C2")));
        Assert.Equal("45430.75", CellValue(CellElement(sheet, "D2")));
        Assert.Equal(1E+25, double.Parse(CellValue(CellElement(sheet, "E2")), CultureInfo.InvariantCulture));
        Assert.Equal(-0.000123456789, double.Parse(CellValue(CellElement(sheet, "F2")), CultureInfo.InvariantCulture));
        Assert.Equal("1.5", CellValue(CellElement(sheet, "G2")));
        Assert.Equal("0.256", CellValue(CellElement(sheet, "H2")));
        Assert.Equal("46", (string?)StyleOf(xlsx, sheet, "G2")!.Attribute("numFmtId"));

        // The time and date cells are date styles, so they are skipped by the text scan.
        using var stream = new MemoryStream(xlsx);
        using var document = SpreadsheetDocument.Open(stream, false);
        DateStyles dateStyles = DateStyles.Load(document.WorkbookPart!);
        foreach (string reference in new[] { "C2", "D2", "G2" })
        {
            Assert.True(dateStyles.IsDate(uint.Parse((string)CellElement(sheet, reference).Attribute("s")!, CultureInfo.InvariantCulture)), reference);
        }

        Assert.False(dateStyles.IsDate(uint.Parse((string)CellElement(sheet, "H2").Attribute("s")!, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Convert_NullStream_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => XlsToXlsxConverter.Convert(null!, Token));
    }

    [Fact]
    public void Convert_CancelledToken_Throws()
    {
        using FileStream file = XlsFixtures.Open("basic.xls");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => XlsToXlsxConverter.Convert(file, cancelled.Token));
    }

    [Theory]
    [InlineData("plain text", "plain text")]
    [InlineData("", "")]
    [InlineData("tab\there\nnew\rline", "tab\there\nnew\rline")]
    [InlineData("a\u0001b", "a_x0001_b")]
    [InlineData("\u001F\u0000", "_x001F__x0000_")]
    [InlineData("￾￿", "_xFFFE__xFFFF_")]
    [InlineData("_x0041_", "_x005F_x0041_")]
    [InlineData("_X00aB_ and _x0001_", "_x005F_X00aB_ and _x005F_x0001_")]
    [InlineData("_x41_ _xZZZZ_ x0041_ _x0041", "_x41_ _xZZZZ_ x0041_ _x0041")]
    [InlineData("_x0041__x0042_", "_x005F_x0041__x005F_x0042_")]
    [InlineData("snake_case_name", "snake_case_name")]
    [InlineData("Việt Nam 😀", "Việt Nam 😀")]
    public void EncodeXmlText_Text_IsEncodedLikeExcel(string text, string expected)
    {
        Assert.Equal(expected, XlsToXlsxConverter.EncodeXmlText(text));
    }

    [Fact]
    public void EncodeXmlText_LoneSurrogates_AreEncodedAndPairsKept()
    {
        // Built at run time: a lone surrogate cannot be stored in an attribute argument.
        char high = (char)0xD800;
        char low = (char)0xDC00;

        Assert.Equal("lone _xD800_ high", XlsToXlsxConverter.EncodeXmlText("lone " + high + " high"));
        Assert.Equal("lone _xDC00_ low", XlsToXlsxConverter.EncodeXmlText("lone " + low + " low"));
        Assert.Equal("end _xD800_", XlsToXlsxConverter.EncodeXmlText("end " + high));
        Assert.Equal("_xD800__x0001_", XlsToXlsxConverter.EncodeXmlText(high + "\u0001"));
        Assert.Equal("_xDC00__xD800_", XlsToXlsxConverter.EncodeXmlText(low.ToString() + high));
        Assert.Equal("pair " + high + low + " kept", XlsToXlsxConverter.EncodeXmlText("pair " + high + low + " kept"));
    }

    [Fact]
    public void EncodeXmlText_NullText_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => XlsToXlsxConverter.EncodeXmlText(null!));
    }
}
