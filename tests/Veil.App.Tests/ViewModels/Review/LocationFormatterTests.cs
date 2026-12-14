using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The text of a location for every kind of place in a workbook, a document and a text.</summary>
public sealed class LocationFormatterTests
{
    private static XlsxLocation Xlsx(XlsxPart part, string? cell, int index = 0) => new("doc", 0, "KH_HaNoi", part, cell, index);

    private static DocxLocation Docx(
        DocxPart part,
        int partIndex = 0,
        int paragraph = 0,
        DocxContent content = DocxContent.Paragraph,
        DocxTableCell? cell = null,
        bool inTextBox = false) =>
        new("doc", part, partIndex, paragraph, content, 0, cell, inTextBox);

    private static readonly (XlsxLocation Location, string Text)[] _xlsx =
    [
        (Xlsx(XlsxPart.Cell, "D15"), "KH_HaNoi!D15"),
        (Xlsx(XlsxPart.Formula, "D15", 1), "KH_HaNoi!D15 · công thức"),
        (Xlsx(XlsxPart.Note, "D15"), "KH_HaNoi!D15 · ghi chú"),
        (Xlsx(XlsxPart.ThreadedComment, "D15"), "KH_HaNoi!D15 · comment"),
        (Xlsx(XlsxPart.HeaderFooter, null, 0), "KH_HaNoi · Header trang lẻ · trái"),
        (Xlsx(XlsxPart.HeaderFooter, null, 1), "KH_HaNoi · Header trang lẻ · giữa"),
        (Xlsx(XlsxPart.HeaderFooter, null, 5), "KH_HaNoi · Footer trang lẻ · phải"),
        (Xlsx(XlsxPart.HeaderFooter, null, 6), "KH_HaNoi · Header trang chẵn · trái"),
        (Xlsx(XlsxPart.HeaderFooter, null, 10), "KH_HaNoi · Footer trang chẵn · giữa"),
        (Xlsx(XlsxPart.HeaderFooter, null, 12), "KH_HaNoi · Header trang đầu · trái"),
        (Xlsx(XlsxPart.HeaderFooter, null, 17), "KH_HaNoi · Footer trang đầu · phải"),
        (Xlsx(XlsxPart.Drawing, null, 3), "KH_HaNoi · hình vẽ"),
        (Xlsx(XlsxPart.Chart, null, 2), "KH_HaNoi · biểu đồ"),
        (Xlsx(XlsxPart.DataValidation, "B2:B20"), "KH_HaNoi!B2:B20 · danh sách chọn"),
        (Xlsx(XlsxPart.Hyperlink, "C3", 0), "KH_HaNoi!C3 · địa chỉ liên kết"),
        (Xlsx(XlsxPart.Hyperlink, "C3", 4), "KH_HaNoi!C3 · chú thích liên kết"),
        (Xlsx(XlsxPart.Hyperlink, "C3", 8), "KH_HaNoi!C3 · chữ hiển thị của liên kết"),
        (Xlsx(XlsxPart.AltText, null, 4), "KH_HaNoi · mô tả hình"),
        (Xlsx(XlsxPart.AltText, null, 5), "KH_HaNoi · tiêu đề hình"),
        (Xlsx(XlsxPart.SmartArt, null, 1), "KH_HaNoi · SmartArt"),
    ];

