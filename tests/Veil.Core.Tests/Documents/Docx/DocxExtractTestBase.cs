using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Shared helpers of the docx read tests: a temp folder, files from the builder, and readers of the segments.</summary>
public abstract class DocxExtractTestBase : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-docx-" + Guid.NewGuid().ToString("N"))).FullName;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        // Files can be read-only or open (tests of the source guarantees): clear the attributes first.
        foreach (string file in Directory.EnumerateFiles(_folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    protected string PathOf(string name) => Path.Combine(_folder, name);

    internal DocumentSource Save(DocxTestFileBuilder builder, string name = "letter.docx") =>
        DocumentSource.FromFile(builder.Save(PathOf(name)));

    /// <summary>A document whose body is the given blocks.</summary>
    internal DocumentSource SaveBody(params string[] blocks)
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(blocks);
        return Save(builder);
    }

    protected DocumentSource WriteBytes(byte[] bytes, string name = "broken.docx")
    {
        string path = PathOf(name);
        File.WriteAllBytes(path, bytes);
        return DocumentSource.FromFile(path);
    }

    protected static async Task<List<TextSegment>> ToListAsync(IAsyncEnumerable<TextSegment> segments)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in segments)
        {
            list.Add(segment);
        }

        return list;
    }

    protected static Task<List<TextSegment>> ExtractAsync(DocumentSource source) =>
        ToListAsync(new DocxHandler().ExtractAsync(source, Token));

    protected static DocxLocation Location(TextSegment segment) => Assert.IsType<DocxLocation>(segment.Location);

    /// <summary>The segments of one content kind (paragraph text by default), in order.</summary>
    protected static List<TextSegment> Of(List<TextSegment> segments, DocxContent content = DocxContent.Paragraph) =>
        segments.Where(segment => Location(segment).Content == content).ToList();

    protected static List<TextSegment> Of(List<TextSegment> segments, DocxPart part) =>
        segments.Where(segment => Location(segment).Part == part).ToList();

    protected static string[] Texts(IEnumerable<TextSegment> segments) => [.. segments.Select(segment => segment.Text)];

    /// <summary>The text of every paragraph of the body, in order.</summary>
    protected static string[] BodyTexts(List<TextSegment> segments) =>
        Texts(Of(segments, DocxPart.Body).Where(segment => Location(segment).Content == DocxContent.Paragraph));
}
