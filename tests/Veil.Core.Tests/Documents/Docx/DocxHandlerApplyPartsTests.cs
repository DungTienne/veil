using System.Xml.Linq;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Writing the parts besides the body: headers, footers, notes, comments, glossary, charts, SmartArt, custom XML, OLE objects.</summary>
public sealed class DocxHandlerApplyPartsTests : DocxApplyTestBase
{
    [Fact]
    public async Task ApplyAsync_EveryStory_IsEditedWhereItIsAsync()
    {
        var builder = new DocxTestFileBuilder { GlossaryXml = ParaText("block 0912345678") + Table(TextRow("Head"), TextRow("value 0911111111")) };
        var header = builder.Header(ParaText("head 0912345678"));
        var footer = builder.Footer(ParaText("one") + ParaText("foot 0912345678"), "first");
        builder.Add(ParaText("body"), builder.SectionBreak(header, footer));
        builder.AddFootnote(4, ParaText("note 0912345678"));
        builder.AddFootnote(9, ParaText("other note"));
        builder.AddEndnote(2, ParaText("end 0912345678"));
        builder.AddComment(ParaText("first comment"));
        builder.AddComment(ParaText("second 0912345678"));
        var source = Save(builder);
        var segments = await ExtractAsync(source);
        var phones = segments.Where(segment => segment.Text.Contains("09", StringComparison.Ordinal)).ToList();
        Assert.Equal(7, phones.Count);

        var (output, _) = await ApplyAsync(source, [.. phones.Select(segment => new TextEdit(segment.Location, segment.Text.IndexOf("09", StringComparison.Ordinal), 10, "[P]"))]);

        var after = await ExtractAsync(output);
        Assert.Equal(
            ["body", "head [P]", "one", "foot [P]", "note [P]", "other note", "end [P]", "first comment", "second [P]", "block [P]", "Head", "value [P]"],
            Texts(after));
        Assert.DoesNotContain("09123", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("0911111111", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_HeaderUsedByTwoSections_IsEditedOnceAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("head 0912345678"));
        builder.Add(ParaText("one"), builder.SectionBreak(header), ParaText("two"), builder.SectionBreak(header));
        builder.FinalSection(header);
        var source = Save(builder);
        TextSegment segment = Assert.Single(await ExtractAsync(source), candidate => Location(candidate).Part == DocxPart.Header);

        var (output, _) = await ApplyAsync(source, [Replace(segment, "0912345678", "[P]")]);

        Assert.Equal(["head [P]"], await TextsOfAsync(output, DocxPart.Header));
    }

    [Fact]
    public async Task ApplyAsync_Chart_TextIsEditedCachesAreDroppedAndTheWorkbookIsRemovedAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddChart("Revenue of 0912345678", "Axis", userShapeText: "Box an.nguyen@example.com", cachedCategory: "Cached 0987654321", workbookContent: "WORKBOOK 0912345678");
        var source = Save(builder);
        Assert.Contains("Cached 0987654321", AllText(source.FilePath!), StringComparison.Ordinal);
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(
            source, [Replace(Find(segments, DocxPart.Chart, "Revenue"), "0912345678", "[P]"), Replace(Find(segments, DocxPart.Chart, "Box"), "an.nguyen@example.com", "[E]")]);

        Assert.Equal(["Revenue of [P]", "Axis", "Box [E]"], Texts(Of(await ExtractAsync(output), DocxPart.Chart)));
        string all = AllText(output.FilePath!);
        Assert.DoesNotContain("0987654321", all, StringComparison.Ordinal);
        Assert.DoesNotContain("WORKBOOK", all, StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", all, StringComparison.Ordinal);
        Assert.DoesNotContain("an.nguyen", all, StringComparison.Ordinal);
        Assert.DoesNotContain(EntryNames(output.FilePath!), name => name.Contains("embeddings", StringComparison.Ordinal));
        Assert.DoesNotContain("strCache", all, StringComparison.Ordinal);
        Assert.True(report.HasCharts);
        Assert.Equal(1, report.RemovedChartWorkbooks);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_ChartInAHeader_IsNumberedAfterTheChartsOfTheBodyAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(ParaText("header"));
        builder.Add(ParaText("body"));
        builder.FinalSection(header);
        builder.AddChart("Body chart 0912345678", "Axis");
        builder.AddChart("Header chart 0987654321", "Header axis", host: header);
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.Chart, "Header chart"), "0987654321", "[P]")]);

        Assert.Equal(["Body chart 0912345678", "Axis", "Header chart [P]", "Header axis"], Texts(Of(await ExtractAsync(output), DocxPart.Chart)));
        Assert.True(report.HasCharts);
        Assert.Equal(0, report.RemovedChartWorkbooks);
    }

    [Fact]
    public async Task ApplyAsync_SmartArt_DataAndTheDrawingForOlderReadersAreEditedAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddSmartArt("Lead 0912345678", "Second");
        builder.AddSmartArtDrawing("Lead 0912345678", "Second");
        var source = Save(builder);
        var segments = await ExtractAsync(source);
        Assert.Contains("Lead 0912345678", PackageText(source.FilePath!).Where(entry => entry.Key.Contains("drawing", StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Value).Single(), StringComparison.Ordinal);

        var (output, _) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.SmartArt, "Lead"), "0912345678", "[P]")]);

        Assert.Equal(["Lead [P]", "Second"], Texts(Of(await ExtractAsync(output), DocxPart.SmartArt)));
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.Equal(2, PackageText(output.FilePath!).Values.Count(xml => xml.Contains("Lead [P]", StringComparison.Ordinal)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_CustomXml_TextNodesAreEditedAndThePartStaysValidAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddCustomXml("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<item xmlns=\"urn:test\" note=\"kept\">\n  <name>Nguyen Van A</name>\n  <phone>0912345678 &amp; more</phone>\n  <empty>  </empty>\n</item>");
        builder.AddCustomXml("<root><![CDATA[an.nguyen@example.com]]></root>");
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source, [Replace(Find(segments, DocxPart.CustomXml, "0912"), "0912345678", "[P]"), Replace(Find(segments, DocxPart.CustomXml, "an.nguyen"), "an.nguyen@example.com", "[E]")]);

        Assert.Equal(["Nguyen Van A", "[P] & more", "[E]"], Texts(Of(await ExtractAsync(output), DocxPart.CustomXml)));
        foreach ((string name, string xml) in PackageText(output.FilePath!).Where(entry => entry.Key.StartsWith("customXml/item", StringComparison.Ordinal) && !entry.Key.Contains("Props", StringComparison.Ordinal) && entry.Key.EndsWith(".xml", StringComparison.Ordinal)))
        {
            Assert.NotNull(XDocument.Parse(xml).Root);
            Assert.False(string.IsNullOrEmpty(name));
        }

        Assert.Contains("note=\"kept\"", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_OleObjects_AreRemovedAndThePreviewPicturesStayAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(Para(builder.OleObject("inheader", "HEADER-OBJECT 0987654321")));
        builder.Add(
            ParaText("before"),
            Para(builder.OleObject("sheet", "WORKBOOK-CONTENT 0912345678", asPackage: true)),
            Para(builder.OleObject("blob", "BINARY-CONTENT an.nguyen@example.com")),
            // An object inside text that tracked changes delete goes with the text, and so must its embedded file.
            Para($"<w:del {Revision}>{builder.OleObject("deleted", "DELETED-OBJECT 0901234567")}</w:del>"));
        builder.FinalSection(header);
        var source = Save(builder);
        Assert.Equal(4, EntryNames(source.FilePath!).Count(name => name.Contains("embeddings", StringComparison.Ordinal)));

        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(4, report.RemovedEmbeddedObjects);
        List<string> entries = EntryNames(output.FilePath!);
        Assert.DoesNotContain(entries, name => name.Contains("embeddings", StringComparison.Ordinal));
        string all = AllText(output.FilePath!);
        Assert.DoesNotContain("-CONTENT", all, StringComparison.Ordinal);
        Assert.DoesNotContain("-OBJECT", all, StringComparison.Ordinal);
        Assert.DoesNotContain("OLEObject", all, StringComparison.Ordinal);
        Assert.DoesNotContain("relationships/oleObject", all, StringComparison.Ordinal);

        // The pictures of the three objects that remain stay in the body and the header, each shape still shows its picture.
        Assert.Equal(3, PackageText(output.FilePath!).Values.Sum(xml => xml.Split("<v:imagedata", StringSplitOptions.None).Length - 1));
        Assert.Equal(EntryNames(source.FilePath!).Count(name => name.StartsWith("word/media/", StringComparison.Ordinal)), entries.Count(name => name.StartsWith("word/media/", StringComparison.Ordinal)));
        Assert.Equal(["before"], BodyTexts(await ExtractAsync(output)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_LinkedOleObject_LosesItsExternalTargetAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("before"), Para(builder.LinkedOleObject("linked", "file:///C:/Users/an.nguyen/secret.xlsx")));
        var source = Save(builder);
        Assert.Contains("an.nguyen", PackageText(source.FilePath!)["word/_rels/document.xml.rels"], StringComparison.Ordinal);

        var (output, report) = await ApplyAsync(source, []);

        Assert.Equal(1, report.RemovedEmbeddedObjects);
        Assert.DoesNotContain("an.nguyen", AllText(output.FilePath!), StringComparison.Ordinal);
        Assert.Equal(["before"], BodyTexts(await ExtractAsync(output)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }
}