    private static readonly (DocxLocation Location, string Text)[] _docx =
    [
        (Docx(DocxPart.Body, paragraph: 11), "Thân văn bản · đoạn 12"),
        (Docx(DocxPart.Body, paragraph: 3, cell: new DocxTableCell(1, 2, 0)), "Bảng 2 · dòng 3, cột 1"),
        (Docx(DocxPart.Body, paragraph: 3, inTextBox: true), "Thân văn bản · đoạn 4 · hộp văn bản"),
        (Docx(DocxPart.Header, partIndex: 0), "Header mục 1 · đoạn 1"),
        (Docx(DocxPart.Header, partIndex: 4, paragraph: 1), "Header mục 2 (trang đầu) · đoạn 2"),
        (Docx(DocxPart.Footer, partIndex: 2), "Footer mục 1 (trang chẵn) · đoạn 1"),
        (Docx(DocxPart.Footer, partIndex: 0, cell: new DocxTableCell(0, 0, 1)), "Footer mục 1 · Bảng 1 · dòng 1, cột 2"),
        (Docx(DocxPart.Footnote, partIndex: 2), "Chú thích cuối trang 2 · đoạn 1"),
        (Docx(DocxPart.Endnote, partIndex: 1), "Chú thích cuối tài liệu 1 · đoạn 1"),
        (Docx(DocxPart.Comment, partIndex: 2), "Comment 3 · đoạn 1"),
        (Docx(DocxPart.Glossary, paragraph: 4), "Khối dựng sẵn (glossary) · đoạn 5"),
        (Docx(DocxPart.Chart, partIndex: 0, paragraph: 2), "Biểu đồ 1 · đoạn 3"),
        (Docx(DocxPart.SmartArt, partIndex: 1), "SmartArt 2 · đoạn 1"),
        (Docx(DocxPart.CustomXml, partIndex: 0, paragraph: 7), "Custom XML 1"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.DeletedText), "Thân văn bản · đoạn 1 · chữ bị xóa"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.FieldCode), "Thân văn bản · đoạn 1 · mã trường"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.HyperlinkTarget), "Thân văn bản · đoạn 1 · địa chỉ liên kết"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.HyperlinkTooltip), "Thân văn bản · đoạn 1 · chú thích liên kết"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.AltDescription), "Thân văn bản · đoạn 1 · mô tả hình"),
        (Docx(DocxPart.Body, paragraph: 0, content: DocxContent.AltTitle), "Thân văn bản · đoạn 1 · tiêu đề hình"),
    ];

    public static TheoryData<XlsxLocation, string> XlsxCases => Rows(_xlsx);

    public static TheoryData<DocxLocation, string> DocxCases => Rows(_docx);

    [Theory]
    [MemberData(nameof(XlsxCases))]
    public void Format_Workbook_GivesTheSheetAndThePlace(XlsxLocation location, string expected) =>
        Assert.Equal(expected, LocationFormatter.Format(location));

    [Theory]
    [MemberData(nameof(DocxCases))]
    public void Format_Document_GivesTheStoryAndTheParagraph(DocxLocation location, string expected) =>
        Assert.Equal(expected, LocationFormatter.Format(location));

    private static TheoryData<T, string> Rows<T>((T Location, string Text)[] cases)
    {
        var data = new TheoryData<T, string>();
        foreach ((T location, string text) in cases)
        {
            data.Add(location, text);
        }

        return data;
    }

    [Fact]
    public void Format_Text_GivesTheLineNumberFromOne() =>
        Assert.Equal("Dòng 8", LocationFormatter.Format(new TextLocation("text", 7)));

    [Fact]
    public void Format_EveryXlsxPartHasACase()
    {
        // A new part must get its own text; this fails when the enum grows without a case above.
        XlsxPart[] covered = [.. _xlsx.Select(row => row.Location.Part).Distinct()];

        Assert.Equal(Enum.GetValues<XlsxPart>().Order(), covered.Order());
    }

    [Fact]
    public void Format_EveryDocxPartHasACase()
    {
        DocxPart[] covered = [.. _docx.Select(row => row.Location.Part).Distinct()];

        Assert.Equal(Enum.GetValues<DocxPart>().Order(), covered.Order());
    }

    [Fact]
    public void Format_EveryDocxContentHasACase()
    {
        DocxContent[] covered = [.. _docx.Select(row => row.Location.Content).Distinct()];

        Assert.Equal(Enum.GetValues<DocxContent>().Order(), covered.Order());
    }

    [Theory]
    [InlineData(DocxPart.Body, 0, "Thân văn bản")]
    [InlineData(DocxPart.Header, 3, "Header mục 2")]
    [InlineData(DocxPart.Footer, 1, "Footer mục 1 (trang đầu)")]
    [InlineData(DocxPart.Footnote, 5, "Chú thích cuối trang")]
    [InlineData(DocxPart.Endnote, 5, "Chú thích cuối tài liệu")]
    [InlineData(DocxPart.Comment, 5, "Comment")]
    [InlineData(DocxPart.Glossary, 0, "Khối dựng sẵn (glossary)")]
    [InlineData(DocxPart.Chart, 2, "Biểu đồ")]
    [InlineData(DocxPart.SmartArt, 2, "SmartArt")]
    [InlineData(DocxPart.CustomXml, 2, "Custom XML")]
    public void Place_Document_GivesThePartWithoutItsNumber(DocxPart part, int partIndex, string expected) =>
        Assert.Equal(expected, LocationFormatter.Place(Docx(part, partIndex)));

    [Fact]
    public void Place_Workbook_IsTheSheetName() =>
        Assert.Equal("KH_HaNoi", LocationFormatter.Place(Xlsx(XlsxPart.Formula, "A1")));

    [Fact]
    public void Place_Text_IsPlainText() =>
        Assert.Equal("Văn bản", LocationFormatter.Place(new TextLocation("text", 0)));
}
