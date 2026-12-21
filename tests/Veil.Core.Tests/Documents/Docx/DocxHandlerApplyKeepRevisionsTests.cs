using System.Xml.Linq;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>
/// Applying with the tracked changes kept (what a restore of an AI file does, plan 24 decision 12): every revision element and its
/// attributes stay as the file has them, and the text of inserted and deleted content is edited in place. The export, which accepts
/// every tracked change, is covered by <see cref="DocxHandlerApplyRevisionsTests"/>. All data is fake.
/// </summary>
public sealed class DocxHandlerApplyKeepRevisionsTests : DocxApplyTestBase
{
    private static readonly HashSet<string> _revisionNames =
    [
        "ins", "del", "moveFrom", "moveTo", "rPrChange", "pPrChange", "sectPrChange", "tblPrChange", "tblPrExChange", "trPrChange",
        "tcPrChange", "tblGridChange", "cellDel", "cellIns", "cellMerge", "moveFromRangeStart", "moveFromRangeEnd", "moveToRangeStart",
        "moveToRangeEnd",
    ];

    // Name and attributes of every revision element of every part, in document order: what must not change.
    private static Dictionary<string, List<string>> RevisionSignature(string path) =>
        PackageText(path)
            .Where(entry => entry.Key.StartsWith("word/", StringComparison.Ordinal) && entry.Key.EndsWith(".xml", StringComparison.Ordinal))
            .ToDictionary(
                entry => entry.Key,
                entry => XDocument.Parse(entry.Value).Descendants()
                    .Where(element => element.Name.Namespace == W && _revisionNames.Contains(element.Name.LocalName))
                    .Select(element => element.Name.LocalName + "|" + string.Join(",", element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => $"{a.Name.LocalName}={a.Value}").Order(StringComparer.Ordinal)))
                    .ToList())
            .Where(entry => entry.Value.Count > 0)
            .ToDictionary(entry => entry.Key, entry => entry.Value);

    private static string Moved(string kind, int id, string text, string name) =>
        $"<w:p><w:{kind}RangeStart w:id=\"{id}\" w:name=\"{name}\"/><w:{kind} {Revision}><w:r><w:t>{text}</w:t></w:r></w:{kind}><w:{kind}RangeEnd w:id=\"{id}\"/></w:p>";

    private static string FormatChanges()
    {
        string table =
            $"<w:tbl><w:tblPr><w:tblW w:w=\"0\" w:type=\"auto\"/><w:tblPrChange {Revision}><w:tblPr/></w:tblPrChange></w:tblPr>"
            + $"<w:tblGrid><w:gridCol w:w=\"100\"/><w:tblGridChange {Revision}><w:tblGrid/></w:tblGridChange></w:tblGrid>"
            + $"<w:tr><w:trPr><w:trPrChange {Revision}><w:trPr/></w:trPrChange></w:trPr><w:tc><w:tcPr><w:tcW w:w=\"100\" w:type=\"dxa\"/><w:tcPrChange {Revision}><w:tcPr/></w:tcPrChange></w:tcPr>{ParaText("cell 0911000111")}</w:tc></w:tr></w:tbl>";
        string formatted = $"<w:p><w:pPr><w:jc w:val=\"center\"/><w:pPrChange {Revision}><w:pPr/></w:pPrChange></w:pPr><w:r><w:rPr><w:b/><w:rPrChange {Revision}><w:rPr/></w:rPrChange></w:rPr><w:t>bold 0911000222</w:t></w:r></w:p>";
        return formatted + table;
    }

    [Fact]
    public async Task ApplyAsync_KeepRevisionsWithoutEdits_LeavesEveryRevisionAndTextAsync()
    {
        string deletedRow = Row([CellText("gone 0912345678")], propertiesXml: $"<w:del {Revision}/>");
        string deletedCell = $"<w:tc><w:tcPr><w:cellDel {Revision}/></w:tcPr>{ParaText("gone cell")}</w:tc>";
        var builder = new DocxTestFileBuilder();
        builder.Add(
            Para(Run("keep "), Inserted(Run("added ")), Deleted("secret removed "), Run("end")),
            Moved("moveFrom", 1, "moved text", "m"),
            Moved("moveTo", 2, "moved text", "m"),
            FormatChanges(),
            Table(TextRow("head"), deletedRow, Row([CellText("one"), deletedCell])),
            $"<w:p><w:pPr><w:sectPr><w:pgSz w:w=\"12240\" w:h=\"15840\"/><w:sectPrChange {Revision}><w:sectPr/></w:sectPrChange></w:sectPr></w:pPr></w:p>");
        var source = Save(builder);

        var (output, report) = await ApplyAsync(source, [], keepRevisions: true);

        Assert.Equal(0, report.AcceptedRevisions);
        Assert.Equal(RevisionSignature(source.FilePath!), RevisionSignature(output.FilePath!));
        Assert.Equal(Texts(await ExtractAsync(source)), Texts(await ExtractAsync(output)));
        Assert.Contains("secret removed ", Texts(Of(await ExtractAsync(output), DocxContent.DeletedText)));
        Assert.Equal(4, BodyXml(output.FilePath!).Descendants(W + "tr").Count());
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_KeepRevisionsAndEdits_ReplaceTheTextInsideInsertedDeletedAndMovedContentAsync()
    {
        string deletedField = $"<w:p><w:del {Revision}><w:r><w:delInstrText xml:space=\"preserve\"> HYPERLINK \"mailto:an@example.com\" </w:delInstrText></w:r></w:del></w:p>";
        var source = SaveBody(
            Para(Run("Call "), Inserted(Run("0912345678")), Run(" now")),
            Para(Run("Split "), Inserted(Run("09123") + Run("45678")), Run(" here")),
            Para(Run("Old "), Deleted("0987654321 went away")),
            Moved("moveFrom", 1, "moved 0911111111", "m"),
            Moved("moveTo", 2, "moved 0911111111", "m"),
            deletedField);
        var segments = await ExtractAsync(source);
        Assert.Equal(["0987654321 went away", "moved 0911111111", " HYPERLINK \"mailto:an@example.com\" "], Texts(Of(segments, DocxContent.DeletedText)));

        var (output, report) = await ApplyAsync(
            source,
            [
                Replace(Find(segments, DocxPart.Body, "Call"), "0912345678", "[SĐT_001]"),
                Replace(Find(segments, DocxPart.Body, "Split"), "0912345678", "[SĐT_001]"),
                Replace(Find(segments, DocxContent.DeletedText, "went away"), "0987654321", "[SĐT_002]"),
                Replace(Find(segments, DocxContent.DeletedText, "moved"), "0911111111", "[SĐT_003]"),
                Replace(Find(segments, DocxPart.Body, "moved"), "0911111111", "[SĐT_003]"),
                Replace(Find(segments, DocxContent.DeletedText, "HYPERLINK"), "an@example.com", "[EMAIL_001]"),
            ],
            keepRevisions: true);

        Assert.Equal(0, report.AcceptedRevisions);
        Assert.Equal(RevisionSignature(source.FilePath!), RevisionSignature(output.FilePath!));
        XDocument body = BodyXml(output.FilePath!);
        Assert.Equal(["[SĐT_001]", "[SĐT_001]"], [.. body.Descendants(W + "ins").Select(RunText)]);
        Assert.Equal("[SĐT_002] went away", Assert.Single(body.Descendants(W + "delText")).Value);
        Assert.Equal(["moved [SĐT_003]", "moved [SĐT_003]"], [.. body.Descendants().Where(e => e.Name == W + "moveFrom" || e.Name == W + "moveTo").Select(RunText)]);
        Assert.Contains("[EMAIL_001]", Assert.Single(body.Descendants(W + "delInstrText")).Value, StringComparison.Ordinal);

        // The text around the replaced values is the text of the file, and the values are gone from every part.
        Assert.Equal(["Call [SĐT_001] now", "Split [SĐT_001] here", "Old ", "moved [SĐT_003]"], BodyTexts(await ExtractAsync(output)));
        string all = AllText(output.FilePath!);
        foreach (string value in new[] { "0912345678", "0987654321", "0911111111", "an@example.com" })
        {
            Assert.DoesNotContain(value, all, StringComparison.Ordinal);
        }

        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_KeepRevisionsInEveryStory_EditsTheTrackedTextOfHeaderFootnoteAndCommentAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(Para(Run("Hotline "), Inserted(Run("0912345678")), Deleted(" 0987654321")));
        builder.Add(ParaText("body"), builder.SectionBreak(header));
        builder.AddFootnote(3, Para(Run("Note "), Deleted("0911000333")));
        builder.AddComment(Para(Run("Comment "), Inserted(Run("0911000444"))));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [
                Replace(Find(segments, DocxPart.Header, "Hotline"), "0912345678", "[A]"),
                Replace(Find(segments, DocxContent.DeletedText, "0987654321"), "0987654321", "[B]"),
                Replace(Find(segments, DocxContent.DeletedText, "0911000333"), "0911000333", "[C]"),
                Replace(Find(segments, DocxPart.Comment, "Comment"), "0911000444", "[D]"),
            ],
            keepRevisions: true);

        Assert.Equal(RevisionSignature(source.FilePath!), RevisionSignature(output.FilePath!));
        string all = AllText(output.FilePath!);
        Assert.DoesNotContain("0912345678", all, StringComparison.Ordinal);
        Assert.DoesNotContain("0987654321", all, StringComparison.Ordinal);
        Assert.DoesNotContain("0911000333", all, StringComparison.Ordinal);
        Assert.DoesNotContain("0911000444", all, StringComparison.Ordinal);
        var after = await ExtractAsync(output);
        Assert.Equal(["[B]", "[C]"], Texts(Of(after, DocxContent.DeletedText)).Select(text => text.Trim()).Order(StringComparer.Ordinal));
        Assert.Contains("Hotline [A]", Texts(Of(after, DocxPart.Header)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_KeepRevisionsWithDeletedRowAndCell_EditsThemAndKeepsThemAsync()
    {
        string deletedRow = Row([CellText("gone 0912345678")], propertiesXml: $"<w:del {Revision}/>");
        string deletedCell = $"<w:tc><w:tcPr><w:cellDel {Revision}/></w:tcPr>{ParaText("gone cell 0911000555")}</w:tc>";
        var source = SaveBody(Table(TextRow("head"), deletedRow, Row([CellText("keep 0987654321"), deletedCell])));
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(
            source,
            [
                Replace(Find(segments, DocxPart.Body, "gone 09"), "0912345678", "[X]"),
                Replace(Find(segments, DocxPart.Body, "gone cell"), "0911000555", "[Y]"),
                Replace(Find(segments, DocxPart.Body, "keep"), "0987654321", "[PHONE]"),
            ],
            keepRevisions: true);

        Assert.Equal(0, report.AcceptedRevisions);
        Assert.Equal(["head", "gone [X]", "keep [PHONE]", "gone cell [Y]"], BodyTexts(await ExtractAsync(output)));
        Assert.Equal(3, BodyXml(output.FilePath!).Descendants(W + "tr").Count());
        Assert.Equal(RevisionSignature(source.FilePath!), RevisionSignature(output.FilePath!));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_KeepRevisionsWithAHyperlinkInDeletedText_KeepsItsRelationshipAsync()
    {
        const string Target = "https://example.com/profile";
        string link = $"<w:hyperlink r:id=\"{{{{LINK:{Target}}}}}\"><w:r><w:t>profile</w:t></w:r></w:hyperlink>";
        string deletedLink = $"<w:del {Revision}><w:hyperlink r:id=\"{{{{LINK:{Target}/old}}}}\"><w:r><w:delText>old profile</w:delText></w:r></w:hyperlink></w:del>";
        var source = SaveBody(Para(Run("see "), link, Run(" ")), Para(deletedLink, Run("after")));

        var (output, _) = await ApplyAsync(source, [], keepRevisions: true);

        string relationships = PackageText(output.FilePath!)["word/_rels/document.xml.rels"];
        Assert.Contains("example.com/profile", relationships, StringComparison.Ordinal);
        Assert.Contains("example.com/profile/old", relationships, StringComparison.Ordinal);
        Assert.Equal(RevisionSignature(source.FilePath!), RevisionSignature(output.FilePath!));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_DefaultOptions_StillAcceptEveryTrackedChangeAsync()
    {
        var source = SaveBody(Para(Run("keep "), Inserted(Run("0912345678")), Deleted("secret removed ")));
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.Body, "keep"), "0912345678", "[PHONE]")]);

        Assert.Equal(2, report.AcceptedRevisions);
        Assert.Empty(RevisionSignature(output.FilePath!));
        Assert.DoesNotContain("secret", AllText(output.FilePath!), StringComparison.Ordinal);
    }
}
