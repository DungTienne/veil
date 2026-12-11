using System.Xml.Linq;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Hyperlinks: the relationship of the target, the tooltip, links that are shared or gone.</summary>
public sealed class DocxHandlerApplyLinksTests : DocxApplyTestBase
{
    private const string Mail = "mailto:an.nguyen@example.com";

    private static string Link(string target, string text, string? tooltip = null) =>
        $"<w:hyperlink r:id=\"{{{{LINK:{target}}}}}\"{(tooltip is null ? string.Empty : $" w:tooltip=\"{Escape(tooltip)}\"")}>{Run(text)}</w:hyperlink>";

    private static string Relationships(string path) => PackageText(path)["word/_rels/document.xml.rels"];

    [Fact]
    public async Task ApplyAsync_HyperlinkTarget_IsReplacedInTheRelationshipAsync()
    {
        var source = SaveBody(Para(Run("write: "), Link(Mail, "an.nguyen@example.com")));
        var segments = await ExtractAsync(source);
        TextSegment target = Find(segments, DocxContent.HyperlinkTarget, "an.nguyen");

        var (output, _) = await ApplyAsync(source, [Replace(target, "an.nguyen@example.com", "[EMAIL]"), Replace(Find(segments, DocxPart.Body, "an.nguyen"), "an.nguyen@example.com", "[EMAIL]")]);

        string relationships = Relationships(output.FilePath!);
        Assert.Contains("mailto%3A%5BEMAIL%5D", relationships, StringComparison.Ordinal);
        Assert.DoesNotContain("an.nguyen", AllText(output.FilePath!), StringComparison.Ordinal);
        var after = await ExtractAsync(output);
        // A mailto: target without an address is a plain relative reference: no longer a link that is scanned.\n        Assert.Empty(Of(after, DocxContent.HyperlinkTarget));
        Assert.Equal("write: [EMAIL]", Assert.Single(BodyTexts(after)));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_TargetReplacedByAWholeLabel_BecomesARelativeReferenceAsync()
    {
        var source = SaveBody(Para(Link("https://example.com/profile/0912345678", "my profile")));
        var segments = await ExtractAsync(source);
        TextSegment target = Find(segments, DocxContent.HyperlinkTarget, "profile");

        var (output, _) = await ApplyAsync(source, [new TextEdit(target.Location, 0, target.Text.Length, "[LINK]")]);

        Assert.Contains("Target=\"%5BLINK%5D\"", Relationships(output.FilePath!), StringComparison.Ordinal);
        Assert.Empty(Of(await ExtractAsync(output), DocxContent.HyperlinkTarget));
        Assert.DoesNotContain("0912345678", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_TwoHyperlinksShareARelationship_BothFollowItAsync()
    {
        var source = SaveBody(Para(Link(Mail, "first")), Para(Link(Mail, "second")));
        var segments = await ExtractAsync(source);
        var targets = Of(segments, DocxContent.HyperlinkTarget);
        Assert.Equal(2, targets.Count);

        // Only the first link is edited; the relationship is shared, so the second link points at the new target too.
        var (output, _) = await ApplyAsync(source, [Replace(targets[0], "an.nguyen@example.com", "[EMAIL]")]);

        Assert.Empty(Of(await ExtractAsync(output), DocxContent.HyperlinkTarget));
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XElement relationship = Assert.Single(XDocument.Parse(Relationships(output.FilePath!)).Root!.Elements(), element => (string?)element.Attribute("Target") == "mailto%3A%5BEMAIL%5D");
        Assert.All(BodyXml(output.FilePath!).Descendants(W + "hyperlink"), link => Assert.Equal((string?)relationship.Attribute("Id"), (string?)link.Attribute(r + "id")));
        Assert.DoesNotContain("an.nguyen", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_HyperlinkTooltip_IsEditedAsync()
    {
        var source = SaveBody(Para(Link("https://example.com/x", "see", "Mail an.nguyen@example.com")));
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(Find(segments, DocxContent.HyperlinkTooltip, "an.nguyen"), "an.nguyen@example.com", "[EMAIL]")]);

        Assert.Equal(["Mail [EMAIL]"], Of(await ExtractAsync(output), DocxContent.HyperlinkTooltip).Select(segment => segment.Text));
        Assert.DoesNotContain("an.nguyen", AllText(output.FilePath!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_HyperlinkOfADeletedRow_LeavesNoRelationshipBehindAsync()
    {
        string deletedRow = Row([Cell(Para(Link("mailto:gone.person@example.com", "gone")))], propertiesXml: $"<w:del {Revision}/>");
        var source = SaveBody(ParaText("kept"), Table(TextRow("head"), deletedRow), Para(Link("https://example.com/kept", "kept link")));
        Assert.Contains("gone.person", Relationships(source.FilePath!), StringComparison.Ordinal);

        var (output, _) = await ApplyAsync(source, []);

        string relationships = Relationships(output.FilePath!);
        Assert.DoesNotContain("gone.person", relationships, StringComparison.Ordinal);
        Assert.Contains("https://example.com/kept", relationships, StringComparison.Ordinal);
        Assert.Equal(["https://example.com/kept"], Of(await ExtractAsync(output), DocxContent.HyperlinkTarget).Select(segment => segment.Text));
    }

    [Fact]
    public async Task ApplyAsync_HyperlinkInAHeader_IsEditedInTheRelationshipsOfTheHeaderAsync()
    {
        var builder = new DocxTestFileBuilder();
        var header = builder.Header(Para(Link(Mail, "contact")));
        builder.Add(ParaText("body"), builder.SectionBreak(header));
        var source = Save(builder);
        var segments = await ExtractAsync(source);

        var (output, _) = await ApplyAsync(source, [Replace(Find(segments, DocxContent.HyperlinkTarget, "an.nguyen"), "an.nguyen@example.com", "[EMAIL]")]);

        Assert.Empty(Of(await ExtractAsync(output), DocxContent.HyperlinkTarget));
        Assert.DoesNotContain("an.nguyen", AllText(output.FilePath!), StringComparison.Ordinal);
    }
}
