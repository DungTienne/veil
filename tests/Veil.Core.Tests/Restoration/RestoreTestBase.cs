using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Veil.Core.Tests.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// The helpers of the restore tests: a temp folder, an export with a recovery key (the way the app makes the files an AI gets),
/// edits of a package (the way an AI changes a file), and readers of the output. All data is fake.
/// </summary>
public abstract class RestoreTestBase : IDisposable
{
    protected static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    protected static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-restore-" + Guid.NewGuid().ToString("N"))).FullName;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Two files and two sheets at a time, whatever the machine.</summary>
    protected static BatchOptions Parallel => new(2, 2);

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

        foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    protected string PathOf(string relative)
    {
        string path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    protected IEnumerable<string> TemporaryFiles() => Directory.EnumerateFiles(_folder, "~veil-*", SearchOption.AllDirectories);

    protected static IDocumentHandler[] Handlers() => [new DocxHandler(), new XlsxHandler(), new XlsHandler()];

    protected static RestoreService CreateService(Microsoft.Extensions.Logging.ILogger<RestoreService>? logger = null) => new(Handlers(), logger);

    protected static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>
    /// Scans the files with the default profile, exports every finding with a recovery key, and returns the files and the key. The
    /// comments stay in the clean files, so that a restore can be tested on them.
    /// </summary>
    protected async Task<(IReadOnlyList<FileExportResult> Files, RecoveryKey Key)> ExportWithKeyAsync(params string[] sources)
    {
        ScanJob job = await new BatchRunner(Handlers()).ScanAsync(sources, PipelineTestData.Default(), new BatchOptions(2), ct: Token);
        var options = new ExportOptions(OutputFolderMode.Custom, PathOf("clean"), "_cleaned", MetadataOptions.Default with { Comments = false }, Verify: true, MaxParallelFiles: 2) { EnableRecovery = true };
        var request = new ExportRequest(job, [.. job.Files.Select(file => new FileExportItem(file, file.Findings))], options);
        ExportResult result = await new ApplyService(Handlers(), new MetadataCleaner()).ExportAsync(request, null, Token);
        Assert.All(result.Files, file => Assert.Equal(FileExportStatus.Exported, file.Status));
        return (result.Files, Assert.IsType<RecoveryKey>(result.RecoveryKey));
    }

    /// <summary>Gets the pseudonym of an original value, as the key has it.</summary>
    protected static string CodeOf(RecoveryKey key, string original) =>
        Assert.Single(key.Entries, entry => entry.Value.Original == original).Key;

    /// <summary>Copies a clean file to the place where "the AI file" lives.</summary>
    protected string CopyAsAiFile(string cleanFile, string relative)
    {
        string path = PathOf(relative);
        File.Copy(cleanFile, path);
        return path;
    }

    /// <summary>Changes an XML part of a package in place, the way an AI that writes a file would.</summary>
    protected static void EditPart(string path, string partName, Action<XDocument> edit)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update);
        ZipArchiveEntry entry = zip.GetEntry(partName) ?? throw new InvalidOperationException($"No part {partName}.");
        XDocument document;
        using (Stream stream = entry.Open())
        {
            document = XDocument.Load(stream);
        }

        edit(document);
        entry.Delete();
        using Stream output = zip.CreateEntry(partName).Open();
        document.Save(output);
    }

    protected static string FindPart(string path, string prefix)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return zip.Entries.Select(entry => entry.FullName).Single(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
    }

    protected static XDocument ReadPart(string path, string partName)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        using Stream stream = (zip.GetEntry(partName) ?? throw new InvalidOperationException($"No part {partName}.")).Open();
        return XDocument.Load(stream);
    }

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

    /// <summary>The text of every segment a handler reads from a file, in order.</summary>
    protected static async Task<List<TextSegment>> ExtractAsync(string path)
    {
        DocumentSource source = DocumentSource.FromFile(path);
        IDocumentHandler handler = Handlers().Single(candidate => candidate.Type == source.Type);
        var segments = new List<TextSegment>();
        await foreach (TextSegment segment in handler.ExtractAsync(source, Token))
        {
            segments.Add(segment);
        }

        return segments;
    }

    protected static async Task<List<string>> TextsAsync(string path) => [.. (await ExtractAsync(path)).Select(segment => segment.Text)];

    /// <summary>The formatting of every paragraph of a Word part: its properties and the properties of each run, without the text.</summary>
    protected static List<string> ParagraphFormats(XDocument document) =>
        [.. document.Descendants(W + "p").Select(paragraph => string.Join(
            "|",
            new[] { paragraph.Element(W + "pPr")?.ToString(SaveOptions.DisableFormatting) ?? string.Empty }
                .Concat(paragraph.Elements(W + "r").Select(run => run.Element(W + "rPr")?.ToString(SaveOptions.DisableFormatting) ?? "-"))))];

    protected static XElement Run(string text, XElement? properties = null)
    {
        var run = new XElement(W + "r");
        if (properties is not null)
        {
            run.Add(properties);
        }

        run.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text));
        return run;
    }

    protected static XElement RunProperties(params XElement[] children) => new(W + "rPr", children);

    protected static XElement Bold() => new(W + "b");

    protected static XElement Italic() => new(W + "i");

    protected static XElement Underline() => new(W + "u", new XAttribute(W + "val", "single"));

    protected static XElement Color(string rgb) => new(W + "color", new XAttribute(W + "val", rgb));
}
