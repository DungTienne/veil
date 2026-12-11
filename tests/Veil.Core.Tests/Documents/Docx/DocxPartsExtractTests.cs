using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>The parts of a Word document besides the body: headers, footers, notes, comments, glossary, charts, SmartArt, custom XML.</summary>
public sealed class DocxPartsExtractTests : DocxExtractTestBase
{
    private static (DocxPart Part, int PartIndex, int Paragraph, string Text) Summary(TextSegment segment) =>
        (Location(segment).Part, Location(segment).PartIndex, Location(segment).Paragraph, segment.Text);

    [Fact]
    public async Task ExtractAsync_HeadersAndFooters_PartIndexIsThreeTimesTheSectionPlusTheTypeAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("header default"));
        var footer = builder.Footer(ParaText("footer default"));
        var firstHeader = builder.Header(ParaText("header first") + ParaText("second paragraph"), "first");
        var evenFooter = builder.Footer(ParaText("footer even"), "even");
        var lastHeader = builder.Header(ParaText("header last"));
        var orphan = builder.Footer(ParaText("footer orphan"));
        Assert.NotNull(orphan);
        builder.Add(ParaText("section one"), builder.SectionBreak(header, footer), ParaText("section two"), builder.SectionBreak(firstHeader, header, evenFooter), ParaText("section three"));
        builder.FinalSection(lastHeader);

        var segments = await ExtractAsync(Save(builder));

        // Each part is read once, in the order of first reference; the part of no section comes last, after the 3 sections.
        Assert.Equal(
            [
                (DocxPart.Header, 0, 0, "header default"),
                (DocxPart.Footer, 0, 0, "footer default"),
                (DocxPart.Header, 4, 0, "header first"),
                (DocxPart.Header, 4, 1, "second paragraph"),
                (DocxPart.Footer, 5, 0, "footer even"),
                (DocxPart.Header, 6, 0, "header last"),
                (DocxPart.Footer, 9, 0, "footer orphan"),
            ],
            segments.Where(segment => Location(segment).Part is DocxPart.Header or DocxPart.Footer).Select(Summary));
    }

    [Fact]
    public async Task ExtractAsync_Footnotes_PartIndexIsTheIdAndSeparatorsAreSkippedAsync()
    {
        var builder = new DocxTestFileBuilder { SeparatorText = "separator text" };
        builder.Add(ParaText("body"));
        builder.AddFootnote(1, ParaText("first note") + ParaText("more"));
        builder.AddFootnote(5, ParaText("note five"));
        builder.AddEndnote(2, ParaText("endnote two"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [
                (DocxPart.Footnote, 1, 0, "first note"),
                (DocxPart.Footnote, 1, 1, "more"),
                (DocxPart.Footnote, 5, 0, "note five"),
                (DocxPart.Endnote, 2, 0, "endnote two"),
            ],
            segments.Where(segment => Location(segment).Part is DocxPart.Footnote or DocxPart.Endnote).Select(Summary));
    }

    [Fact]
    public async Task ExtractAsync_CommentsAndGlossary_AreReadParagraphByParagraphAsync()
    {
        var builder = new DocxTestFileBuilder { GlossaryXml = ParaText("block one") + Table(TextRow("Head"), TextRow("block value")) };
        builder.Add(ParaText("body"));
        builder.AddComment(ParaText("call 0912345678") + ParaText("thanks"));
        builder.AddComment(Para(Run("second "), Run("comment")));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [
                (DocxPart.Comment, 0, 0, "call 0912345678"),
                (DocxPart.Comment, 0, 1, "thanks"),
                (DocxPart.Comment, 1, 0, "second comment"),
                (DocxPart.Glossary, 0, 0, "block one"),
                (DocxPart.Glossary, 0, 1, "Head"),
                (DocxPart.Glossary, 0, 2, "block value"),
            ],
            segments.Where(segment => Location(segment).Part is DocxPart.Comment or DocxPart.Glossary).Select(Summary));
        Assert.Equal("Head", Of(segments, DocxPart.Glossary)[2].Context);
    }

    [Fact]
    public async Task ExtractAsync_Charts_ReturnTheTextOfEveryChartWithTheChartOrdinalAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("header"));
        builder.Add(ParaText("body"));
        builder.FinalSection(header);
        builder.AddChart("Revenue of Nguyen Van A", "Axis title", userShapeText: "Note box");
        builder.AddChart("Header chart", "Header axis", host: header);

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [
                (DocxPart.Chart, 0, 0, "Revenue of Nguyen Van A"),
                (DocxPart.Chart, 0, 1, "Axis title"),
                (DocxPart.Chart, 0, 2, "Note box"),
                (DocxPart.Chart, 1, 0, "Header chart"),
                (DocxPart.Chart, 1, 1, "Header axis"),
            ],
            Of(segments, DocxPart.Chart).Select(Summary));
    }

    [Fact]
    public async Task ExtractAsync_SmartArt_ReturnsTheParagraphsOfTheDataPartsAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddSmartArt("Step one", "Step two");
        builder.AddSmartArt("Other graphic");

        var segments = await ExtractAsync(Save(builder));

        // The first paragraph of a data part is the empty one of the document node: it keeps its ordinal.
        Assert.Equal(
            [
                (DocxPart.SmartArt, 0, 1, "Step one"),
                (DocxPart.SmartArt, 0, 2, "Step two"),
                (DocxPart.SmartArt, 1, 1, "Other graphic"),
            ],
            Of(segments, DocxPart.SmartArt).Select(Summary));
    }

    [Fact]
    public async Task ExtractAsync_CustomXml_ReturnsTheNonBlankTextNodesOfEveryPartAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddCustomXml("<?xml version=\"1.0\"?>\n<item xmlns=\"urn:test\" note=\"attribute is not read\">\n  <name>Nguyen Van A</name>\n  <phone>0912345678</phone>\n  <empty>  </empty>\n</item>");
        builder.AddCustomXml("<root><![CDATA[an.nguyen@example.com]]></root>");

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [
                (DocxPart.CustomXml, 0, 0, "Nguyen Van A"),
                (DocxPart.CustomXml, 0, 1, "0912345678"),
                (DocxPart.CustomXml, 1, 0, "an.nguyen@example.com"),
            ],
            Of(segments, DocxPart.CustomXml).Select(Summary));
    }

    [Fact]
    public async Task ExtractAsync_EveryKindOfPart_ComesInTheDocumentedOrderAsync()
    {
        var builder = new DocxTestFileBuilder { GlossaryXml = ParaText("glossary") };
        var header = builder.Header(ParaText("header"));
        builder.Add(ParaText("body"));
        builder.FinalSection(header);
        builder.AddFootnote(1, ParaText("footnote"));
        builder.AddEndnote(1, ParaText("endnote"));
        builder.AddComment(ParaText("comment"));
        builder.AddChart("chart", "axis");
        builder.AddSmartArt("smart");
        builder.AddCustomXml("<x>custom</x>");

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [DocxPart.Body, DocxPart.Header, DocxPart.Footnote, DocxPart.Endnote, DocxPart.Comment, DocxPart.Glossary, DocxPart.Chart, DocxPart.Chart, DocxPart.SmartArt, DocxPart.CustomXml],
            segments.Select(segment => Location(segment).Part));
    }

    [Fact]
    public async Task ExtractAsync_Hyperlink_InAHeader_UsesTheRelationshipsOfThatPartAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(Para("<w:hyperlink r:id=\"{{LINK:mailto:an.nguyen@example.com}}\">" + Run("mail") + "</w:hyperlink>"));
        builder.Add(ParaText("body"));
        builder.FinalSection(header);

        var segments = await ExtractAsync(Save(builder));

        TextSegment target = Assert.Single(Of(segments, DocxContent.HyperlinkTarget));
        Assert.Equal(("mailto:an.nguyen@example.com", DocxPart.Header), (target.Text, Location(target).Part));
    }

    [Fact]
    public async Task ExtractAsync_Paragraphs_AreNumberedFromZeroInEveryStoryAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("h0") + ParaText("h1"));
        builder.Add(ParaText("b0"), ParaText("b1"));
        builder.FinalSection(header);
        builder.AddFootnote(3, ParaText("f0") + ParaText("f1"));

        var segments = await ExtractAsync(Save(builder));

        Assert.Equal(
            [(DocxPart.Body, 0, 0, "b0"), (DocxPart.Body, 0, 1, "b1"), (DocxPart.Header, 0, 0, "h0"), (DocxPart.Header, 0, 1, "h1"), (DocxPart.Footnote, 3, 0, "f0"), (DocxPart.Footnote, 3, 1, "f1")],
            segments.Select(Summary));
    }
}
