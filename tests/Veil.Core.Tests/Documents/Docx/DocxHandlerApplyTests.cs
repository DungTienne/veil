using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Writing the body of a Word document: text edits, split runs, tabs, tables, fields, text boxes.</summary>
public sealed class DocxHandlerApplyTests : DocxApplyTestBase
{
    [Fact]
    public async Task ApplyAsync_NoEdits_KeepsTheTextOfEveryParagraphAsync()
    {
        var source = SaveBody(ParaText("first"), ParaRuns("sec", "ond"), Table(TextRow("a", "b"), TextRow("c", "d")));
        string[] before = BodyTexts(await ExtractAsync(source));

        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(before, BodyTexts(await ExtractAsync(output)));
        Assert.Equal(new DocxApplyReport(0, false, 0, 0), report);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_EditInOneRun_ChangesOnlyThatTextAsync()
    {
        var source = SaveBody(ParaText("Contact: an.nguyen@example.com today"), ParaText("untouched 0912345678"));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(segments[0], "an.nguyen@example.com", "[EMAIL]")]);

        Assert.Equal(["Contact: [EMAIL] today", "untouched 0912345678"], BodyTexts(await ExtractAsync(output)));
    }

    [Fact]
    public async Task ApplyAsync_ValueSplitOverRuns_PutsTheReplacementInTheFirstRunAndKeepsItsFormatAsync()
    {
        // "Call 0912" is bold, "345678 now" is italic.
        var source = SaveBody(ParaRuns("Call 0912", "345678 now"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[PHONE]")]);

        XElement paragraph = Assert.Single(Paragraphs(BodyXml(output.FilePath!)));
        XElement[] runs = [.. paragraph.Elements(W + "r")];
        Assert.Equal("Call [PHONE]", runs[0].Element(W + "t")!.Value);
        Assert.NotNull(runs[0].Element(W + "rPr")!.Element(W + "b"));
        Assert.Equal(" now", runs[1].Element(W + "t")!.Value);
        Assert.NotNull(runs[1].Element(W + "rPr")!.Element(W + "i"));
    }

    [Fact]
    public async Task ApplyAsync_EditStartingAtATab_ReplacesTheTabWithTheTextAsync()
    {
        var source = SaveBody(Para(Run("Tel"), "<w:r><w:tab/></w:r>", Run("0912345678"), Run(" end")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));
        Assert.Equal("Tel\t0912345678 end", segment.Text);

        var (output, _) = await ApplyAsync(source, [new TextEdit(segment.Location, 3, 11, "[PHONE]")]);

        XDocument document = BodyXml(output.FilePath!);
        Assert.Empty(document.Descendants(W + "tab"));
        Assert.Equal("Tel[PHONE] end", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_EditCoveringATabInTheMiddle_RemovesTheTabAsync()
    {
        var source = SaveBody(Para(Run("Tel 0912"), "<w:r><w:tab/></w:r>", Run("345678"), Run(" end")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912\t345678", "[PHONE]")]);

        Assert.Empty(BodyXml(output.FilePath!).Descendants(W + "tab"));
        Assert.Equal("Tel [PHONE] end", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_TabNotCoveredByAnEdit_IsKeptAsync()
    {
        var source = SaveBody(Para(Run("a@b.example"), "<w:r><w:tab/></w:r>", Run("keep")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "a@b.example", "[EMAIL]")]);

        Assert.Single(BodyXml(output.FilePath!).Descendants(W + "tab"));
        Assert.Equal("[EMAIL]\tkeep", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_SeveralEditsInOneParagraph_AreAllAppliedAsync()
    {
        var source = SaveBody(ParaText("0912345678 and an@example.com and 0987654321"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(
            source,
            [Replace(segment, "an@example.com", "[EMAIL]"), Replace(segment, "0912345678", "[P1]"), Replace(segment, "0987654321", "[P2]")]);

        Assert.Equal("[P1] and [EMAIL] and [P2]", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_TextWithEdgeSpaces_KeepsThemAsync()
    {
        var source = SaveBody(ParaText("x 0912345678 y"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "  ")]);

        Assert.Equal("x    y", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_TableCells_AreEditedWhereTheyAreAsync()
    {
        var source = SaveBody(Table(TextRow("Name", "Phone"), TextRow("An", "0912345678"), TextRow("Binh", "0987654321")));
        var segments = await ExtractAsync(source);
        TextSegment phone = Find(segments, DocxPart.Body, "0987654321");

        var (output, _) = await ApplyAsync(source, [Replace(phone, "0987654321", "[PHONE]")]);

        var after = await ExtractAsync(output);
        Assert.Equal(["Name", "Phone", "An", "0912345678", "Binh", "[PHONE]"], BodyTexts(after));
        Assert.Equal(Location(phone).Cell, Location(Find(after, DocxPart.Body, "[PHONE]")).Cell);
    }

    [Fact]
    public async Task ApplyAsync_NestedTableAndContentControl_AreEditedAsync()
    {
        string inner = Table(TextRow("inner 0912345678"));
        string control = "<w:sdt><w:sdtPr><w:alias w:val=\"Box\"/></w:sdtPr><w:sdtContent>" + ParaText("in control an@example.com") + "</w:sdtContent></w:sdt>";
        var source = SaveBody(Table(Row([Cell(ParaText("outer") + inner)])), control, ParaText("tail"));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source, [Replace(Find(segments, DocxPart.Body, "inner"), "0912345678", "[P]"), Replace(Find(segments, DocxPart.Body, "control"), "an@example.com", "[E]")]);

        Assert.Equal(["outer", "inner [P]", "in control [E]", "tail"], BodyTexts(await ExtractAsync(output)));
        Assert.Single(BodyXml(output.FilePath!).Descendants(W + "sdt"));
    }

    [Fact]
    public async Task ApplyAsync_EveryParagraph_IsFoundAgainByItsNumberAsync()
    {
        // The writer numbers paragraphs like the reader: each paragraph gets its own marker, and each must land back in place.
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("head"));
        builder.Add(
            ParaText("one"),
            Table(TextRow("a", "b"), Row([Cell(ParaText("c1") + Table(TextRow("n1", "n2")) + ParaText("c2")), CellText("d")])),
            Para(Run("holder "), TextBox(1, ParaText("box one") + Table(TextRow("in box")) + ParaText("box two"))),
            ParaText("two"),
            "<w:sdt><w:sdtContent>" + ParaText("control") + "</w:sdtContent></w:sdt>",
            Para(Run("holder two "), TextBox(2, ParaText("second box"))),
            ParaText("last"),
            builder.SectionBreak(header));
        builder.GlossaryXml = ParaText("block");
        builder.AddFootnote(3, ParaText("note a") + ParaText("note b"));
        builder.AddComment(ParaText("comment"));
        var source = Save(builder);
        var segments = (await ExtractAsync(source)).Where(segment => Location(segment).Content == DocxContent.Paragraph).ToList();
        Assert.True(segments.Count >= 18);
        List<TextEdit> edits = [.. segments.Select((segment, i) => new TextEdit(segment.Location, 0, segment.Text.Length, $"#{i}"))];

        var (output, _) = await ApplyAsync(source, edits);

        var after = (await ExtractAsync(output)).Where(segment => Location(segment).Content == DocxContent.Paragraph).ToList();
        Assert.Equal(segments.Select((_, i) => $"#{i}"), after.Select(segment => segment.Text));
        Assert.Equal(segments.Select(segment => Location(segment) with { DocumentId = string.Empty }), after.Select(segment => Location(segment) with { DocumentId = string.Empty }));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_TextBox_FallbackIsTheEditedChoiceAsync()
    {
        var source = SaveBody(Para(Run("holder"), TextBox(1, ParaText("box 0912345678") + ParaText("second"), "picture of an@example.com")));
        var segments = await ExtractAsync(source);
        Assert.Contains(segments, segment => segment.Text == "box 0912345678" && Location(segment).InTextBox);

        var (output, _) = await ApplyAsync(
            source, [Replace(Find(segments, DocxPart.Body, "box 0912"), "0912345678", "[PHONE]"), Replace(Find(segments, DocxContent.AltDescription, "an@"), "an@example.com", "[EMAIL]")]);

        XDocument document = BodyXml(output.FilePath!);
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        XElement choice = document.Descendants(mc + "Choice").Single();
        XElement fallback = document.Descendants(mc + "Fallback").Single();
        Assert.Equal(["box [PHONE]", "second"], choice.Descendants(W + "txbxContent").Single().Descendants(W + "p").Select(RunText));
        Assert.Equal(
            choice.Descendants(W + "txbxContent").Single().ToString(SaveOptions.DisableFormatting),
            fallback.Descendants(W + "txbxContent").Single().ToString(SaveOptions.DisableFormatting));
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("an@example.com", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_AltText_IsEditedAsync()
    {
        var source = SaveBody(Para(Picture(1, "photo of 0912345678", "title an@example.com")), Para(Picture(2, "second picture")));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source, [Replace(Find(segments, DocxContent.AltDescription, "0912"), "0912345678", "[PHONE]"), Replace(Find(segments, DocxContent.AltTitle, "an@"), "an@example.com", "[EMAIL]")]);

        var after = await ExtractAsync(output);
        Assert.Equal(["photo of [PHONE]", "second picture"], Of(after, DocxContent.AltDescription).Select(segment => segment.Text));
        Assert.Equal(["title [EMAIL]"], Of(after, DocxContent.AltTitle).Select(segment => segment.Text));
    }

    [Fact]
    public async Task ApplyAsync_FieldCodes_AreEditedInComplexAndSimpleFieldsAsync()
    {
        string complex = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> HYPERLINK \"mailto:an.n</w:instrText></w:r>"
            + "<w:r><w:instrText xml:space=\"preserve\">guyen@example.com\" </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
            + Run("write to us") + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        string simple = "<w:fldSimple w:instr=\" MERGEFIELD Phone 0912345678 \">" + Run("«Phone»") + "</w:fldSimple>";
        var source = SaveBody(Para(complex), Para(simple));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [
                Replace(Find(segments, DocxContent.FieldCode, "an.nguyen"), "an.nguyen@example.com", "[EMAIL]"),
                Replace(Find(segments, DocxContent.FieldCode, "0912"), "0912345678", "[PHONE]"),
            ]);

        var after = await ExtractAsync(output);
        Assert.Equal([" HYPERLINK \"mailto:[EMAIL]\" ", " MERGEFIELD Phone [PHONE] "], Of(after, DocxContent.FieldCode).Select(segment => segment.Text));
        Assert.Equal(["write to us", "«Phone»"], BodyTexts(after));
        Assert.DoesNotContain("example.com", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_SmartTag_TextIsEditedThroughTheUnknownElementsAsync()
    {
        var source = SaveBody(Para(Run("call "), "<w:smartTag w:uri=\"urn:test\" w:element=\"phone\"><w:r><w:t>0912</w:t></w:r><w:r><w:t>345678</w:t></w:r></w:smartTag>", Run(" now")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[PHONE]")]);

        Assert.Equal("call [PHONE] now", Assert.Single(BodyTexts(await ExtractAsync(output))));
        Assert.DoesNotContain("345678", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_HiddenText_IsEditedLikeVisibleTextAsync()
    {
        var source = SaveBody(Para(Run("visible "), Run("0912345678", "<w:vanish/>")));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[PHONE]")]);

        Assert.Equal("visible [PHONE]", Assert.Single(BodyTexts(await ExtractAsync(output))));
        Assert.Single(BodyXml(output.FilePath!).Descendants(W + "vanish"));
    }

    [Fact]
    public async Task ApplyAsync_CompatibilityBlockBetweenParagraphs_EditsTheChoiceAndDropsTheFallbackAsync()
    {
        string block = "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + ParaText("choice 0912345678") + "</mc:Choice><mc:Fallback>" + ParaText("choice 0912345678") + "</mc:Fallback></mc:AlternateContent>";
        var source = SaveBody(ParaText("before"), block, ParaText("after"));
        var segments = await ExtractAsync(source);
        Assert.Equal(["before", "choice 0912345678", "after"], BodyTexts(segments));

        var (output, _) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.Body, "choice"), "0912345678", "[P]")]);

        Assert.Equal(["before", "choice [P]", "after"], BodyTexts(await ExtractAsync(output)));
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);

        // The Fallback of a block between paragraphs repeats the Choice; it is optional and is not left behind with the old text.
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        XDocument document = BodyXml(output.FilePath!);
        Assert.Single(document.Descendants(mc + "Choice"));
        Assert.Empty(document.Descendants(mc + "Fallback"));
        Assert.Single(document.Descendants(mc + "AlternateContent"));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RootOfAWordFile_KeepsItsNamespacesIgnorableAttributeAndParagraphIdsAsync()
    {
        var builder = new DocxTestFileBuilder { RootAttributes = "xmlns:w14=\"http://schemas.microsoft.com/office/word/2010/wordml\" mc:Ignorable=\"w14\"" };
        builder.Add(
            "<w:p w14:paraId=\"1A2B3C4D\" w14:textId=\"77777777\">" + Run("call 0912345678") + "</w:p>",
            "<w:p w14:paraId=\"2B3C4D5E\">" + Run("untouched") + "</w:p>");
        var source = Save(builder);
        TextSegment segment = Find(await ExtractAsync(source), DocxPart.Body, "call");

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[P]")]);

        XDocument document = BodyXml(output.FilePath!);
        XNamespace w14 = "http://schemas.microsoft.com/office/word/2010/wordml";
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        Assert.Equal("w14", (string?)document.Root!.Attribute(mc + "Ignorable"));
        Assert.Equal(["1A2B3C4D", "2B3C4D5E"], Paragraphs(document).Select(paragraph => (string?)paragraph.Attribute(w14 + "paraId")));
        Assert.Equal("77777777", (string?)Paragraphs(document)[0].Attribute(w14 + "textId"));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }
}
