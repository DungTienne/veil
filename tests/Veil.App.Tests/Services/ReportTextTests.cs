using Veil.App.Services;
using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class ReportTextTests
{
    private readonly ReportText _text = new();

    public static TheoryData<ReportLabel> Labels => [.. Enum.GetValues<ReportLabel>()];

    public static TheoryData<FindingKind> Kinds => [.. Enum.GetValues<FindingKind>()];

    public static TheoryData<RedactionMethod> Methods => [.. Enum.GetValues<RedactionMethod>()];

    public static TheoryData<DocumentType> FileTypes => [.. Enum.GetValues<DocumentType>()];

    public static TheoryData<FileExportStatus> Statuses => [.. Enum.GetValues<FileExportStatus>()];

    public static TheoryData<FileErrorCode> Errors => [.. Enum.GetValues<FileErrorCode>()];

    public static TheoryData<VerificationStatus> Verifications => [.. Enum.GetValues<VerificationStatus>()];

    public static TheoryData<MetadataCategory> Categories => [.. Enum.GetValues<MetadataCategory>()];

    public static TheoryData<CustomRuleError> RuleErrors => [.. Enum.GetValues<CustomRuleError>()];

    public static TheoryData<ReportWarningKind> WarningKinds => [.. Enum.GetValues<ReportWarningKind>()];

    public static TheoryData<XlsxPart> XlsxParts => [.. Enum.GetValues<XlsxPart>()];

    public static TheoryData<DocxPart> DocxParts => [.. Enum.GetValues<DocxPart>()];

    public static TheoryData<DocxContent> DocxContents => [.. Enum.GetValues<DocxContent>()];

    private static XlsxLocation Xlsx(string sheet, XlsxPart part = XlsxPart.Cell, string? cell = "B2", int index = 0) =>
        new("doc", 0, sheet, part, cell, index);

    private static DocxLocation Docx(DocxPart part = DocxPart.Body, int partIndex = 0, int paragraph = 0, DocxContent content = DocxContent.Paragraph, DocxTableCell? cell = null, bool inTextBox = false) =>
        new("doc", part, partIndex, paragraph, content, 0, cell, inTextBox);

    // ---- every value has a text ----

    [Theory]
    [MemberData(nameof(Labels))]
    public void Label_EveryValue_HasAText(ReportLabel label) => Assert.False(string.IsNullOrWhiteSpace(_text.Label(label)));

    [Fact]
    public void Label_SheetNames_FitExcelAndDiffer()
    {
        string[] names = [_text.Label(ReportLabel.SummarySheet), _text.Label(ReportLabel.FilesSheet), _text.Label(ReportLabel.LocationsSheet)];

        Assert.Equal(["Tóm tắt", "Từng file", "Vị trí"], names);
        Assert.All(names, name => Assert.InRange(name.Length, 1, 31));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Kind_EveryValue_HasAText(FindingKind kind) => Assert.False(string.IsNullOrWhiteSpace(_text.Kind(kind)));

    [Theory]
    [MemberData(nameof(Methods))]
    public void Method_EveryValue_HasAText(RedactionMethod method) => Assert.False(string.IsNullOrWhiteSpace(_text.Method(method)));

    [Theory]
    [MemberData(nameof(FileTypes))]
    public void FileType_EveryValue_HasAText(DocumentType type) => Assert.False(string.IsNullOrWhiteSpace(_text.FileType(type)));

    [Theory]
    [MemberData(nameof(Statuses))]
    public void FileStatus_EveryValue_HasAText(FileExportStatus status) => Assert.False(string.IsNullOrWhiteSpace(_text.FileStatus(status)));

    [Theory]
    [MemberData(nameof(Errors))]
    public void FileError_EveryValue_HasAText(FileErrorCode code) => Assert.False(string.IsNullOrWhiteSpace(_text.FileError(code)));

    [Theory]
    [MemberData(nameof(Verifications))]
    public void VerificationState_EveryValue_HasAText(VerificationStatus status) => Assert.False(string.IsNullOrWhiteSpace(_text.VerificationState(status)));

    [Theory]
    [MemberData(nameof(Categories))]
    public void MetadataGroup_EveryValue_HasAText(MetadataCategory category) => Assert.False(string.IsNullOrWhiteSpace(_text.MetadataGroup(category)));

    [Theory]
    [MemberData(nameof(RuleErrors))]
    public void RuleError_EveryValue_HasAText(CustomRuleError reason) => Assert.False(string.IsNullOrWhiteSpace(_text.RuleError(reason)));

    [Theory]
    [MemberData(nameof(WarningKinds))]
    public void FormatWarning_EveryKind_HasASentence(ReportWarningKind kind) =>
        Assert.False(string.IsNullOrWhiteSpace(_text.FormatWarning(new ReportWarning(kind, "x", 2, CustomRuleError.NoValues))));

    [Theory]
    [MemberData(nameof(XlsxParts))]
    public void FormatLocation_EveryXlsxPart_HasAText(XlsxPart part)
    {
        string text = _text.FormatLocation(Xlsx("Data", part, part is XlsxPart.Cell or XlsxPart.Note ? "B2" : null));

        Assert.StartsWith("Data", text, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(DocxParts))]
    public void FormatLocation_EveryDocxPart_HasAText(DocxPart part) =>
        Assert.False(string.IsNullOrWhiteSpace(_text.FormatLocation(Docx(part, partIndex: 1, paragraph: 2))));

    [Theory]
    [MemberData(nameof(DocxContents))]
    public void FormatLocation_EveryDocxContent_HasAText(DocxContent content) =>
        Assert.StartsWith("Thân bài · Đoạn 1", _text.FormatLocation(Docx(content: content)), StringComparison.Ordinal);

    // ---- warnings ----

    [Fact]
    public void FormatWarning_InvalidRule_NamesTheRuleAndTheReason()
    {
        string text = _text.FormatWarning(new ReportWarning(ReportWarningKind.InvalidRule, "custom.broken", RuleError: CustomRuleError.InvalidRegex));

        Assert.Contains("custom.broken", text, StringComparison.Ordinal);
        Assert.Contains("biểu thức chính quy không hợp lệ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatWarning_CountedWarning_ShowsTheCount()
    {
        string text = _text.FormatWarning(new ReportWarning(ReportWarningKind.DocxAcceptedRevisions, Count: 7));

        Assert.Contains("7 thay đổi", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatWarning_SheetWithoutHeader_NamesTheSheet()
    {
        string text = _text.FormatWarning(new ReportWarning(ReportWarningKind.SheetWithoutHeader, "Danh sách"));

        Assert.EndsWith("Danh sách.", text, StringComparison.Ordinal);
    }

    // ---- places in a workbook ----

    [Theory]
    [InlineData("Sheet3", "Sheet3!B2")]
    [InlineData("Danh_sách", "Danh_sách!B2")]
    [InlineData("Sheet 1", "'Sheet 1'!B2")]
    [InlineData("Tổng hợp-2024", "'Tổng hợp-2024'!B2")]
    [InlineData("O'Brien", "'O''Brien'!B2")]
    [InlineData("2024", "'2024'!B2")]
    [InlineData("A1", "'A1'!B2")]
    [InlineData("R1C1", "'R1C1'!B2")]
    [InlineData("R", "'R'!B2")]
    [InlineData("Data", "Data!B2")]
    public void FormatLocation_XlsxCell_QuotesTheSheetNameLikeExcel(string sheet, string expected) =>
        Assert.Equal(expected, _text.FormatLocation(Xlsx(sheet)));

    [Fact]
    public void FormatLocation_XlsxCellWithoutAReference_GivesTheSheetName() =>
        Assert.Equal("Data", _text.FormatLocation(Xlsx("Data", cell: null)));

    [Theory]
    [InlineData(0, "Data · Header trang lẻ · bên trái")]
    [InlineData(1, "Data · Header trang lẻ · ở giữa")]
    [InlineData(5, "Data · Footer trang lẻ · bên phải")]
    [InlineData(7, "Data · Header trang chẵn · ở giữa")]
    [InlineData(9, "Data · Footer trang chẵn · bên trái")]
    [InlineData(12, "Data · Header trang đầu · bên trái")]
    [InlineData(17, "Data · Footer trang đầu · bên phải")]
    public void FormatLocation_XlsxHeaderFooter_NamesTheSlotAndTheRegion(int index, string expected) =>
        Assert.Equal(expected, _text.FormatLocation(Xlsx("Data", XlsxPart.HeaderFooter, null, index)));

    [Theory]
    [InlineData(XlsxPart.Note, 0, "Data!C5 · Ghi chú")]
    [InlineData(XlsxPart.ThreadedComment, 1, "Data!C5 · Bình luận 2")]
    [InlineData(XlsxPart.Formula, 1, "Data!C5 · Chuỗi trong công thức 2")]
    [InlineData(XlsxPart.Drawing, 0, "Data!C5 · Hình vẽ hoặc khung văn bản, đoạn 1")]
    [InlineData(XlsxPart.Chart, 2, "Data!C5 · Biểu đồ, đoạn 3")]
    [InlineData(XlsxPart.DataValidation, 0, "Data!C5 · Danh sách nhập liệu 1")]
    [InlineData(XlsxPart.SmartArt, 0, "Data!C5 · SmartArt, đoạn 1")]
    [InlineData(XlsxPart.Hyperlink, 12, "Data!C5 · Đường dẫn liên kết")]
    [InlineData(XlsxPart.Hyperlink, 13, "Data!C5 · Chú thích liên kết")]
    [InlineData(XlsxPart.Hyperlink, 14, "Data!C5 · Chữ hiển thị của liên kết")]
    [InlineData(XlsxPart.AltText, 4, "Data!C5 · Mô tả văn bản thay thế")]
    [InlineData(XlsxPart.AltText, 5, "Data!C5 · Tiêu đề văn bản thay thế")]
    public void FormatLocation_XlsxOtherParts_NameThePart(XlsxPart part, int index, string expected) =>
        Assert.Equal(expected, _text.FormatLocation(Xlsx("Data", part, "C5", index)));

    // ---- places in a document ----

    [Fact]
    public void FormatLocation_DocxBodyParagraph_IsOneBased() =>
        Assert.Equal("Thân bài · Đoạn 15", _text.FormatLocation(Docx(paragraph: 14)));

    [Fact]
    public void FormatLocation_DocxTableCell_NamesTableRowAndColumn() =>
        Assert.Equal(
            "Thân bài · Đoạn 4 · Bảng 2 · dòng 3 · cột 1",
            _text.FormatLocation(Docx(paragraph: 3, cell: new DocxTableCell(1, 2, 0))));

    [Fact]
    public void FormatLocation_DocxTextBox_SaysSo() =>
        Assert.Equal("Thân bài · Đoạn 1 · Khung văn bản", _text.FormatLocation(Docx(inTextBox: true)));

    [Theory]
    [InlineData(DocxPart.Header, 0, "Header 1 (mặc định) · Đoạn 1")]
    [InlineData(DocxPart.Header, 4, "Header 2 (trang đầu) · Đoạn 1")]
    [InlineData(DocxPart.Footer, 2, "Footer 1 (trang chẵn) · Đoạn 1")]
    [InlineData(DocxPart.Footnote, 3, "Chú thích cuối trang 3 · Đoạn 1")]
    [InlineData(DocxPart.Endnote, 2, "Chú thích cuối tài liệu 2 · Đoạn 1")]
    [InlineData(DocxPart.Comment, 1, "Bình luận 2 · Đoạn 1")]
    [InlineData(DocxPart.Glossary, 0, "Thư viện khối dựng sẵn · Đoạn 1")]
    [InlineData(DocxPart.Chart, 0, "Biểu đồ 1 · Đoạn 1")]
    [InlineData(DocxPart.SmartArt, 1, "SmartArt 2 · Đoạn 1")]
    [InlineData(DocxPart.CustomXml, 0, "Dữ liệu XML tùy chỉnh 1 · Nút văn bản 1")]
    public void FormatLocation_DocxStories_NameTheStory(DocxPart part, int partIndex, string expected) =>
        Assert.Equal(expected, _text.FormatLocation(Docx(part, partIndex)));

    [Theory]
    [InlineData(DocxContent.DeletedText, "Thân bài · Đoạn 1 · Chữ đã xóa (theo dõi thay đổi)")]
    [InlineData(DocxContent.FieldCode, "Thân bài · Đoạn 1 · Mã trường")]
    [InlineData(DocxContent.HyperlinkTarget, "Thân bài · Đoạn 1 · Đường dẫn liên kết")]
    [InlineData(DocxContent.HyperlinkTooltip, "Thân bài · Đoạn 1 · Chú thích liên kết")]
    [InlineData(DocxContent.AltDescription, "Thân bài · Đoạn 1 · Mô tả văn bản thay thế")]
    [InlineData(DocxContent.AltTitle, "Thân bài · Đoạn 1 · Tiêu đề văn bản thay thế")]
    public void FormatLocation_DocxContentKinds_AreNamed(DocxContent content, string expected) =>
        Assert.Equal(expected, _text.FormatLocation(Docx(content: content)));

    // ---- plain text and others ----

    [Fact]
    public void FormatLocation_TextLocation_IsALineNumber() =>
        Assert.Equal("Dòng 5", _text.FormatLocation(new TextLocation("text", 4)));

    [Fact]
    public void FormatLocation_UnknownKindOfLocation_GivesAFallback() =>
        Assert.Equal("Không xác định", _text.FormatLocation(new OtherLocation("doc")));

    private sealed record OtherLocation(string DocumentId) : Location(DocumentId);
}
