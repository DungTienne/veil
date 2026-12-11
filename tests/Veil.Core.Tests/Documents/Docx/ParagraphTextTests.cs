using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Documents.Docx;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>The text of one paragraph and the map from its offsets back to the XML nodes (used by the writer).</summary>
public sealed class ParagraphTextTests
{
    private static Paragraph Parse(params string[] inlines) => new($"<w:p {Namespaces}>{string.Concat(inlines)}</w:p>");

    [Fact]
    public void Read_SplitRunsAndSpecialCharacters_PiecesCoverTheTextInOrder()
    {
        Paragraph paragraph = Parse(Run("0912"), "<w:r><w:tab/></w:r>", Run("345"), "<w:r><w:t>67</w:t><w:br/><w:t>8</w:t></w:r>");

        ParagraphText text = ParagraphText.Read(paragraph, collectPieces: true);

        Assert.Equal("0912\t34567\n8", text.Text);
        Assert.Equal(
            [(0, 4, typeof(Text)), (4, 1, typeof(TabChar)), (5, 3, typeof(Text)), (8, 2, typeof(Text)), (10, 1, typeof(Break)), (11, 1, typeof(Text))],
            text.Pieces.Select(piece => (piece.Start, piece.Length, piece.Element.GetType())));
        Assert.All(text.Pieces, piece => Assert.IsType<Run>(piece.Element.Parent));

        // A piece with text holds exactly the characters of its range.
        foreach (TextPiece piece in text.Pieces.Where(piece => piece.Element is Text))
        {
            Assert.Equal(piece.Element.InnerText, text.Text.Substring(piece.Start, piece.Length));
        }
    }

    [Fact]
    public void Read_WithoutPieces_DoesNotBuildThem()
    {
        ParagraphText text = ParagraphText.Read(Parse(Run("abc")));

        Assert.Equal("abc", text.Text);
        Assert.Empty(text.Pieces);
    }

    [Fact]
    public void Read_FieldCodeSplitOverRuns_PiecesPointAtTheInstructionNodes()
    {
        Paragraph paragraph = Parse(
            "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText>HYPERLINK \"mailto:a</w:instrText></w:r><w:r><w:instrText>b@example.com\"</w:instrText></w:r>"
            + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>",
            Run("result"),
            "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>",
            "<w:fldSimple w:instr=\" PAGE \">" + Run("1") + "</w:fldSimple>");

        ParagraphText text = ParagraphText.Read(paragraph, collectPieces: true);

        Assert.Equal("result1", text.Text);
        Assert.Equal(["HYPERLINK \"mailto:ab@example.com\"", " PAGE "], text.Fields.Select(field => field.Code));
        Assert.Equal([0, 1], text.Fields.Select(field => field.Ordinal));
        Assert.Equal([(0, 19), (19, 14)], text.Fields[0].Pieces.Select(piece => (piece.Start, piece.Length)));
        Assert.All(text.Fields[0].Pieces, piece => Assert.IsType<FieldCode>(piece.Element));
        TextPiece simplePiece = Assert.Single(text.Fields[1].Pieces);
        Assert.IsType<SimpleField>(simplePiece.Element);
        Assert.Null(text.Fields[0].Simple);
        Assert.NotNull(text.Fields[1].Simple);
    }

    [Fact]
    public void Read_InstructionWithoutBegin_IsAFieldOfItsOwnAndAddsNoText()
    {
        ParagraphText text = ParagraphText.Read(Parse("<w:r><w:instrText> MERGEFIELD Phone </w:instrText></w:r>", Run("tail")));

        Assert.Equal("tail", text.Text);
        ParagraphField field = Assert.Single(text.Fields);
        Assert.Equal(" MERGEFIELD Phone ", field.Code);
    }

    [Fact]
    public void Read_DeletedContent_GoesToTheDeletedTextWithItsFieldAndHyperlink()
    {
        string deleted = "<w:del w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\">"
            + "<w:hyperlink w:anchor=\"x\"><w:r><w:delText>link </w:delText></w:r></w:hyperlink>"
            + "<w:r><w:delInstrText> DATE </w:delInstrText></w:r>"
            + "<w:r><w:t>plain </w:t></w:r><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:tab/></w:r></w:del>";

        ParagraphText text = ParagraphText.Read(Parse(Run("kept "), deleted));

        Assert.Equal("kept ", text.Text);
        Assert.Equal("link  DATE plain ", text.DeletedText);
        Assert.Empty(text.Fields);
        Assert.Empty(text.Hyperlinks);
    }

    [Fact]
    public void Read_ObjectsOfTheParagraph_AreListedInOrderAndTheFallbackBranchIsIgnored()
    {
        Paragraph paragraph = Parse(
            Picture(1, "first", "first title"),
            TextBox(2, ParaText("in box"), "box alt"),
            "<w:hyperlink w:anchor=\"a\" w:tooltip=\"tip\">" + Run("a") + "</w:hyperlink>",
            "<w:hyperlink r:id=\"rId9\">" + Run("b") + "</w:hyperlink>");

        ParagraphText text = ParagraphText.Read(paragraph);

        Assert.Equal("ab", text.Text);
        Assert.Equal([("first", "first title"), ("box alt", null)], text.Drawings.Select(drawing => (drawing.Description, drawing.Title)));
        Assert.Single(text.TextBoxes);
        Assert.Equal("txbxContent", text.TextBoxes[0].LocalName);
        Assert.Equal([(0, null, "tip"), (1, "rId9", null)], text.Hyperlinks.Select(link => (link.Ordinal, link.RelationshipId, link.Tooltip)));
    }

    [Fact]
    public void Read_RubyAnnotationAndBase_AreBothText()
    {
        ParagraphText text = ParagraphText.Read(Parse("<w:r><w:ruby><w:rt><w:r><w:t>an</w:t></w:r></w:rt><w:rubyBase><w:r><w:t>base</w:t></w:r></w:rubyBase></w:ruby></w:r>"));

        Assert.Equal("anbase", text.Text);
    }

    [Fact]
    public void Read_UnknownWrapperElement_IsReadThroughByName()
    {
        // The SDK loads w:smartTag (and its children) as unknown elements.
        Paragraph paragraph = Parse("<w:smartTag w:uri=\"urn:test\" w:element=\"place\"><w:r><w:t>in tag </w:t></w:r><w:fldSimple w:instr=\" X \"><w:r><w:t>r</w:t></w:r></w:fldSimple><w:hyperlink r:id=\"rId5\" w:tooltip=\"t\"><w:r><w:t>l</w:t></w:r></w:hyperlink></w:smartTag>");

        ParagraphText text = ParagraphText.Read(paragraph, collectPieces: true);

        Assert.Equal("in tag rl", text.Text);
        Assert.Equal(" X ", Assert.Single(text.Fields).Code);
        ParagraphHyperlink link = Assert.Single(text.Hyperlinks);
        Assert.Equal(("rId5", "t"), (link.RelationshipId, link.Tooltip));
        Assert.IsType<OpenXmlUnknownElement>(text.Pieces[0].Element);
    }

    [Fact]
    public void Read_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ParagraphText.Read(null!));
    }
}
