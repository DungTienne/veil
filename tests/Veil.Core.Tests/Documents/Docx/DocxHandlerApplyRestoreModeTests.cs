using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>
/// Writing as a restore of an AI file (plan 24, decision 15): only the text of the codes changes. The embedded objects, the charts
/// with their caches and embedded workbooks, the Fallback branches of compatibility blocks and the tracked changes stay; the copies
/// of an edited text get the same replacement. The export, which cleans all of these, is covered by the other apply tests. All data
/// is fake. The tracked changes themselves are covered by <see cref="DocxHandlerApplyKeepRevisionsTests"/>.
/// </summary>
public sealed class DocxHandlerApplyRestoreModeTests : DocxApplyTestBase
{
    private static readonly XNamespace _mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    [Fact]
    public async Task ApplyAsync_RestoreWithOleObjects_KeepsTheObjectsTheirFilesAndTheirRelationshipsAsync()
    {
        var builder = new DocxTestFileBuilder();
        DocxTestFileBuilder.HeaderFooterSpec header = builder.Header(Para(builder.OleObject("inheader", "HEADER-OBJECT 0987654321")));
        builder.Add(
            ParaText("Gọi [SĐT_001] nhé"),
            Para(builder.OleObject("sheet", "WORKBOOK-CONTENT 0912345678", asPackage: true)),
            Para(builder.OleObject("blob", "BINARY-CONTENT an.nguyen@example.com")),
            Para($"<w:del {Revision}>{builder.OleObject("deleted", "DELETED-OBJECT 0901234567")}</w:del>"));
        builder.FinalSection(header);
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(source, [Replace(Find(segments, DocxPart.Body, "[SĐT_001]"), "[SĐT_001]", "0912345678")], restore: true);

        Assert.Equal(0, report.RemovedEmbeddedObjects);
        Assert.Equal(EntryNames(source.FilePath!).Order(StringComparer.Ordinal), EntryNames(output.FilePath!).Order(StringComparer.Ordinal));
        Assert.Equal(4, EntryNames(output.FilePath!).Count(name => name.Contains("embeddings", StringComparison.Ordinal)));
        string all = AllText(output.FilePath!);
        Assert.Contains("HEADER-OBJECT", all, StringComparison.Ordinal);
        Assert.Contains("WORKBOOK-CONTENT", all, StringComparison.Ordinal);
        Assert.Equal(4, PackageText(output.FilePath!).Values.Sum(xml => xml.Split("<o:OLEObject", StringSplitOptions.None).Length - 1));
        Assert.Contains("relationships/oleObject", all, StringComparison.Ordinal);
        Assert.Contains("Gọi 0912345678 nhé", Texts(Of(await ExtractAsync(output), DocxContent.Paragraph)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithALinkedObject_KeepsItsExternalTargetAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("before"), Para(builder.LinkedOleObject("linked", "file:///C:/Users/an.nguyen/secret.xlsx")));
        DocumentSource source = Save(builder);

        var (output, report) = await ApplyAsync(source, [], restore: true);

        Assert.Equal(0, report.RemovedEmbeddedObjects);
        Assert.Contains("an.nguyen", PackageText(output.FilePath!)["word/_rels/document.xml.rels"], StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithAChart_ReplacesTheTextAndKeepsTheCachesAndTheWorkbookAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddChart("Revenue of [SĐT_001]", "Axis", userShapeText: "Box [EMAIL_001]", cachedCategory: "Cached [SĐT_002]", workbookContent: "WORKBOOK [SĐT_001]");
        DocumentSource source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, report) = await ApplyAsync(
            source,
            [Replace(Find(segments, DocxPart.Chart, "Revenue"), "[SĐT_001]", "0912345678"), Replace(Find(segments, DocxPart.Chart, "Box"), "[EMAIL_001]", "an@example.com")],
            restore: true);

        Assert.Equal(["Revenue of 0912345678", "Axis", "Box an@example.com"], Texts(Of(await ExtractAsync(output), DocxPart.Chart)));
        Assert.True(report.HasCharts);
        Assert.Equal(0, report.RemovedChartWorkbooks);

        // The value cache and the embedded workbook are the ones of the AI file; nothing was cleared.
        string all = AllText(output.FilePath!);
        Assert.Contains("strCache", all, StringComparison.Ordinal);
        Assert.Contains("Cached [SĐT_002]", all, StringComparison.Ordinal);
        Assert.Contains("WORKBOOK [SĐT_001]", all, StringComparison.Ordinal);
        Assert.Equal(EntryNames(source.FilePath!).Order(StringComparer.Ordinal), EntryNames(output.FilePath!).Order(StringComparer.Ordinal));
        Assert.Contains("externalData", all, StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithATextBox_GivesTheFallbackTheSameReplacementAndKeepsItsMarkupAsync()
    {
        DocumentSource source = SaveBody(Para(Run("holder"), TextBox(1, ParaText("box [SĐT_001]") + ParaText("second"), "picture of [EMAIL_001]")));
        var segments = await ExtractAsync(source);
        XElement before = BodyXml(source.FilePath!).Descendants(_mc + "Fallback").Single();

        var (output, _) = await ApplyAsync(
            source,
            [Replace(Find(segments, DocxPart.Body, "box [SĐT"), "[SĐT_001]", "0912345678"), Replace(Find(segments, DocxContent.AltDescription, "[EMAIL"), "[EMAIL_001]", "an@example.com")],
            restore: true);

        XDocument document = BodyXml(output.FilePath!);
        XElement choice = document.Descendants(_mc + "Choice").Single();
        XElement fallback = document.Descendants(_mc + "Fallback").Single();
        Assert.Equal(["box 0912345678", "second"], choice.Descendants(W + "txbxContent").Single().Descendants(W + "p").Select(RunText));
        Assert.Equal(["box 0912345678", "second"], fallback.Descendants(W + "txbxContent").Single().Descendants(W + "p").Select(RunText));

        // The Fallback is the same markup as before, with the text replaced.
        Assert.Equal(
            before.Descendants().Select(element => element.Name).ToList(),
            fallback.Descendants().Select(element => element.Name).ToList());
        string all = AllText(output.FilePath!);
        Assert.DoesNotContain("[SĐT_001]", all, StringComparison.Ordinal);
        Assert.DoesNotContain("[EMAIL_001]", all, StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithACompatibilityBlockBetweenParagraphs_KeepsTheFallbackWithTheReplacementAsync()
    {
        string block = "<mc:AlternateContent><mc:Choice Requires=\"wps\">" + ParaText("choice [SĐT_001]") + "</mc:Choice><mc:Fallback>" + ParaText("choice [SĐT_001]") + "</mc:Fallback></mc:AlternateContent>";
        DocumentSource source = SaveBody(ParaText("one"), block, ParaText("two [SĐT_001]"));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(
            source,
            [Replace(Find(segments, DocxPart.Body, "choice"), "[SĐT_001]", "0912345678"), Replace(Find(segments, DocxPart.Body, "two"), "[SĐT_001]", "0912345678")],
            restore: true);

        XDocument document = BodyXml(output.FilePath!);
        Assert.Equal("choice 0912345678", RunText(document.Descendants(_mc + "Choice").Single()));
        Assert.Equal("choice 0912345678", RunText(document.Descendants(_mc + "Fallback").Single()));
        Assert.Equal(["one", "choice 0912345678", "two 0912345678"], BodyTexts(await ExtractAsync(output)));
        Assert.DoesNotContain("[SĐT_001]", AllText(output.FilePath!), StringComparison.Ordinal);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_RestoreWithMoveMarkersBetweenParagraphs_KeepsThemAsync()
    {
        string from = $"<w:moveFromRangeStart w:id=\"1\" w:name=\"m\"/><w:p><w:moveFrom {Revision}><w:r><w:t>moved [SĐT_001]</w:t></w:r></w:moveFrom></w:p><w:moveFromRangeEnd w:id=\"1\"/>";
        string to = $"<w:moveToRangeStart w:id=\"2\" w:name=\"m\"/><w:p><w:moveTo {Revision}><w:r><w:t>moved [SĐT_001]</w:t></w:r></w:moveTo></w:p><w:moveToRangeEnd w:id=\"2\"/>";
        DocumentSource source = SaveBody(ParaText("one"), from, to, ParaText("two"));
        var segments = await ExtractAsync(source);
        TextSegment deleted = Find(segments, DocxContent.DeletedText, "moved");

        var (output, _) = await ApplyAsync(
            source,
            [Replace(Find(segments, DocxPart.Body, "moved"), "[SĐT_001]", "0912345678"), Replace(deleted, "[SĐT_001]", "0912345678")],
            restore: true);

        XDocument document = BodyXml(output.FilePath!);
        string[] markers = [.. document.Descendants().Where(e => e.Name.Namespace == W && e.Name.LocalName.StartsWith("move", StringComparison.Ordinal) && e.Name.LocalName.Contains("Range", StringComparison.Ordinal)).Select(e => e.Name.LocalName).Order(StringComparer.Ordinal)];
        Assert.Equal(["moveFromRangeEnd", "moveFromRangeStart", "moveToRangeEnd", "moveToRangeStart"], markers);
        Assert.Equal(["one", "moved 0912345678", "two"], BodyTexts(await ExtractAsync(output)));
        Assert.Contains("moved 0912345678", Texts(Of(await ExtractAsync(output), DocxContent.DeletedText)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }
}
