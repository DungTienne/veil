using System.Xml.Linq;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Tracked changes: the output holds none, deleted text is gone, inserted text is normal text.</summary>
public sealed class DocxHandlerApplyRevisionsTests : DocxApplyTestBase
{
    private static readonly string[] _revisionElements =
    [
        "ins", "del", "delText", "moveFrom", "moveTo", "rPrChange", "pPrChange", "sectPrChange", "tblPrChange", "trPrChange",
        "tcPrChange", "tblGridChange", "cellDel", "cellIns", "moveFromRangeStart", "moveToRangeEnd",
    ];

    private static void AssertNoRevisions(string path)
    {
        foreach ((string name, string xml) in PackageText(path).Where(entry => entry.Key.StartsWith("word/", StringComparison.Ordinal) && entry.Key.EndsWith(".xml", StringComparison.Ordinal)))
        {
            XDocument document = XDocument.Parse(xml);
            Assert.DoesNotContain(document.Descendants(), element => element.Name.Namespace == W && _revisionElements.Contains(element.Name.LocalName));
            Assert.False(string.IsNullOrEmpty(name));
        }
    }

    [Fact]
    public async Task ApplyAsync_InsertedAndDeletedRuns_KeepTheInsertedTextAndDropTheDeletedTextAsync()
    {
        var source = SaveBody(Para(Run("keep "), Inserted(Run("added ")), Deleted("secret removed "), Run("end")));
        var segments = await ExtractAsync(source);
        Assert.Equal("keep added end", Find(segments, DocxPart.Body, "keep").Text);
        Assert.Contains(segments, segment => Location(segment).Content == DocxContent.DeletedText && segment.Text == "secret removed ");

        var (output, report) = await ApplyAsync(source, []);

        var after = await ExtractAsync(output);
        Assert.Equal(["keep added end"], BodyTexts(after));
        Assert.DoesNotContain(after, segment => Location(segment).Content == DocxContent.DeletedText);
        Assert.DoesNotContain("secret", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.Equal(2, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditInsideInsertedRun_StaysInTheUnwrappedRunAsync()
    {
        var source = SaveBody(Para(Run("call "), Inserted(Run("0912345678")), Run(" now")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, report) = await ApplyAsync(source, [Replace(segment, "0912345678", "[PHONE]")]);

        Assert.Equal("call [PHONE] now", Assert.Single(BodyTexts(await ExtractAsync(output))));
        Assert.Equal(1, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_FormatChangeRecords_AreRemovedAsync()
    {
        string tablePart =
            $"<w:tbl><w:tblPr><w:tblW w:w=\"0\" w:type=\"auto\"/><w:tblPrChange {Revision}><w:tblPr/></w:tblPrChange></w:tblPr>"
            + $"<w:tblGrid><w:gridCol w:w=\"100\"/><w:tblGridChange {Revision}><w:tblGrid/></w:tblGridChange></w:tblGrid>"
            + $"<w:tr><w:trPr><w:trPrChange {Revision}><w:trPr/></w:trPrChange></w:trPr><w:tc><w:tcPr><w:tcW w:w=\"100\" w:type=\"dxa\"/><w:tcPrChange {Revision}><w:tcPr/></w:tcPrChange></w:tcPr>{ParaText("cell")}</w:tc></w:tr></w:tbl>";
        string formatted = $"<w:p><w:pPr><w:jc w:val=\"center\"/><w:pPrChange {Revision}><w:pPr/></w:pPrChange></w:pPr><w:r><w:rPr><w:b/><w:rPrChange {Revision}><w:rPr/></w:rPrChange></w:rPr><w:t>bold</w:t></w:r></w:p>";
        var builder = new DocxTestFileBuilder();
        builder.Add(formatted, tablePart);
        var source = Save(builder);

        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(6, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
        XDocument document = BodyXml(output.FilePath!);
        Assert.NotNull(document.Descendants(W + "jc").SingleOrDefault());
        Assert.NotNull(document.Descendants(W + "b").SingleOrDefault());
        Assert.Equal(["bold", "cell"], BodyTexts(await ExtractAsync(output)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_SectionFormatChange_IsRemovedInTheBodyAndInAParagraphAsync()
    {
        string change = $"<w:sectPrChange {Revision}><w:sectPr/></w:sectPrChange>";
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("one"), $"<w:p><w:pPr><w:sectPr><w:pgSz w:w=\"12240\" w:h=\"15840\"/>{change}</w:sectPr></w:pPr></w:p>", ParaText("two"));
        var source = Save(builder);
        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(1, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
        Assert.Equal(["one", "two"], BodyTexts(await ExtractAsync(output)));
    }

    [Fact]
    public async Task ApplyAsync_DeletedRow_IsRemovedAndLaterParagraphsAreStillFoundAsync()
    {
        string deletedRow = Row([CellText("gone 0912345678")], propertiesXml: $"<w:del {Revision}/>");
        var source = SaveBody(Table(TextRow("head"), deletedRow, TextRow("keep 0987654321")));
        var segments = await ExtractAsync(source);

        // The row is counted when the paragraphs are numbered, even though it will not survive.
        var (output, report) = await ApplyAsync(
            source, [Replace(Find(segments, DocxPart.Body, "gone"), "0912345678", "[X]"), Replace(Find(segments, DocxPart.Body, "keep"), "0987654321", "[PHONE]")]);

        Assert.Equal(["head", "keep [PHONE]"], BodyTexts(await ExtractAsync(output)));
        Assert.Equal(1, report.AcceptedRevisions);
        Assert.Equal(2, BodyXml(output.FilePath!).Descendants(W + "tr").Count());
        Assert.DoesNotContain("gone", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoRevisions(output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_DeletedCell_IsRemovedAsync()
    {
        string deletedCell = $"<w:tc><w:tcPr><w:cellDel {Revision}/></w:tcPr>{ParaText("gone cell")}</w:tc>";
        var source = SaveBody(Table(Row([CellText("one"), deletedCell, CellText("three 0912345678")])));
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.Body, "three"), "0912345678", "[PHONE]")]);

        Assert.Equal(["one", "three [PHONE]"], BodyTexts(await ExtractAsync(output)));
        Assert.Equal(1, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_ParagraphMarkChanges_LoseTheMarkersAndKeepTheParagraphsAsync()
    {
        string deletedMark = $"<w:p><w:pPr><w:rPr><w:del {Revision}/></w:rPr></w:pPr>{Run("first")}</w:p>";
        string insertedMark = $"<w:p><w:pPr><w:rPr><w:ins {Revision}/></w:rPr></w:pPr>{Run("second")}</w:p>";
        var source = SaveBody(deletedMark, insertedMark);

        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(["first", "second"], BodyTexts(await ExtractAsync(output)));
        Assert.Equal(2, report.AcceptedRevisions);
        AssertNoRevisions(output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_TrackedMove_KeepsTheTextAtItsNewPlaceAsync()
    {
        string from = $"<w:p><w:moveFromRangeStart w:id=\"1\" w:name=\"m\" {Revision.Replace("w:id=\"1\" ", string.Empty, StringComparison.Ordinal)}/><w:moveFrom {Revision}><w:r><w:t>moved text</w:t></w:r></w:moveFrom><w:moveFromRangeEnd w:id=\"1\"/></w:p>";
        string to = $"<w:p><w:moveToRangeStart w:id=\"2\" w:name=\"m\"/><w:moveTo {Revision}><w:r><w:t>moved text</w:t></w:r></w:moveTo><w:moveToRangeEnd w:id=\"2\"/></w:p>";
        var source = SaveBody(from, to);

        var (output, report) = await ApplyAsync(source, []);

        // The first paragraph is empty now, the second holds the text once.
        Assert.Equal(["moved text"], BodyTexts(await ExtractAsync(output)));
        Assert.Equal(2, report.AcceptedRevisions);
        Assert.Equal(1, BodyXml(output.FilePath!).Descendants(W + "t").Count(node => node.Value == "moved text"));
        AssertNoRevisions(output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditOnDeletedText_IsCheckedButHasNoEffectAsync()
    {
        var source = SaveBody(Para(Run("keep "), Deleted("old 0912345678")));
        var segments = await ExtractAsync(source);
        TextSegment deleted = Assert.Single(segments, segment => Location(segment).Content == DocxContent.DeletedText);
        var handler = new DocxHandler();

        var (output, _) = await ApplyAsync(source, [Replace(deleted, "0912345678", "[PHONE]")]);

        Assert.Equal(["keep "], Texts(Of(await ExtractAsync(output), DocxPart.Body)));
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("PHONE", AllText(output.FilePath!), StringComparison.Ordinal);

        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(() => handler.ApplyAsync(source, stream, [new TextEdit(deleted.Location, 0, deleted.Text.Length + 1, "x")], Token));
    }

    [Fact]
    public async Task ApplyAsync_RevisionsInHeaderFootnoteAndComment_AreAcceptedAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(Para(Run("header "), Deleted("old header")));
        builder.Add(ParaText("body"), builder.SectionBreak(header));
        builder.AddFootnote(1, Para(Inserted(Run("note ")), Deleted("old note"), Run("end")));
        builder.AddComment(Para(Deleted("old comment"), Run("comment")));
        var source = Save(builder);

        var (output, report) = await ApplyAsync(source, []);

        var after = await ExtractAsync(output);
        Assert.Equal(["header "], Texts(Of(after, DocxPart.Header)));
        Assert.Equal(["note end"], Texts(Of(after, DocxPart.Footnote)));
        Assert.Equal(["comment"], Texts(Of(after, DocxPart.Comment)));
        Assert.Equal(4, report.AcceptedRevisions);
        Assert.DoesNotContain("old", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoRevisions(output.FilePath!);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RevisionsInATextBox_AreCountedOnceAsync()
    {
        var source = SaveBody(Para(Run("holder"), TextBox(1, Para(Run("box "), Inserted(Run("new ")), Deleted("old box")))));

        var (output, report) = await ApplyAsync(source, []);

        // Choice and Fallback hold the same paragraph; the revision of the box is one revision.
        Assert.Equal(2, report.AcceptedRevisions);
        Assert.DoesNotContain("old box", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoRevisions(output.FilePath!);
        Assert.Equal(["holder", "box new "], BodyTexts(await ExtractAsync(output)));
    }
}
