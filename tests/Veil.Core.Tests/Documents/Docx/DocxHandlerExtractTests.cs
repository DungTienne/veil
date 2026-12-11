using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>The text of the body of a document: runs, wrappers, special characters, tracked changes and fields.</summary>
public sealed class DocxHandlerExtractTests : DocxExtractTestBase
{
    [Fact]
    public void Type_IsDocx()
    {
        Assert.Equal(DocumentType.Docx, new DocxHandler().Type);
    }

    [Fact]
    public async Task ExtractAsync_ValueSplitOverRuns_ReturnsOneSegmentWithTheJoinedTextAsync()
    {
        var source = SaveBody(ParaRuns("Số điện thoại: 0912", " 345", "678"), ParaText("an.nguyen@example.com"));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Số điện thoại: 0912 345678", "an.nguyen@example.com"], Texts(segments));
        Assert.Equal(
            [new DocxLocation(source.DocumentId, DocxPart.Body, 0, 0), new DocxLocation(source.DocumentId, DocxPart.Body, 0, 1)],
            segments.Select(Location));
    }

    [Fact]
    public async Task ExtractAsync_EmptyAndBlankParagraphs_GetNoSegmentButKeepTheirNumberAsync()
    {
        var source = SaveBody(Para(), ParaText("first"), ParaText("   "), Para(Run("second")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["first", "second"], Texts(segments));
        Assert.Equal([1, 3], segments.Select(segment => Location(segment).Paragraph));
    }

    [Fact]
    public async Task ExtractAsync_SpecialCharacters_AreMappedAsync()
    {
        string run = "<w:r><w:t>a</w:t><w:tab/><w:t>b</w:t><w:br/><w:t>c</w:t><w:cr/><w:t>d</w:t><w:noBreakHyphen/><w:t>e</w:t><w:softHyphen/><w:sym w:font=\"Wingdings\" w:char=\"F0FC\"/><w:t>f</w:t><w:ptab w:relativeTo=\"margin\" w:alignment=\"right\" w:leader=\"none\"/><w:lastRenderedPageBreak/><w:t>g</w:t></w:r>";
        var source = SaveBody(Para(run));

        var segments = await ExtractAsync(source);

        Assert.Equal(["a\tb\nc\nd-ef\tg"], Texts(segments));
    }

    [Fact]
    public async Task ExtractAsync_HiddenText_IsIncludedAsync()
    {
        var source = SaveBody(Para(Run("visible "), Run("hidden 0912345678", "<w:vanish/>")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["visible hidden 0912345678"], Texts(segments));
    }

    [Fact]
    public async Task ExtractAsync_TrackedChanges_InsertedTextIsReadAndDeletedTextIsASegmentOfItsOwnAsync()
    {
        string inserted = "<w:ins w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\">" + Run("inserted 0912345678") + "</w:ins>";
        string deleted = "<w:del w:id=\"2\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"><w:r><w:delText xml:space=\"preserve\">old an.nguyen@example.com</w:delText></w:r></w:del>";
        string moveFrom = "<w:moveFrom w:id=\"3\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"><w:r><w:delText xml:space=\"preserve\"> moved away</w:delText></w:r></w:moveFrom>";
        string moveTo = "<w:moveTo w:id=\"4\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\">" + Run(" moved here") + "</w:moveTo>";
        var source = SaveBody(Para(Run("start "), inserted, deleted, moveFrom, moveTo, Run(" end")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["start inserted 0912345678 moved here end"], Texts(Of(segments)));
        TextSegment deletedSegment = Assert.Single(Of(segments, DocxContent.DeletedText));
        Assert.Equal("old an.nguyen@example.com moved away", deletedSegment.Text);
        Assert.Equal(new DocxLocation(source.DocumentId, DocxPart.Body, 0, 0, DocxContent.DeletedText), Location(deletedSegment));
    }

    [Fact]
    public async Task ExtractAsync_ParagraphWithoutDeletedText_HasNoDeletedSegmentAsync()
    {
        var source = SaveBody(ParaText("plain"));

        var segments = await ExtractAsync(source);

        Assert.Empty(Of(segments, DocxContent.DeletedText));
    }

    [Fact]
    public async Task ExtractAsync_Wrappers_AreReadThroughAsync()
    {
        string hyperlink = "<w:hyperlink w:anchor=\"top\">" + Run("link text ") + "</w:hyperlink>";
        string contentControl = "<w:sdt><w:sdtPr><w:alias w:val=\"Phone\"/></w:sdtPr><w:sdtContent>" + Run("control 0912345678 ") + "</w:sdtContent></w:sdt>";
        string smartTag = "<w:smartTag w:uri=\"urn:test\" w:element=\"place\"><w:smartTagPr><w:attr w:name=\"x\" w:val=\"y\"/></w:smartTagPr>" + Run("tag ") + "</w:smartTag>";
        string customXml = "<w:customXml w:uri=\"urn:test\" w:element=\"item\"><w:customXmlPr><w:attr w:name=\"x\" w:val=\"y\"/></w:customXmlPr>" + Run("xml ") + "</w:customXml>";
        string simpleField = "<w:fldSimple w:instr=\" DATE \\@ &quot;d/M/yyyy&quot; \">" + Run("12/12/2026") + "</w:fldSimple>";
        var source = SaveBody(Para(hyperlink, contentControl, smartTag, customXml, simpleField));

        var segments = await ExtractAsync(source);

        Assert.Equal(["link text control 0912345678 tag xml 12/12/2026"], Texts(Of(segments)));
    }

    [Fact]
    public async Task ExtractAsync_BlockLevelContentControlAndCustomXml_AreReadThroughAsync()
    {
        string block = "<w:sdt><w:sdtPr><w:alias w:val=\"Name\"/></w:sdtPr><w:sdtContent>" + ParaText("inside control") + "</w:sdtContent></w:sdt>";
        string xmlBlock = "<w:customXml w:uri=\"urn:test\" w:element=\"item\">" + ParaText("inside custom xml") + "</w:customXml>";
        var source = SaveBody(ParaText("before"), block, xmlBlock, ParaText("after"));

        var segments = await ExtractAsync(source);

        Assert.Equal(["before", "inside control", "inside custom xml", "after"], BodyTexts(segments));
        Assert.Equal([0, 1, 2, 3], segments.Select(segment => Location(segment).Paragraph));
    }

    [Fact]
    public async Task ExtractAsync_ComplexFieldAcrossRuns_ReadsTheResultAndReportsTheCodeAsync()
    {
        string field = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
            + "<w:r><w:instrText xml:space=\"preserve\"> HYPERLINK \"mailto:an.</w:instrText></w:r>"
            + "<w:r><w:instrText>nguyen@example.com\" </w:instrText></w:r>"
            + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
            + Run("an.nguyen@") + Run("example.com", "<w:b/>")
            + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        var source = SaveBody(Para(Run("Mail: "), field, Run(".")));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Mail: an.nguyen@example.com."], Texts(Of(segments)));
        TextSegment code = Assert.Single(Of(segments, DocxContent.FieldCode));
        Assert.Equal(" HYPERLINK \"mailto:an.nguyen@example.com\" ", code.Text);
        Assert.Equal(0, Location(code).Index);
    }

    [Fact]
    public async Task ExtractAsync_NestedAndSimpleFields_GetOneCodeSegmentEachInOrderAsync()
    {
        string nested = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText> IF </w:instrText></w:r>"
            + ComplexField(" MERGEFIELD Phone ", "0912345678")
            + "<w:r><w:instrText> = \"1\" \"yes\" \"no\" </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
            + Run("yes")
            + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        string simple = "<w:fldSimple w:instr=\" PAGE \">" + Run("1") + "</w:fldSimple>";
        var source = SaveBody(Para(nested, Run(" "), simple));

        var segments = await ExtractAsync(source);

        var codes = Of(segments, DocxContent.FieldCode);
        Assert.Equal([" IF  = \"1\" \"yes\" \"no\" ", " MERGEFIELD Phone ", " PAGE "], Texts(codes));
        Assert.Equal([0, 1, 2], codes.Select(code => Location(code).Index));

        // The instruction of the outer field is not text; the result of the inner field is not in the outer instruction.
        Assert.Equal(["yes 1"], Texts(Of(segments)));
    }

    [Fact]
    public async Task ExtractAsync_FieldThatStartsInAnEarlierParagraph_KeepsItsResultTextAsync()
    {
        string begin = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText> TOC \\o \"1-3\" </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>" + Run("Chapter one");
        string end = Run("Chapter two") + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        var source = SaveBody(Para(begin), Para(end));

        var segments = await ExtractAsync(source);

        Assert.Equal(["Chapter one", "Chapter two"], Texts(Of(segments)));
        Assert.Equal([" TOC \\o \"1-3\" "], Texts(Of(segments, DocxContent.FieldCode)));
    }

    [Fact]
    public async Task ExtractAsync_Hyperlinks_ReturnTargetAndTooltipPerHyperlinkAsync()
    {
        string internalLink = "<w:hyperlink w:anchor=\"top\" w:tooltip=\"Go to an.nguyen@example.com\">" + Run("top") + "</w:hyperlink>";
        string mail = "<w:hyperlink r:id=\"{{LINK:mailto:an.nguyen@example.com}}\">" + Run("write") + "</w:hyperlink>";
        string phone = "<w:hyperlink r:id=\"{{LINK:tel:+84912345678}}\" w:tooltip=\"Call\">" + Run("call") + "</w:hyperlink>";
        string ftp = "<w:hyperlink r:id=\"{{LINK:ftp://example.com/file}}\">" + Run("ftp") + "</w:hyperlink>";
        var source = SaveBody(Para(internalLink, mail, phone, ftp), ParaText("next"));

        var segments = await ExtractAsync(source);

        var targets = Of(segments, DocxContent.HyperlinkTarget);
        Assert.Equal(["mailto:an.nguyen@example.com", "tel:+84912345678"], Texts(targets));
        Assert.Equal([1, 2], targets.Select(target => Location(target).Index));
        var tooltips = Of(segments, DocxContent.HyperlinkTooltip);
        Assert.Equal(["Go to an.nguyen@example.com", "Call"], Texts(tooltips));
        Assert.Equal([0, 2], tooltips.Select(tooltip => Location(tooltip).Index));
        Assert.All(targets.Concat(tooltips), segment => Assert.Equal(0, Location(segment).Paragraph));
        Assert.Equal(["topwritecallftp", "next"], Texts(Of(segments)));
    }

    [Fact]
    public async Task ExtractAsync_AltText_ReturnsDescriptionAndTitleWithTheDrawingOrdinalAsync()
    {
        var source = SaveBody(
            Para(Run("photo of Nguyen Van A"), Picture(1, "Portrait of Nguyen Van A", "Portrait")),
            ParaText("between"),
            Para(Picture(2, null, "Only a title"), Picture(3, "Second picture", null), Picture(4, null, null)));

        var segments = await ExtractAsync(source);

        var descriptions = Of(segments, DocxContent.AltDescription);
        var titles = Of(segments, DocxContent.AltTitle);
        Assert.Equal(["Portrait of Nguyen Van A", "Second picture"], Texts(descriptions));
        Assert.Equal([(0, 0), (2, 2)], descriptions.Select(segment => (Location(segment).Paragraph, Location(segment).Index)));
        Assert.Equal(["Portrait", "Only a title"], Texts(titles));
        Assert.Equal([(0, 0), (2, 1)], titles.Select(segment => (Location(segment).Paragraph, Location(segment).Index)));
    }

    [Fact]
    public async Task ExtractAsync_AdjacentShortParagraph_IsTheContextOfTheNextOneAsync()
    {
        string longParagraph = new('x', 51);
        string limit = new('y', 50);
        var source = SaveBody(
            ParaText("  Điện thoại:  "),
            ParaText("0912345678"),
            ParaText(longParagraph),
            ParaText("after long"),
            Para(),
            ParaText("after empty"),
            ParaText(limit),
            ParaText("after limit"));

        var segments = await ExtractAsync(source);

        Assert.Equal(
            [null, "Điện thoại:", "0912345678", null, null, "after empty", limit],
            segments.Select(segment => segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_ContextDoesNotCrossATableOrATextBoxAsync()
    {
        var source = SaveBody(
            ParaText("Label"),
            Table(TextRow("only cell")),
            ParaText("after table"),
            Para(Run("holder"), TextBox(1, ParaText("inside box"))),
            ParaText("after box"));

        var segments = await ExtractAsync(source);

        Assert.Equal(
            ["Label", "only cell", "after table", "holder", "inside box", "after box"],
            BodyTexts(segments));
        Assert.Equal(
            [null, null, null, "after table", null, "holder"],
            Of(segments).Select(segment => segment.Context));
    }

    [Fact]
    public async Task ExtractAsync_TextBox_ReadsTheChoiceBranchOnlyAndNumbersItsParagraphsAfterTheHolderAsync()
    {
        string box = TextBox(7, ParaText("box one") + ParaText("box two"), "Box alt");
        var source = SaveBody(Para(Run("holder "), box, Run("tail")), ParaText("after"));

        var segments = await ExtractAsync(source);

        Assert.Equal(["holder tail", "box one", "box two", "after"], BodyTexts(segments));
        Assert.Equal([0, 1, 2, 3], Of(segments).Select(segment => Location(segment).Paragraph));
        Assert.Equal([false, true, true, false], Of(segments).Select(segment => Location(segment).InTextBox));
        Assert.All(segments, segment => Assert.Null(Location(segment).Cell));

        // The alt text of the box belongs to the paragraph that holds it.
        TextSegment alt = Assert.Single(Of(segments, DocxContent.AltDescription));
        Assert.Equal(("Box alt", 0, 0), (alt.Text, Location(alt).Paragraph, Location(alt).Index));
    }

    [Fact]
    public async Task ExtractAsync_TextBoxInsideATableCell_HasNoCellButATableInsideTheBoxHasOneAsync()
    {
        string box = TextBox(1, ParaText("box text") + Table(TextRow("Header"), TextRow("boxed value")));
        var source = SaveBody(Table(Row([Cell(Para(Run("holder"), box))])));

        var segments = await ExtractAsync(source);

        var paragraphs = Of(segments);
        Assert.Equal(["holder", "box text", "Header", "boxed value"], Texts(paragraphs));
        Assert.Equal([new DocxTableCell(0, 0, 0), null, new DocxTableCell(1, 0, 0), new DocxTableCell(1, 1, 0)], paragraphs.Select(segment => Location(segment).Cell));
        Assert.Equal([false, true, true, true], paragraphs.Select(segment => Location(segment).InTextBox));
        Assert.Equal("Header", paragraphs[3].Context);
    }

    [Fact]
    public async Task ExtractAsync_DrawingInsideTrackedDeletion_IsNotReadAsync()
    {
        string deletedPicture = "<w:del w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\">" + Picture(1, "Deleted picture") + "</w:del>";
        var source = SaveBody(Para(deletedPicture, Picture(2, "Kept picture")));

        var segments = await ExtractAsync(source);

        TextSegment alt = Assert.Single(Of(segments, DocxContent.AltDescription));
        Assert.Equal(("Kept picture", 0), (alt.Text, Location(alt).Index));
    }

    [Fact]
    public async Task ExtractAsync_ExtractionKeepsTheSourceFileUnchangedAsync()
    {
        var source = SaveBody(ParaText("an.nguyen@example.com"));
        File.SetAttributes(source.FilePath!, FileAttributes.ReadOnly);
        byte[] before = File.ReadAllBytes(source.FilePath!);

        var segments = await ExtractAsync(source);

        Assert.NotEmpty(segments);
        Assert.Equal(before, File.ReadAllBytes(source.FilePath!));
    }

    [Fact]
    public async Task ExtractAsync_LocationToString_DoesNotContainTheTextAsync()
    {
        var source = SaveBody(ParaText("an.nguyen@example.com"));

        var segments = await ExtractAsync(source);

        Assert.DoesNotContain("nguyen", Location(Assert.Single(segments)).ToString(), StringComparison.Ordinal);
    }
}
