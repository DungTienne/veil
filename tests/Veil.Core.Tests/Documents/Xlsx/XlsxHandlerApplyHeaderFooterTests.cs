using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>End to end for the header and footer strings: sections, codes kept, no text of a code scanned.</summary>
public sealed class XlsxHandlerApplyHeaderFooterTests : XlsxApplyTestBase
{
    private const string Header = "&amp;LHotline 0912 345 678&amp;R&amp;Bcskh@&amp;Bexample.com";
    private static readonly Profile _defaultProfile = DefaultProfile.Create("test");

    private static List<TextEdit> BuildEdits(IEnumerable<TextSegment> segments)
    {
        var scanner = new Scanner(_defaultProfile);
        var editBuilder = new EditBuilder(_defaultProfile);
        var map = new PseudonymMap();
        var edits = new List<TextEdit>();
        foreach (TextSegment segment in segments)
        {
            foreach (Finding finding in scanner.Scan(segment, map.IsGenerated).Findings)
            {
                edits.Add(editBuilder.Build(finding, map));
            }
        }

        return edits;
    }

    private DocumentSource SourceWith(string headerFooterXml)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet("Data");
        sheet.AddRow(1, builder.Shared("A1", "x"));
        sheet.HeaderFooterXml = headerFooterXml;
        return Save(builder);
    }

    [Fact]
    public async Task ExtractAsync_HeaderWithCodes_FindsTheValuesInTheirSectionsWithoutTheCodesAsync()
    {
        var segments = await ExtractAsync(SourceWith($"<oddHeader>{Header}</oddHeader>"));

        var parts = segments.Where(segment => Location(segment).Part == XlsxPart.HeaderFooter).ToList();
        Assert.Equal([("Hotline 0912 345 678", 0), ("cskh@example.com", 2)], parts.Select(segment => (segment.Text, Location(segment).Index)));
        var findings = new Scanner(_defaultProfile).Scan(parts[1]).Findings;
        Finding email = Assert.Single(findings);
        Assert.Equal(FindingKind.Email, email.Kind);
        Assert.Equal("cskh@example.com", email.Value);
    }

    [Fact]
    public async Task ApplyAsync_HeaderWithCodes_KeepsTheCodesAndLeavesNothingToFindAsync()
    {
        DocumentSource source = SourceWith($"<oddHeader>{Header}</oddHeader><oddFooter>&amp;Lcskh@example.com&amp;CPage &amp;P</oddFooter>");
        var segments = await ExtractAsync(source);
        List<TextEdit> edits = BuildEdits(segments);
        Assert.Equal(3, edits.Count);

        var (output, _) = await ApplyAsync(source, edits);

        XElement headerFooter = SheetXml(output.FilePath!, "Data").Descendants(Main + "headerFooter").Single();
        string header = headerFooter.Element(Main + "oddHeader")!.Value;
        Assert.StartsWith("&LHotline ", header, StringComparison.Ordinal);
        Assert.Contains("&R&B", header, StringComparison.Ordinal);
        Assert.EndsWith("&B", header, StringComparison.Ordinal);
        string footer = headerFooter.Element(Main + "oddFooter")!.Value;
        Assert.StartsWith("&L", footer, StringComparison.Ordinal);
        Assert.EndsWith("&CPage &P", footer, StringComparison.Ordinal);
        string allText = AllText(output.FilePath!);
        Assert.DoesNotContain("0912", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("cskh@", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", allText, StringComparison.Ordinal);

        var after = await ExtractAsync(output);
        var scanner = new Scanner(_defaultProfile);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment).Findings));
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_NoEdits_KeepsTheHeaderFooterStringsAsTheyWereAsync()
    {
        DocumentSource source = SourceWith($"<oddHeader>{Header}</oddHeader><evenFooter>&amp;\"Arial,Bold\"&amp;12&amp;K01+000Tom &amp;&amp; Jerry &amp;P</evenFooter>");

        var (output, _) = await ApplyAsync(source, []);

        XElement headerFooter = SheetXml(output.FilePath!, "Data").Descendants(Main + "headerFooter").Single();
        Assert.Equal("&LHotline 0912 345 678&R&Bcskh@&Bexample.com", headerFooter.Element(Main + "oddHeader")!.Value);
        Assert.Equal("&\"Arial,Bold\"&12&K01+000Tom && Jerry &P", headerFooter.Element(Main + "evenFooter")!.Value);
    }

    [Fact]
    public async Task ApplyAsync_EditOfASectionWithNoText_ThrowsArgumentExceptionAsync()
    {
        DocumentSource source = SourceWith("<oddHeader>&amp;CCenter 0912 345 678</oddHeader>");
        var segments = await ExtractAsync(source);
        XlsxLocation center = Location(Assert.Single(segments, segment => Location(segment).Part == XlsxPart.HeaderFooter));
        Assert.Equal(1, center.Index);

        // The old convention (index = slot) would have been 0: now it is the left section, which has no text.
        await Assert.ThrowsAsync<ArgumentException>(() => ApplyAsync(source, [new TextEdit(center with { Index = 0 }, 0, 1, "x")]));
        await Assert.ThrowsAsync<ArgumentException>(() => ApplyAsync(source, [new TextEdit(center with { Index = 4 }, 0, 1, "x")]));
    }
}
