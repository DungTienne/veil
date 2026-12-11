#pragma warning disable OOXML0001 // The core properties API of the SDK is marked experimental; tests set and read them through it.

using System.Text;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Tests.Documents.Docx;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Metadata;

/// <summary>
/// A document full of hidden information (all of it fake): core, extended and custom properties, a preview picture, a
/// printer settings part, an attached template, comments with their anchors, the people list, document variables and revision ids.
/// </summary>
internal static class MetadataDocxFixture
{
    public const string AuthorAn = "Nguyễn Văn An";
    public const string AuthorAnShouting = "NGUYEN  VAN AN";
    public const string AuthorBinh = "Trần Thị Bình";
    public const string AuthorCuong = "Lê Văn Cường";
    public const string Company = "Công ty Thử Nghiệm ABC";
    public const string Manager = "Phạm Quản Lý";
    public const string Title = "Hợp đồng nội bộ";
    public const string Subject = "Chủ đề kín";
    public const string Keywords = "từ-khóa-kín";
    public const string Description = "Mô tả kín của file";
    public const string Category = "Phân loại kín";
    public const string ContentStatus = "Trạng-thái-kín";
    public const string Identifier = "ID-KIN-0001";
    public const string Template = @"C:\Users\anguyen\AppData\Templates\Secret.dotm";
    public const string HyperlinkBase = @"C:\Users\anguyen\Documents\Base\";
    public const string AttachedTemplate = "file:///C:/Users/anguyen/Templates/Letter.dotm";
    public const string PrinterName = "PRINTER-XYZ-ROOM12";
    public const string CustomValue = "CUSTOM-VALUE-SECRET";
    public const string DocVarValue = "DOCVAR-VALUE-SECRET";
    public const string ThumbnailMarker = "THUMBNAIL-OF-PAGE-ONE";
    public const string KeptText = "Giữ nguyên nội dung";

    /// <summary>Every value that must be gone when everything is removed (the authors are checked on their own).</summary>
    public static readonly string[] Paths =
    [
        @"C:\Users\anguyen", "anguyen", PrinterName, "Letter.dotm", Template, HyperlinkBase,
    ];

    /// <summary>The names of the people.</summary>
    public static readonly string[] People = [AuthorAn, AuthorBinh, AuthorCuong, "NVA", "TTB", "an@example.com"];

    /// <summary>Everything that is hidden information, in text.</summary>
    public static readonly string[] OtherSecrets =
    [
        Company, Manager, Title, Subject, Keywords, Description, Category, ContentStatus, Identifier, ThumbnailMarker,
    ];

