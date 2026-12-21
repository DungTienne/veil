using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Shared helpers of the docx write tests: apply to a file, and readers of the output package.</summary>
public abstract class DocxApplyTestBase : DocxExtractTestBase
{
    protected static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>Attributes of a tracked change.</summary>
    protected const string Revision = "w:id=\"1\" w:author=\"Test Author\" w:date=\"2024-01-01T00:00:00Z\"";

    /// <summary>Inserted runs.</summary>
    protected static string Inserted(string inner) => $"<w:ins {Revision}>{inner}</w:ins>";

    /// <summary>A run deleted with tracked changes.</summary>
    protected static string Deleted(string text) =>
        $"<w:del {Revision}><w:r><w:delText xml:space=\"preserve\">{DocxTestFileBuilder.Escape(text)}</w:delText></w:r></w:del>";

    /// <summary>Applies the edits to a new file and checks that the source did not change.</summary>
    internal async Task<(DocumentSource Output, DocxApplyReport Report)> ApplyAsync(
        DocumentSource source, IReadOnlyList<TextEdit> edits, string name = "out.docx", bool restore = false)
    {
        string path = PathOf(name);
        string before = Hash(source.FilePath!);
        DocxApplyReport report;
        await using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new DocxHandler().ApplyWithReportAsync(source, stream, edits, restore ? RestoreWriteMode.Default : null, Token);
        }

        Assert.Equal(before, Hash(source.FilePath!));
        return (DocumentSource.FromFile(path), report);
    }

    protected static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Builds an edit that replaces the first occurrence of <paramref name="find"/> in the segment.</summary>
    protected static TextEdit Replace(TextSegment segment, string find, string replacement)
    {
        int start = segment.Text.IndexOf(find, StringComparison.Ordinal);
        Assert.True(start >= 0, "The text to replace is not in the segment.");
        return new TextEdit(segment.Location, start, find.Length, replacement);
    }

    /// <summary>The only segment of a kind of content whose text contains the given text.</summary>
    protected static TextSegment Find(IEnumerable<TextSegment> segments, DocxContent content, string containing) =>
        Assert.Single(segments, segment => Location(segment).Content == content && segment.Text.Contains(containing, StringComparison.Ordinal));

    /// <summary>The only paragraph segment of a part whose text contains the given text.</summary>
    protected static TextSegment Find(IEnumerable<TextSegment> segments, DocxPart part, string containing) =>
        Assert.Single(
            segments,
            segment => Location(segment).Part == part && Location(segment).Content == DocxContent.Paragraph && segment.Text.Contains(containing, StringComparison.Ordinal));

    /// <summary>The text of the paragraphs of a part after the edits, read back from the output file.</summary>
    protected static async Task<string[]> TextsOfAsync(DocumentSource output, DocxPart part) =>
        Texts(Of(await ExtractAsync(output), part).Where(segment => Location(segment).Content == DocxContent.Paragraph));

    /// <summary>The XML of every text part of a package, by entry name.</summary>
    protected static Dictionary<string, string> PackageText(string path)
    {
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (entry.FullName.EndsWith(".xml", StringComparison.Ordinal) || entry.FullName.EndsWith(".rels", StringComparison.Ordinal)
                || entry.FullName.EndsWith(".vml", StringComparison.Ordinal))
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                parts[entry.FullName] = reader.ReadToEnd();
            }
        }

        return parts;
    }

    /// <summary>Every entry of the package as text (binary parts too, as they are, which is enough to look for a value).</summary>
    protected static string AllText(string path)
    {
        var builder = new StringBuilder();
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            builder.Append(reader.ReadToEnd()).Append('\n');
        }

        return builder.ToString();
    }

    protected static List<string> EntryNames(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    protected static XDocument BodyXml(string path) => XDocument.Parse(PackageText(path)["word/document.xml"]);

    protected static XElement[] Paragraphs(XDocument document) => [.. document.Descendants(W + "p")];

    /// <summary>The text of the w:t nodes of an element.</summary>
    protected static string RunText(XElement element) => string.Concat(element.Descendants(W + "t").Select(node => node.Value));

    protected static List<string> ValidationErrors(string path)
    {
        using var document = WordprocessingDocument.Open(path, false);
        return [.. new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document).Select(error => $"{error.Path?.PartUri}|{error.Path?.XPath}|{error.Description}")];
    }

    /// <summary>The output must not have validation errors that the source did not have.</summary>
    protected static void AssertNoNewValidationErrors(string sourcePath, string outputPath)
    {
        var known = new HashSet<string>(ValidationErrors(sourcePath));
        List<string> added = [.. ValidationErrors(outputPath).Where(error => !known.Contains(error))];
        Assert.True(added.Count == 0, string.Join(Environment.NewLine, added));
    }

    /// <summary>Edits that redact every finding of the default profile, as the batch run would build them.</summary>
    protected static List<TextEdit> BuildDefaultEdits(IEnumerable<TextSegment> segments, out Scanner scanner, out PseudonymMap map)
    {
        Profile profile = DefaultProfile.Create("test");
        scanner = new Scanner(profile);
        var editBuilder = new EditBuilder(profile);
        map = new PseudonymMap();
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
}
