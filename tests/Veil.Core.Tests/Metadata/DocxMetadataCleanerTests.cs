using System.Text.RegularExpressions;
using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Tests.Documents.Docx;
using Xunit;
using static Veil.Core.Tests.Metadata.MetadataDocxFixture;

namespace Veil.Core.Tests.Metadata;

/// <summary>What the metadata cleaner removes from a Word document, option by option.</summary>
public sealed partial class DocxMetadataCleanerTests : DocxApplyTestBase
{
    private static readonly XNamespace _w15 = "http://schemas.microsoft.com/office/word/2012/wordml";

    private static MetadataOptions Only(bool enabled = true, bool authors = false, bool companyManager = false, bool comments = false, bool customProperties = false) =>
        new(enabled, authors, companyManager, comments, customProperties);

    [GeneratedRegex("rsid", RegexOptions.None)]
    private static partial Regex RsidName();

    private string CreateSource() => Create(PathOf("source.docx"));

    private async Task<(string Path, MetadataReport Report)> CleanCopyAsync(string source, MetadataOptions options, string name = "clean.docx")
    {
        string path = PathOf(name);
        File.Copy(source, path, overwrite: true);
        MetadataReport report;
        await using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, options, Token);
            Assert.Equal(0, stream.Position);
        }

        return (path, report);
    }

    private static string[] AttributeValues(string xml, XName element, XName attribute) =>
        [.. XDocument.Parse(xml).Descendants(element).Select(node => (string?)node.Attribute(attribute) ?? string.Empty)];

    [Fact]
    public async Task CleanAsync_DefaultOptions_RemovesTheHiddenInformationAndCountsItAsync()
    {
        string source = CreateSource();
        string before = AllText(source);
        Assert.All([.. People, .. Paths, .. OtherSecrets], secret => Assert.Contains(secret, before, StringComparison.Ordinal));

        (string path, MetadataReport report) = await CleanCopyAsync(source, MetadataOptions.Default);

        string after = AllText(path);
        Assert.All([.. People, .. Paths, .. OtherSecrets, "Comment text"], secret => Assert.DoesNotContain(secret, after, StringComparison.Ordinal));
        Assert.Contains(KeptText, after, StringComparison.Ordinal);

        // The custom properties are an option that is off by default: they stay.
        Assert.Contains(CustomValue, after, StringComparison.Ordinal);
        Assert.Contains(DocVarValue, after, StringComparison.Ordinal);

        CoreValues core = ReadCore(path);
        Assert.Equal(new CoreValues(null, null, null, null, null, null, null, null, null, "vi-VN", null, null, null, null), core);

        Assert.Equal(2, report.Count(MetadataCategory.Authors));
        Assert.Equal(2, report.Count(MetadataCategory.CompanyManager));
        Assert.Equal(3 + 4, report.Count(MetadataCategory.Comments));
        Assert.Equal(0, report.Count(MetadataCategory.CustomProperties));
        Assert.Equal(0, report.Count(MetadataCategory.HiddenSheets));
        Assert.Equal(1, report.Count(MetadataCategory.Thumbnail));
        Assert.Equal(0, report.Count(MetadataCategory.RevisionLog));
        Assert.Equal(7, report.Count(MetadataCategory.DocumentInfo));
        Assert.Equal(4, report.Count(MetadataCategory.Paths));

        // Four dates and the revision number, the editing time, and the revision ids of five parts (body, header, footnotes, styles, settings).
        Assert.Equal(4 + 1 + 5, report.Count(MetadataCategory.DatesAndHistory));
        Assert.Equal(report.Removed.Values.Sum(), report.Total);
    }

    [Fact]
    public async Task CleanAsync_MasterSwitchOff_RemovesOnlyThePreviewPictureAsync()
    {
        string source = CreateSource();
        string before = AllText(source);

        (string path, MetadataReport report) = await CleanCopyAsync(source, new MetadataOptions(Enabled: false));

        Assert.Equal(1, report.Total);
        Assert.Equal(1, report.Count(MetadataCategory.Thumbnail));
        string after = AllText(path);
        Assert.DoesNotContain(ThumbnailMarker, after, StringComparison.Ordinal);
        Assert.All([.. People, .. Paths, .. OtherSecrets.Where(secret => secret != ThumbnailMarker), CustomValue, DocVarValue], secret => Assert.Contains(secret, before, StringComparison.Ordinal));
        Assert.All([.. People, .. Paths, .. OtherSecrets.Where(secret => secret != ThumbnailMarker), CustomValue, DocVarValue], secret => Assert.Contains(secret, after, StringComparison.Ordinal));
        Assert.Equal(["docProps/thumbnail.jpg"], EntryNames(source).Except(EntryNames(path)));
        Assert.Equal(ReadCore(source), ReadCore(path));
        Assert.Contains("w:rsidR", PackageText(path)["word/document.xml"], StringComparison.Ordinal);
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_AuthorsWithCommentsKept_ReplacesTheNamesWithNumberedAliasesAsync()
    {
        (string path, MetadataReport report) = await CleanCopyAsync(CreateSource(), Only(authors: true));

        var parts = PackageText(path);
        // The same person (the spelling differs) is one author; the numbers follow the first appearance: comments, then people.
        Assert.Equal(["Tác giả 1", "Tác giả 2", "Tác giả 1"], AttributeValues(parts["word/comments.xml"], W + "comment", W + "author"));
        Assert.Equal(["TG1", "TG2", "TG1"], AttributeValues(parts["word/comments.xml"], W + "comment", W + "initials"));
        Assert.Equal(["Tác giả 1", "Tác giả 3"], AttributeValues(parts["word/people.xml"], _w15 + "person", _w15 + "author"));
        Assert.Empty(XDocument.Parse(parts["word/people.xml"]).Descendants(_w15 + "presenceInfo"));
        string after = AllText(path);
        Assert.All(new[] { AuthorAn, AuthorBinh, AuthorCuong, "NVA", "TTB", "an@example.com" }, name => Assert.DoesNotContain(name, after, StringComparison.Ordinal));
        Assert.Contains("Comment text 0", after, StringComparison.Ordinal);

        CoreValues core = ReadCore(path);
        Assert.Null(core.Creator);
        Assert.Null(core.LastModifiedBy);

        // Two core names, three comments and two people.
        Assert.Equal(2 + 3 + 2, report.Count(MetadataCategory.Authors));
        Assert.Equal(0, report.Count(MetadataCategory.Comments));
    }

    [Fact]
    public async Task CleanAsync_AuthorsOffAndCommentsKept_LeavesTheNamesButRemovesTheDatesAsync()
    {
        string source = CreateSource();

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only());

        var parts = PackageText(path);
        Assert.Equal([AuthorAn, AuthorBinh, AuthorAnShouting], AttributeValues(parts["word/comments.xml"], W + "comment", W + "author"));
        Assert.Equal([AuthorAn, AuthorCuong], AttributeValues(parts["word/people.xml"], _w15 + "person", _w15 + "author"));
        Assert.Contains("an@example.com", parts["word/people.xml"], StringComparison.Ordinal);
        Assert.DoesNotContain(AttributeValues(parts["word/comments.xml"], W + "comment", W + "date"), value => value.Length > 0);
        Assert.DoesNotContain("dateUtc", parts["word/commentsExtensible.xml"], StringComparison.Ordinal);
        Assert.Equal(AuthorAn, ReadCore(path).Creator);
        Assert.Equal(0, report.Count(MetadataCategory.Authors));
        Assert.Equal(0, report.Count(MetadataCategory.Comments));
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_Comments_RemovesTheCommentPartsAndEveryAnchorAsync()
    {
        string source = CreateSource();
        Assert.Contains("word/comments.xml", EntryNames(source));

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only(comments: true));

        List<string> entries = EntryNames(path);
        Assert.DoesNotContain(entries, name => name.Contains("comments", StringComparison.OrdinalIgnoreCase) || name.Contains("people", StringComparison.OrdinalIgnoreCase));
        var parts = PackageText(path);
        Assert.All(parts, part =>
        {
            Assert.DoesNotContain("commentRange", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("commentReference", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("relationships/comments", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("/people", part.Value, StringComparison.Ordinal);
        });

        // The text stays, the run that held only the reference is gone, the run that also held text stays without it.
        string body = parts["word/document.xml"];
        Assert.Contains(KeptText, body, StringComparison.Ordinal);
        Assert.Contains("Mixed run", body, StringComparison.Ordinal);
        Assert.DoesNotContain("CommentReference", body, StringComparison.Ordinal);
        Assert.Contains("Footnote text", parts["word/footnotes.xml"], StringComparison.Ordinal);
        Assert.Contains("Header text", parts["word/header1.xml"], StringComparison.Ordinal);
        Assert.Equal(3 + 4, report.Count(MetadataCategory.Comments));
        Assert.Equal(0, report.Count(MetadataCategory.Authors));
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_CommentsKept_LeavesTheAnchorsAndTheCommentPartsAsync()
    {
        (string path, _) = await CleanCopyAsync(CreateSource(), Only());

        var parts = PackageText(path);
        Assert.Contains("commentRangeStart", parts["word/document.xml"], StringComparison.Ordinal);
        Assert.Contains("commentReference", parts["word/document.xml"], StringComparison.Ordinal);
        Assert.Contains("commentRangeEnd", parts["word/header1.xml"], StringComparison.Ordinal);
        Assert.Contains("word/comments.xml", EntryNames(path));
        Assert.Contains("word/commentsExtended.xml", EntryNames(path));
    }

    [Fact]
    public async Task CleanAsync_CompanyManager_IsRemovedOnlyWhenAskedAsync()
    {
        string source = CreateSource();

        (string off, MetadataReport offReport) = await CleanCopyAsync(source, Only(), "off.docx");
        (string on, MetadataReport onReport) = await CleanCopyAsync(source, Only(companyManager: true), "on.docx");

        Assert.Contains(Company, PackageText(off)["docProps/app.xml"], StringComparison.Ordinal);
        Assert.Contains(Manager, PackageText(off)["docProps/app.xml"], StringComparison.Ordinal);
        Assert.Equal(0, offReport.Count(MetadataCategory.CompanyManager));
        string app = PackageText(on)["docProps/app.xml"];
        Assert.DoesNotContain(Company, app, StringComparison.Ordinal);
        Assert.DoesNotContain(Manager, app, StringComparison.Ordinal);
        Assert.Equal(2, onReport.Count(MetadataCategory.CompanyManager));

        // The rest of the extended properties is not hidden information.
        Assert.Contains("Microsoft Office Word", app, StringComparison.Ordinal);
        Assert.Contains(">1</", app, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CleanAsync_CustomProperties_AreRemovedOnlyWhenAskedAsync()
    {
        string source = CreateSource();

        (string off, MetadataReport offReport) = await CleanCopyAsync(source, Only(), "off.docx");
        (string on, MetadataReport onReport) = await CleanCopyAsync(source, Only(customProperties: true), "on.docx");

        Assert.Contains("docProps/custom.xml", EntryNames(off));
        Assert.Contains(DocVarValue, PackageText(off)["word/settings.xml"], StringComparison.Ordinal);
        Assert.Equal(0, offReport.Count(MetadataCategory.CustomProperties));
        Assert.DoesNotContain("docProps/custom.xml", EntryNames(on));
        Assert.DoesNotContain("custom-properties", PackageText(on)["[Content_Types].xml"], StringComparison.Ordinal);
        string settings = PackageText(on)["word/settings.xml"];
        Assert.DoesNotContain("docVar", settings, StringComparison.Ordinal);
        Assert.Contains("<w:compat", settings, StringComparison.Ordinal);

        // One file-level property part and two document variables.
        Assert.Equal(1 + 2, onReport.Count(MetadataCategory.CustomProperties));
        AssertNoNewValidationErrors(source, on);
    }

    [Fact]
    public async Task CleanAsync_MasterOn_RemovesPathsPrinterSettingsAndTemplateWithTheirRelationshipsAsync()
    {
        string source = CreateSource();
        Assert.Contains(EntryNames(source), name => name.Contains("printerSettings", StringComparison.Ordinal));

        (string path, _) = await CleanCopyAsync(source, Only());

        Assert.DoesNotContain(EntryNames(path), name => name.Contains("printerSettings", StringComparison.Ordinal));
        var parts = PackageText(path);
        // The content types file keeps the default type of the .bin extension, which holds no value.
        Assert.All(parts.Where(part => part.Key != "[Content_Types].xml"), part =>
        {
            Assert.DoesNotContain("printerSettings", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("attachedTemplate", part.Value, StringComparison.Ordinal);
        });
        Assert.Contains("<w:pgSz", parts["word/document.xml"], StringComparison.Ordinal);
        Assert.Contains("<w:zoom", parts["word/settings.xml"], StringComparison.Ordinal);
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_MasterOn_RemovesEveryRevisionIdAsync()
    {
        string source = CreateSource();
        Assert.Matches("rsid", AllText(source));

        (string path, _) = await CleanCopyAsync(source, Only());

        Assert.All(PackageText(path).Where(part => part.Key.StartsWith("word/", StringComparison.Ordinal)), part => Assert.False(RsidName().IsMatch(part.Value), part.Key));
        Assert.Contains("Header text", PackageText(path)["word/header1.xml"], StringComparison.Ordinal);
        Assert.Contains("<w:name w:val=\"Normal\"", PackageText(path)["word/styles.xml"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task CleanAsync_KeepsTheTextAndStructureOfTheDocumentAsync()
    {
        string source = CreateSource();
        string[] expected = Texts(Of(await ExtractAsync(DocumentSource.FromFile(source)), DocxPart.Body));

        (string path, _) = await CleanCopyAsync(source, MetadataOptions.Default with { Comments = true, CustomProperties = true });

        Assert.Equal(expected, Texts(Of(await ExtractAsync(DocumentSource.FromFile(path)), DocxPart.Body)));
        Assert.Equal(["Header text"], Texts(Of(await ExtractAsync(DocumentSource.FromFile(path)), DocxPart.Header)));
        Assert.Contains("xml:space=\"preserve\"", PackageText(path)["word/document.xml"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, false, false, false)]
    public async Task CleanAsync_AnyCombinationOfOptions_LeavesAPackageThatOpensWithoutNewErrorsAsync(bool authors, bool comments, bool customProperties, bool companyManager)
    {
        string source = CreateSource();

        (string path, _) = await CleanCopyAsync(source, new MetadataOptions(true, authors, companyManager, comments, customProperties));

        AssertNoNewValidationErrors(source, path);
        Assert.NotEmpty(await ExtractAsync(DocumentSource.FromFile(path)));
    }

    [Fact]
    public async Task CleanAsync_SecondRun_FindsNothingMoreToRemoveAsync()
    {
        string source = CreateSource();
        (string first, _) = await CleanCopyAsync(source, MetadataOptions.Default, "first.docx");

        (_, MetadataReport report) = await CleanCopyAsync(first, MetadataOptions.Default, "second.docx");

        Assert.Equal(0, report.Total);
    }

    [Fact]
    public async Task CleanAsync_BigDocument_IsRewrittenThroughATemporaryFileAsync()
    {
        // About 10 MB of body: more than the part that is buffered in memory.
        var builder = new DocxTestFileBuilder();
        string paragraph = "<w:p w:rsidR=\"00AA1111\"><w:commentRangeStart w:id=\"0\"/><w:r w:rsidRPr=\"00BB2222\"><w:t>Dòng văn bản số một khá dài để lấp đầy phần thân của tài liệu</w:t></w:r><w:commentRangeEnd w:id=\"0\"/>" + CommentReferenceRun(0) + "</w:p>";
        builder.Add([.. Enumerable.Repeat(paragraph, 30_000)]);
        string source = builder.Save(PathOf("big.docx"));

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only(comments: true));

        string body = PackageText(path)["word/document.xml"];
        Assert.DoesNotContain("commentRange", body, StringComparison.Ordinal);
        Assert.DoesNotContain("rsid", body, StringComparison.Ordinal);
        Assert.Equal(30_000, Regex.Count(body, "<w:p>"));
        Assert.Equal(30_000, Regex.Count(body, "Dòng văn bản số một"));
        Assert.Equal(1, report.Count(MetadataCategory.DatesAndHistory));
        using var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(path, false);
        Assert.NotNull(document.MainDocumentPart);
    }

    [Fact]
    public async Task CleanAsync_DocumentWithoutAnyHiddenInformation_ChangesNothingAsync()
    {
        string source = SaveBody(DocxTestFileBuilder.ParaText("Nothing hidden here")).FilePath!;

        (string path, MetadataReport report) = await CleanCopyAsync(source, MetadataOptions.Default);

        Assert.Equal(0, report.Total);
        Assert.Equal(["Nothing hidden here"], BodyTexts(await ExtractAsync(DocumentSource.FromFile(path))));
    }
}