    /// <summary>Writes the fixture to a file.</summary>
    /// <param name="path">Where to write.</param>
    /// <param name="sensitiveBody">Extra paragraphs for the body (for the end-to-end test), or none.</param>
    public static string Create(string path, params string[] sensitiveBody)
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header("<w:p w:rsidR=\"00AA1111\">" + CommentRange("start", 0) + RsidRun("Header text") + CommentRange("end", 0) + "</w:p>");
        builder.Add(
            "<w:p w:rsidR=\"00AA1111\" w:rsidRDefault=\"00AA1111\">" + CommentRange("start", 0) + RsidRun(KeptText) + CommentRange("end", 0) + CommentReferenceRun(0) + "</w:p>",
            "<w:p w:rsidR=\"00AA1111\">" + CommentRange("start", 1) + RsidRun("Second ") + RsidRun("paragraph") + CommentRange("end", 1) + CommentReferenceRun(1) + "</w:p>",
            // A run that keeps its text next to the reference must stay.
            "<w:p w:rsidR=\"00AA1111\"><w:r><w:t>Mixed run</w:t><w:commentReference w:id=\"2\"/></w:r></w:p>",
            // The anchors can also sit between the blocks.
            CommentRange("start", 2),
            ParaText("Plain paragraph"),
            CommentRange("end", 2),
            builder.SectionBreak(header));
        builder.Add([.. sensitiveBody]);
        builder.AddFootnote(1, "<w:p w:rsidR=\"00AA1111\">" + CommentRange("start", 1) + RsidRun("Footnote text") + CommentRange("end", 1) + CommentReferenceRun(1) + "</w:p>");
        builder.Save(path);
        Decorate(path);
        return path;
    }

    /// <summary>A run that carries a revision id.</summary>
    public static string RsidRun(string text) =>
        $"<w:r w:rsidRPr=\"00BB2222\"><w:t xml:space=\"preserve\">{Escape(text)}</w:t></w:r>";

    /// <summary>A range marker of a comment: <c>start</c> or <c>end</c>.</summary>
    public static string CommentRange(string which, int id) => $"<w:comment{(which == "start" ? "RangeStart" : "RangeEnd")} w:id=\"{id}\"/>";

    /// <summary>The run that holds only the reference of a comment, as Word writes it.</summary>
    public static string CommentReferenceRun(int id) =>
        $"<w:r><w:rPr><w:rStyle w:val=\"CommentReference\"/></w:rPr><w:commentReference w:id=\"{id}\"/></w:r>";

    /// <summary>Reads the core properties of a package.</summary>
    /// <param name="path">The package.</param>
    public static CoreValues ReadCore(string path)
    {
        using var document = WordprocessingDocument.Open(path, false);
        var properties = document.PackageProperties;
        return new CoreValues(
            properties.Creator, properties.LastModifiedBy, properties.Title, properties.Subject, properties.Keywords,
            properties.Description, properties.Category, properties.ContentStatus, properties.Identifier, properties.Language,
            properties.Created, properties.Modified, properties.LastPrinted, properties.Revision);
    }

    /// <summary>The core properties that the tests look at.</summary>
    internal sealed record CoreValues(
        string? Creator, string? LastModifiedBy, string? Title, string? Subject, string? Keywords, string? Description,
        string? Category, string? ContentStatus, string? Identifier, string? Language,
        DateTime? Created, DateTime? Modified, DateTime? LastPrinted, string? Revision);

    private static void Decorate(string path)
    {
        using var document = WordprocessingDocument.Open(path, true);
        MainDocumentPart main = document.MainDocumentPart!;

        document.PackageProperties.Creator = AuthorAn;
        document.PackageProperties.LastModifiedBy = AuthorCuong;
        document.PackageProperties.Title = Title;
        document.PackageProperties.Subject = Subject;
        document.PackageProperties.Keywords = Keywords;
        document.PackageProperties.Description = Description;
        document.PackageProperties.Category = Category;
        document.PackageProperties.ContentStatus = ContentStatus;
        document.PackageProperties.Identifier = Identifier;
        document.PackageProperties.Language = "vi-VN";
        document.PackageProperties.Created = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        document.PackageProperties.Modified = new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        document.PackageProperties.LastPrinted = new DateTime(2024, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        document.PackageProperties.Revision = "7";

        Feed(document.AddExtendedFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">"
            + $"<Template>{Template}</Template><TotalTime>42</TotalTime><Pages>1</Pages><Application>Microsoft Office Word</Application>"
            + $"<Manager>{Manager}</Manager><Company>{Company}</Company><HyperlinkBase>{HyperlinkBase}</HyperlinkBase><AppVersion>16.0000</AppVersion></Properties>");
        Feed(document.AddCustomFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + $"<property fmtid=\"{{D5CDD505-2E9C-101B-9397-08002B2CF9AE}}\" pid=\"2\" name=\"ProjectCode\"><vt:lpwstr>{CustomValue}</vt:lpwstr></property></Properties>");
        FeedBytes(document.AddThumbnailPart(ThumbnailPartType.Jpeg), Encoding.UTF8.GetBytes(ThumbnailMarker));

        var settings = main.AddNewPart<DocumentSettingsPart>();
        string templateId = settings.AddExternalRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/attachedTemplate", new Uri(AttachedTemplate)).Id;
        Feed(settings,
            $"<w:settings {Namespaces}><w:zoom w:percent=\"100\"/><w:attachedTemplate r:id=\"{templateId}\"/><w:compat/>"
            + $"<w:docVars><w:docVar w:name=\"DocVarName\" w:val=\"{DocVarValue}\"/><w:docVar w:name=\"Other\" w:val=\"x\"/></w:docVars>"
            + "<w:rsids><w:rsidRoot w:val=\"00AB1234\"/><w:rsid w:val=\"00AB1234\"/><w:rsid w:val=\"00CD5678\"/></w:rsids></w:settings>");
        Feed(main.AddNewPart<StyleDefinitionsPart>(),
            $"<w:styles {Namespaces}><w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:rsid w:val=\"00AB1234\"/></w:style></w:styles>");

        WordprocessingPrinterSettingsPart printer = main.AddNewPart<WordprocessingPrinterSettingsPart>();
        FeedBytes(printer, Encoding.UTF8.GetBytes(PrinterName));
        string printerId = main.GetIdOfPart(printer);

        const string W15 = "http://schemas.microsoft.com/office/word/2012/wordml";
        Feed(main.AddNewPart<WordprocessingCommentsPart>(),
            $"<w:comments {Namespaces}>"
            + Comment(0, AuthorAn, "NVA", "00CC0001")
            + Comment(1, AuthorBinh, "TTB", "00CC0002")
            + Comment(2, AuthorAnShouting, "nva", "00CC0003")
            + "</w:comments>");
        Feed(main.AddNewPart<WordprocessingPeoplePart>(),
            $"<w15:people xmlns:w15=\"{W15}\">"
            + $"<w15:person w15:author=\"{AuthorAn}\"><w15:presenceInfo w15:providerId=\"Windows Live\" w15:userId=\"an@example.com\"/></w15:person>"
            + $"<w15:person w15:author=\"{AuthorCuong}\"><w15:presenceInfo w15:providerId=\"AD\" w15:userId=\"S-1-5-21-1\"/></w15:person>"
            + "</w15:people>");
        Feed(main.AddNewPart<WordprocessingCommentsExPart>(),
            $"<w15:commentsEx xmlns:w15=\"{W15}\"><w15:commentEx w15:paraId=\"1A2B3C4D\" w15:done=\"0\"/></w15:commentsEx>");
        Feed(main.AddNewPart<WordprocessingCommentsIdsPart>(),
            "<w16cid:commentsIds xmlns:w16cid=\"http://schemas.microsoft.com/office/word/2016/wordml/cid\"><w16cid:commentId w16cid:paraId=\"1A2B3C4D\" w16cid:durableId=\"11223344\"/></w16cid:commentsIds>");
        Feed(main.AddNewPart<WordCommentsExtensiblePart>(),
            "<w16cex:commentsExtensible xmlns:w16cex=\"http://schemas.microsoft.com/office/word/2018/wordml/cex\"><w16cex:commentExtensible w16cex:durableId=\"11223344\" w16cex:dateUtc=\"2024-01-02T03:04:05Z\"/></w16cex:commentsExtensible>");

        // The printer settings are referenced by the sections (the last child of w:sectPr).
        string documentXml = ReadText(main);
        FeedBytes(main, new UTF8Encoding(false).GetBytes(documentXml.Replace("</w:sectPr>", $"<w:printerSettings r:id=\"{printerId}\"/></w:sectPr>", StringComparison.Ordinal)));
    }

    private static string Comment(int id, string author, string initials, string rsid) =>
        $"<w:comment w:id=\"{id}\" w:author=\"{author}\" w:date=\"2024-03-0{id + 1}T10:00:00Z\" w:initials=\"{initials}\">"
        + $"<w:p w:rsidR=\"{rsid}\"><w:pPr><w:pStyle w:val=\"CommentText\"/></w:pPr><w:r><w:rPr><w:rStyle w:val=\"CommentReference\"/></w:rPr><w:annotationRef/></w:r><w:r><w:t>Comment text {id}</w:t></w:r></w:p></w:comment>";

    private static string ReadText(OpenXmlPart part)
    {
        using var reader = new StreamReader(part.GetStream(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void Feed(OpenXmlPart part, string xml) =>
        FeedBytes(part, new UTF8Encoding(false).GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>{xml}"));

    private static void FeedBytes(OpenXmlPart part, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        part.FeedData(stream);
    }
}
