using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

/// <summary>Shared helpers of the .xls tests: a temp folder, conversion of a fixture, and readers of an .xlsx package.</summary>
public abstract class XlsTestBase : IDisposable
{
    protected static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-xls-" + Guid.NewGuid().ToString("N"))).FullName;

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

    /// <summary>Copies a fixture into the temp folder (so a test can lock or damage the copy).</summary>
    protected string CopyFixture(string name, string? copyName = null)
    {
        string path = PathOf(copyName ?? name);
        File.Copy(XlsFixtures.Path(name), path);
        return path;
    }

    protected static DocumentSource Fixture(string name) => DocumentSource.FromFile(XlsFixtures.Path(name));

    protected static byte[] ConvertFixture(string name)
    {
        using FileStream file = XlsFixtures.Open(name);
        using MemoryStream converted = XlsToXlsxConverter.Convert(file, Token);
        return converted.ToArray();
    }

    protected static async Task<List<TextSegment>> ExtractAsync(DocumentSource source)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in new XlsHandler().ExtractAsync(source, Token))
        {
            list.Add(segment);
        }

        return list;
    }

    protected static XlsxLocation Location(TextSegment segment) => Assert.IsType<XlsxLocation>(segment.Location);

    protected static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    protected static XDocument SheetXml(byte[] xlsx, string sheetName)
    {
        using var stream = new MemoryStream(xlsx);
        using var document = SpreadsheetDocument.Open(stream, false);
        WorkbookPart workbook = document.WorkbookPart!;
        Sheet sheet = workbook.Workbook!.Sheets!.Elements<Sheet>().First(candidate => candidate.Name == sheetName);
        var part = (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!);
        using Stream partStream = part.GetStream();
        return XDocument.Load(partStream);
    }

    protected static XDocument WorkbookXml(byte[] xlsx) => ZipPartXml(xlsx, "xl/workbook.xml");

    protected static XDocument StylesXml(byte[] xlsx) => ZipPartXml(xlsx, "xl/styles.xml");

    protected static XDocument ZipPartXml(byte[] xlsx, string entryName)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.GetEntry(entryName) ?? throw new InvalidOperationException($"No part {entryName}.");
        using Stream stream = entry.Open();
        return XDocument.Load(stream);
    }

    protected static List<string> EntryNames(byte[] xlsx)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    /// <summary>The raw text of every shared string (as stored: an escape such as <c>_x0001_</c> is not decoded).</summary>
    protected static List<string> SharedStrings(byte[] xlsx) =>
        [.. ZipPartXml(xlsx, "xl/sharedStrings.xml").Root!.Elements(Main + "si").Select(item => string.Concat(item.Descendants(Main + "t").Select(text => text.Value)))];

    protected static XElement CellElement(XDocument sheet, string reference) =>
        sheet.Descendants(Main + "c").Single(cell => (string?)cell.Attribute("r") == reference);

    protected static XElement? FindCell(XDocument sheet, string reference) =>
        sheet.Descendants(Main + "c").SingleOrDefault(cell => (string?)cell.Attribute("r") == reference);

    protected static string CellValue(XElement cell) => cell.Element(Main + "v")!.Value;

    /// <summary>The text of a shared-string cell.</summary>
    protected static string CellString(byte[] xlsx, XDocument sheet, string reference)
    {
        XElement cell = CellElement(sheet, reference);
        Assert.Equal("s", (string?)cell.Attribute("t"));
        return SharedStrings(xlsx)[int.Parse(CellValue(cell), System.Globalization.CultureInfo.InvariantCulture)];
    }

    /// <summary>The <c>xf</c> of the style of a cell, or null for the default style.</summary>
    protected static XElement? StyleOf(byte[] xlsx, XDocument sheet, string reference)
    {
        string? style = (string?)CellElement(sheet, reference).Attribute("s");
        if (style is null)
        {
            return null;
        }

        return StylesXml(xlsx).Root!.Element(Main + "cellXfs")!.Elements(Main + "xf").ElementAt(int.Parse(style, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The format code of a custom number format id.</summary>
    protected static string FormatCode(byte[] xlsx, XElement style)
    {
        string id = (string)style.Attribute("numFmtId")!;
        return (string)StylesXml(xlsx).Root!.Element(Main + "numFmts")!.Elements(Main + "numFmt").Single(format => (string?)format.Attribute("numFmtId") == id).Attribute("formatCode")!;
    }

    protected static List<string> ValidationErrors(byte[] xlsx)
    {
        using var stream = new MemoryStream(xlsx);
        using var document = SpreadsheetDocument.Open(stream, false);
        return [.. new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document).Select(error => $"{error.Path?.PartUri}|{error.Path?.XPath}|{error.Description}")];
    }

    protected static List<string> ValidationErrors(string path) => ValidationErrors(File.ReadAllBytes(path));

    /// <summary>The text of every XML part of the package, by name.</summary>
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
}
