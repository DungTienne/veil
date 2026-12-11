using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Metadata;
using Veil.Core.Tests.Documents.Docx;
using Xunit;

namespace Veil.Core.Tests.Metadata;

/// <summary>The streaming rewrite with filters that drop, replace and load: what the format cleaners of a workbook will use.</summary>
public sealed class StreamingPartRewriterTests : DocxExtractTestBase
{
    private const string Xml = "<w:p w:rsidR=\"00AA\"><w:r><w:t xml:space=\"preserve\"> keep </w:t></w:r><w:bookmarkStart w:id=\"1\" w:name=\"secret\"/><w:bookmarkEnd w:id=\"1\"/><w:commentRangeStart w:id=\"3\"/><w:r><w:t>tail</w:t></w:r></w:p>";

    private string Rewrite(StreamFilter filter, out bool changed)
    {
        string path = SaveBody(Xml).FilePath!;
        using var document = WordprocessingDocument.Open(path, true, new OpenSettings { AutoSave = false });
        changed = StreamingPartRewriter.Rewrite(document.MainDocumentPart!, filter, Token);
        document.Dispose();
        return AllBodyText(path);
    }

    private static string AllBodyText(string path)
    {
        using var document = WordprocessingDocument.Open(path, false);
        using var reader = new StreamReader(document.MainDocumentPart!.GetStream(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Rewrite_FilterThatChangesNothing_LeavesThePartAlone()
    {
        string before = AllBodyText(SaveBody(Xml).FilePath!);

        string after = Rewrite(new KeepAllFilter(), out bool changed);

        Assert.False(changed);
        Assert.Equal(before, after);
    }

    [Fact]
    public void Rewrite_DroppedElementsAttributesAndReplacements_AreAppliedAndTheRestIsKept()
    {
        string after = Rewrite(new TestFilter(), out bool changed);

        Assert.True(changed);
        Assert.DoesNotContain("bookmarkStart", after, StringComparison.Ordinal);
        Assert.DoesNotContain("bookmarkEnd", after, StringComparison.Ordinal);
        Assert.DoesNotContain("rsidR", after, StringComparison.Ordinal);
        Assert.Contains("w:id=\"changed\"", after, StringComparison.Ordinal);
        Assert.Contains("<w:t xml:space=\"preserve\"> keep </w:t>", after, StringComparison.Ordinal);
        Assert.Contains("<w:t>tail</w:t>", after, StringComparison.Ordinal);
    }

    [Fact]
    public void Rewrite_UnitThatTheFilterDrops_IsNotWritten()
    {
        string after = Rewrite(new UnitFilter(keep: false), out bool changed);

        Assert.True(changed);
        Assert.DoesNotContain("tail", after, StringComparison.Ordinal);
        Assert.Contains("<w:body", after, StringComparison.Ordinal);
    }

    [Fact]
    public void Rewrite_UnitThatTheFilterKeeps_IsWrittenAsLoaded()
    {
        string after = Rewrite(new UnitFilter(keep: true), out bool changed);

        Assert.True(changed);
        Assert.Contains("tail", after, StringComparison.Ordinal);
    }

    [Fact]
    public void Rewrite_Cancelled_Throws()
    {
        string path = SaveBody([.. Enumerable.Repeat(Xml, 2000)]).FilePath!;
        using var document = WordprocessingDocument.Open(path, true, new OpenSettings { AutoSave = false });
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => StreamingPartRewriter.Rewrite(document.MainDocumentPart!, new KeepAllFilter(), cancelled.Token));
    }

    private sealed class KeepAllFilter : StreamFilter;

    private sealed class TestFilter : StreamFilter
    {
        public override bool DropsElement(string localName, string namespaceUri, IReadOnlyList<OpenXmlAttribute> attributes) => localName is "bookmarkStart" or "bookmarkEnd";

        public override AttributeAction MapAttribute(string elementName, OpenXmlAttribute attribute, out OpenXmlAttribute replacement)
        {
            replacement = attribute;
            if (attribute.LocalName == "rsidR")
            {
                return AttributeAction.Drop;
            }

            if (elementName == "t" || attribute.LocalName != "id")
            {
                return AttributeAction.Keep;
            }

            replacement = new OpenXmlAttribute(attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, "changed");
            return AttributeAction.Replace;
        }
    }

    private sealed class UnitFilter(bool keep) : StreamFilter
    {
        public override bool IsUnit(Type type) => type == typeof(Paragraph);

        public override bool CleanUnit(OpenXmlElement unit)
        {
            MarkChanged();
            return keep;
        }
    }
}
