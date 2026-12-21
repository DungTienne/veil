using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>Shared helpers of the xlsx write tests: a temp folder, apply to a file, and readers of the output package.</summary>
public abstract class XlsxApplyTestBase : IDisposable
{
    protected static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-xlsx-apply-" + Guid.NewGuid().ToString("N"))).FullName;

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

        foreach (string file in Directory.EnumerateFiles(_folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    protected string PathOf(string name) => Path.Combine(_folder, name);

    internal DocumentSource Save(XlsxTestFileBuilder builder, string name = "book.xlsx") =>
        DocumentSource.FromFile(builder.Save(PathOf(name)));

    protected static async Task<List<TextSegment>> ExtractAsync(DocumentSource source)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in new XlsxHandler().ExtractAsync(source, Token))
        {
            list.Add(segment);
        }

        return list;
    }

    protected static XlsxLocation Location(TextSegment segment) => Assert.IsType<XlsxLocation>(segment.Location);

    /// <summary>Applies the edits to a new file and checks that the source did not change.</summary>
    internal async Task<(DocumentSource Output, XlsxApplyReport Report)> ApplyAsync(
        DocumentSource source, IReadOnlyList<TextEdit> edits, XlsxHandler? handler = null, string name = "out.xlsx", RestoreWriteMode? restore = null)
    {
        string path = PathOf(name);
        string before = Hash(source.FilePath!);
        XlsxApplyReport report;
        await using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            report = await (handler ?? new XlsxHandler()).ApplyWithReportAsync(source, stream, edits, cleanup: null, restore, Token);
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

    /// <summary>Finds the only segment of a part whose text contains the given text.</summary>
    protected static TextSegment Find(IEnumerable<TextSegment> segments, XlsxPart part, string containing) =>
        Assert.Single(segments, segment => Location(segment).Part == part && segment.Text.Contains(containing, StringComparison.Ordinal));

    /// <summary>Finds the segment of a cell.</summary>
    protected static TextSegment CellSegment(IEnumerable<TextSegment> segments, string sheet, string cell, XlsxPart part = XlsxPart.Cell) =>
        Assert.Single(segments, segment => Location(segment) is { } location && location.SheetName == sheet && location.Part == part && location.CellReference == cell);

    protected static Dictionary<string, string> PackageText(string path)
    {
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        using ZipArchive zip = ZipFile.OpenRead(path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (entry.FullName.EndsWith(".xml", StringComparison.Ordinal) || entry.FullName.EndsWith(".rels", StringComparison.Ordinal) || entry.FullName.EndsWith(".vml", StringComparison.Ordinal))
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                parts[entry.FullName] = reader.ReadToEnd();
            }
        }

        return parts;
    }

    protected static string AllText(string path) => string.Join("\n", PackageText(path).Values);

    protected static List<string> EntryNames(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    protected static XDocument SheetXml(string path, string sheetName)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        WorkbookPart workbook = document.WorkbookPart!;
        Sheet sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().First(candidate => candidate.Name == sheetName);
        var part = (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!);
        using Stream stream = part.GetStream();
        return XDocument.Load(stream);
    }

    protected static XElement CellElement(XDocument sheet, string reference) =>
        sheet.Descendants(Main + "c").Single(cell => (string?)cell.Attribute("r") == reference);

    protected static List<string> ValidationErrors(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        return [.. new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document).Select(error => $"{error.Path?.PartUri}|{error.Path?.XPath}|{error.Description}")];
    }

    /// <summary>The output must not have validation errors that the source did not have.</summary>
    protected static void AssertNoNewValidationErrors(string sourcePath, string outputPath)
    {
        var known = new HashSet<string>(ValidationErrors(sourcePath));
        List<string> added = [.. ValidationErrors(outputPath).Where(error => !known.Contains(error))];
        Assert.True(added.Count == 0, string.Join(Environment.NewLine, added));
    }
}
