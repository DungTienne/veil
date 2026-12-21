using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Redaction;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;
using static Veil.Core.Tests.Metadata.MetadataDocxFixture;
using static Veil.Core.Tests.Metadata.MetadataXlsxFixture;

namespace Veil.Core.Tests.Metadata;

/// <summary>What the metadata cleaner removes from a workbook, option by option.</summary>
public sealed partial class XlsxMetadataCleanerTests : XlsxApplyTestBase
{
    private static readonly string[] _secrets = [Title, Keywords, Company, Manager, ThumbnailMarker];
    private static readonly XNamespace _threaded = "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments";

    private static MetadataOptions Only(bool enabled = true, bool authors = false, bool companyManager = false, bool comments = false, bool customProperties = false, bool unhide = false) =>
        new(enabled, authors, companyManager, comments, customProperties, unhide);

    [GeneratedRegex("<(?:x:)?(?:row|col)\\b[^>]*\\bhidden=")]
    private static partial Regex HiddenRowOrColumn();

    private string CreateSource() => MetadataXlsxFixture.Create(PathOf("source.xlsx"));

    private async Task<(string Path, MetadataReport Report)> CleanCopyAsync(string source, MetadataOptions options, DocumentType type = DocumentType.Xlsx, string name = "clean.xlsx")
    {
        string path = PathOf(name);
        File.Copy(source, path, overwrite: true);
        MetadataReport report;
        await using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new MetadataCleaner().CleanAsync(stream, type, options, Token);
            Assert.Equal(0, stream.Position);
        }

        return (path, report);
    }

    // Every entry of the package, including the core properties (a .psmdcp file), which the base class does not read.
    private static string FullText(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return string.Join("\n", zip.Entries.Select(entry =>
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }));
    }

    private static string[] SheetStates(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        return [.. document.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>().Select(sheet => sheet.State?.InnerText ?? "visible")];
    }

    private static XElement[] Elements(string path, string sheetName, string localName) =>
        [.. SheetXml(path, sheetName).Descendants().Where(element => element.Name.LocalName == localName)];

    [Fact]
    public async Task CleanAsync_DefaultOptions_RemovesTheHiddenInformationAndCountsItAsync()
    {
        string source = CreateSource();
        string before = FullText(source);
        Assert.All([.. Names, AbsolutePath, OldCellValue, PrinterName, .. _secrets], secret => Assert.Contains(secret, before, StringComparison.Ordinal));

        (string path, MetadataReport report) = await CleanCopyAsync(source, MetadataOptions.Default);

        string after = FullText(path);
        Assert.All([.. Names, AbsolutePath, OldCellValue, PrinterName, .. _secrets, NoteText, HyperlinkBase], secret => Assert.DoesNotContain(secret, after, StringComparison.Ordinal));
        Assert.Contains(CustomValue, after, StringComparison.Ordinal);

        List<string> entries = EntryNames(path);
        Assert.DoesNotContain(entries, name => name.Contains("revisions", StringComparison.Ordinal) || name.Contains("printerSettings", StringComparison.Ordinal) || name.Contains("persons", StringComparison.Ordinal) || name.Contains("threadedComments", StringComparison.Ordinal));
        Assert.DoesNotContain(entries, name => name.Contains("comments", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(3, report.Count(MetadataCategory.Authors));
        Assert.Equal(2, report.Count(MetadataCategory.CompanyManager));
        Assert.Equal(5 + 2 + 1, report.Count(MetadataCategory.Comments));
        Assert.Equal(1, report.Count(MetadataCategory.Thumbnail));
        Assert.Equal(3, report.Count(MetadataCategory.RevisionLog));
        Assert.Equal(2, report.Count(MetadataCategory.DocumentInfo));
        Assert.Equal(1 + 1 + 2, report.Count(MetadataCategory.Paths));
        Assert.Equal(3 + 1, report.Count(MetadataCategory.DatesAndHistory));
        Assert.Equal(0, report.Count(MetadataCategory.HiddenSheets));
        Assert.Equal(0, report.Count(MetadataCategory.CustomProperties));
    }

    [Fact]
    public async Task CleanAsync_MasterSwitchOff_RemovesOnlyThePreviewPictureAndTheRevisionLogAsync()
    {
        string source = CreateSource();

        (string path, MetadataReport report) = await CleanCopyAsync(source, new MetadataOptions(Enabled: false, UnhideSheets: true));

        Assert.Equal(1 + 3, report.Total);
        Assert.Equal(1, report.Count(MetadataCategory.Thumbnail));
        Assert.Equal(3, report.Count(MetadataCategory.RevisionLog));
        string after = FullText(path);
        Assert.DoesNotContain(OldCellValue, after, StringComparison.Ordinal);
        Assert.DoesNotContain(ThumbnailMarker, after, StringComparison.Ordinal);
        Assert.All([AuthorAn, AuthorBinh, AbsolutePath, PrinterName, Company, NoteText], secret => Assert.Contains(secret, after, StringComparison.Ordinal));
        Assert.Equal(["hidden", "veryHidden"], SheetStates(path)[1..]);
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("revisions", StringComparison.Ordinal));
        Assert.Contains(EntryNames(path), name => name.Contains("printerSettings", StringComparison.Ordinal));
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_Comments_RemovesNotesThreadedCommentsAndPeopleAsync()
    {
        string source = CreateSource();

        (string path, _) = await CleanCopyAsync(source, Only(comments: true));

        var parts = PackageText(path);
        Assert.All(parts.Where(part => part.Key != "[Content_Types].xml"), part =>
        {
            Assert.DoesNotContain("relationships/comments", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("threadedComment", part.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("/person", part.Value, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("comments", StringComparison.OrdinalIgnoreCase) || name.Contains("persons", StringComparison.Ordinal));
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_Comments_RemovesOnlyTheShapesOfNotesFromTheVmlDrawingAsync()
    {
        string source = CreateSource();
        (string path, _) = await CleanCopyAsync(source, Only(comments: true));

        // The Data sheet keeps its drawing because a form control is in it; only the notes' shapes are gone.
        Assert.Single(Elements(path, "Data", "legacyDrawing"));
        string dataVml = PackageText(path).Values.Single(text => text.Contains("ObjectType=\"Button\"", StringComparison.Ordinal));
        Assert.DoesNotContain("ObjectType=\"Note\"", dataVml, StringComparison.Ordinal);
        Assert.DoesNotContain(NoteText, dataVml, StringComparison.Ordinal);
        Assert.Contains("_x0000_t202", dataVml, StringComparison.Ordinal);

        // The Second sheet had notes only: its drawing and the element that points at it are gone, the header picture stays.
        Assert.Empty(Elements(path, "Second", "legacyDrawing"));
        Assert.Single(Elements(path, "Second", "legacyDrawingHF"));
        Assert.Single(PackageText(path), part => part.Value.Contains("o:title=\"logo\"", StringComparison.Ordinal));
        Assert.Equal(2, EntryNames(path).Count(name => name.EndsWith(".vml", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task CleanAsync_AuthorsWithCommentsKept_NumbersTheAliasesBySheetThenPeopleAsync()
    {
        string source = CreateSource();

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only(authors: true));

        // The notes in the order of the sheets: Data (An, Bình), Second (Cường, An again). The people list comes last.
        string dataNotes = EntryTextOf(path, "comments1.xml", "Tác giả 1:");
        string secondNotes = EntryTextOf(path, "comments2.xml", "Tác giả 3:");
        // The author of the note of a threaded comment is a link to the thread, not a name: it stays.
        Assert.Equal(["Tác giả 1", "Tác giả 2", ThreadedNoteAuthor], Values(dataNotes, "author"));
        Assert.Equal(["Tác giả 3", "Tác giả 1"], Values(secondNotes, "author"));
        Assert.Equal(["Tác giả 1:", "Tác giả 2:"], Values(dataNotes, "t").Where(text => text.EndsWith(':')).ToArray());
        Assert.Contains("[Threaded comment]", dataNotes, StringComparison.Ordinal);
        Assert.Equal(["Tác giả 3:", "Tác giả 1:"], Values(secondNotes, "t").Where(text => text.EndsWith(':')).ToArray());
        Assert.Contains(NoteText, secondNotes, StringComparison.Ordinal);

        XDocument people = XDocument.Parse(EntryTextOf(path, "persons", "personList"));
        Assert.Equal(["Tác giả 1", "Tác giả 4"], people.Descendants(_threaded + "person").Select(person => (string?)person.Attribute("displayName")).ToArray());
        Assert.All(people.Descendants(_threaded + "person"), person =>
        {
            Assert.Null(person.Attribute("userId"));
            Assert.Null(person.Attribute("providerId"));
            Assert.NotNull(person.Attribute("id"));
        });

        string all = FullText(path);
        Assert.All(Names, name => Assert.DoesNotContain(name, all, StringComparison.Ordinal));
        Assert.DoesNotContain("userName", PackageText(path)["xl/workbook.xml"], StringComparison.Ordinal);

        // Two core names, four note authors, two people, the name of the file sharing.
        Assert.Equal(2 + 4 + 2 + 1, report.Count(MetadataCategory.Authors));
        Assert.Equal(0, report.Count(MetadataCategory.Comments));
        // Three core dates, the editing time, and the two threaded comments.
        Assert.Equal(3 + 1 + 2, report.Count(MetadataCategory.DatesAndHistory));
    }

    [Fact]
    public async Task CleanAsync_CommentsKept_RemovesTheTimeStampsOfThreadedCommentsAsync()
    {
        string source = CreateSource();

        (string path, _) = await CleanCopyAsync(source, Only());

        string threaded = EntryTextOf(path, "threadedComment", "threadedComment");
        Assert.DoesNotContain("dT=", threaded, StringComparison.Ordinal);
        Assert.Contains("personId=", threaded, StringComparison.Ordinal);
        Assert.Contains("Threaded one", threaded, StringComparison.Ordinal);

        // The names stay when the option is off, and the notes still have their drawing.
        Assert.Contains(AuthorBinh, EntryTextOf(path, "comments1.xml", AuthorBinh), StringComparison.Ordinal);
        Assert.Single(Elements(path, "Second", "legacyDrawing"));
    }

    [Fact]
    public async Task CleanAsync_MasterOn_RemovesThePathAndThePrinterReferencesAsync()
    {
        string source = CreateSource();

        (string path, _) = await CleanCopyAsync(source, Only());

        string workbook = PackageText(path)["xl/workbook.xml"];
        Assert.DoesNotContain("absPath", workbook, StringComparison.Ordinal);
        Assert.DoesNotContain("AlternateContent", workbook, StringComparison.Ordinal);
        Assert.Contains("activeTab=\"1\"", workbook, StringComparison.Ordinal);
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("printerSettings", StringComparison.Ordinal));
        XElement pageSetup = Assert.Single(Elements(path, "Data", "pageSetup"));
        Assert.Equal("9", (string?)pageSetup.Attribute("paperSize"));
        Assert.Single(pageSetup.Attributes());
    }

    [Fact]
    public async Task CleanAsync_UnhideOn_ShowsHiddenSheetsRowsAndColumnsAsync()
    {
        string source = CreateSource();
        Assert.Equal(["visible", "hidden", "veryHidden"], SheetStates(source));

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only(unhide: true));

        Assert.Equal(["visible", "visible", "visible"], SheetStates(path));
        Assert.All(PackageText(path).Where(part => part.Key.StartsWith("xl/worksheets/", StringComparison.Ordinal)), part => Assert.False(HiddenRowOrColumn().IsMatch(part.Value), part.Key));
        Assert.Contains("Hàng ẩn", FullText(path), StringComparison.Ordinal);

        // Two sheets, one column and two rows of the Data sheet, one row of the second sheet.
        Assert.Equal(2 + 1 + 2 + 1, report.Count(MetadataCategory.HiddenSheets));
        // Excel stores a hidden column with width 0; it gets the normal width, or it would stay invisible.
        Assert.Equal("9.140625", (string?)Assert.Single(Elements(path, "Data", "col")).Attribute("width"));
        AssertNoNewValidationErrors(source, path);
    }

    [Fact]
    public async Task CleanAsync_UnhideOff_LeavesWhatIsHiddenAsync()
    {
        string source = CreateSource();

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only());

        Assert.Equal(["visible", "hidden", "veryHidden"], SheetStates(path));
        Assert.Contains(Elements(path, "Data", "row"), row => (string?)row.Attribute("r") == "5" && (string?)row.Attribute("hidden") == "1");
        Assert.Equal(0, report.Count(MetadataCategory.HiddenSheets));
    }

    [Fact]
    public async Task CleanAsync_CustomProperties_AreRemovedOnlyWhenAskedAsync()
    {
        string source = CreateSource();

        (string off, _) = await CleanCopyAsync(source, Only(), name: "off.xlsx");
        (string on, MetadataReport report) = await CleanCopyAsync(source, Only(customProperties: true), name: "on.xlsx");

        Assert.Contains(CustomValue, FullText(off), StringComparison.Ordinal);
        Assert.DoesNotContain(CustomValue, FullText(on), StringComparison.Ordinal);
        Assert.Equal(1, report.Count(MetadataCategory.CustomProperties));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public async Task CleanAsync_AnyCombinationOfOptions_LeavesAWorkbookThatOpensWithoutNewErrorsAsync(bool authors, bool comments, bool unhide, bool customProperties)
    {
        string source = CreateSource();

        (string path, _) = await CleanCopyAsync(source, new MetadataOptions(true, authors, true, comments, customProperties, unhide));

        AssertNoNewValidationErrors(source, path);
        var segments = await ExtractAsync(DocumentSource.FromFile(path));
        Assert.NotEmpty(segments);
    }

    [Fact]
    public async Task CleanAsync_SecondRun_FindsNothingMoreToRemoveAsync()
    {
        (string first, _) = await CleanCopyAsync(CreateSource(), MetadataOptions.Default with { UnhideSheets = true, CustomProperties = true }, name: "first.xlsx");

        (_, MetadataReport report) = await CleanCopyAsync(first, MetadataOptions.Default with { UnhideSheets = true, CustomProperties = true }, name: "second.xlsx");

        Assert.Equal(0, report.Total);
    }

    [Fact]
    public async Task CleanAsync_BigWorksheet_IsStreamedThroughATemporaryFileAsync()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet("Big");
        for (int row = 1; row <= 60_000; row++)
        {
            sheet.Rows.Add($"<row r=\"{row}\" spans=\"1:3\" hidden=\"1\"><c r=\"A{row}\"><v>{row}</v></c><c r=\"B{row}\"><v>{row * 2}</v></c><c r=\"C{row}\"><v>{row * 3}</v></c></row>");
        }

        string source = builder.Save(PathOf("big.xlsx"));

        (string path, MetadataReport report) = await CleanCopyAsync(source, Only(unhide: true));

        Assert.Equal(60_000, report.Count(MetadataCategory.HiddenSheets));
        XElement[] rows = Elements(path, "Big", "row");
        Assert.Equal(60_000, rows.Length);
        Assert.All(rows, row => Assert.Null(row.Attribute("hidden")));
    }

    [Fact]
    public async Task CleanAsync_XlsExport_ShowsTheHiddenSheetsOfTheOriginalAsync()
    {
        DocumentSource source = DocumentSource.FromFile(Veil.Core.Tests.Documents.Xls.XlsFixtures.Path("basic.xls"));
        string exported = PathOf("basic-export.xlsx");
        await using (var stream = new FileStream(exported, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            await new XlsHandler().ApplyAsync(source, stream, [], Token);
        }

        Assert.Contains(SheetStates(exported), state => state != "visible");

        (string path, MetadataReport report) = await CleanCopyAsync(exported, Only(unhide: true), DocumentType.Xls, "basic-clean.xlsx");

        Assert.All(SheetStates(path), state => Assert.Equal("visible", state));
        Assert.True(report.Count(MetadataCategory.HiddenSheets) >= 3, "Two hidden sheets, a row and a column are expected.");
        Assert.All(PackageText(path).Where(part => part.Key.StartsWith("xl/worksheets/", StringComparison.Ordinal)), part => Assert.False(HiddenRowOrColumn().IsMatch(part.Value), part.Key));
    }

    [Fact]
    public async Task Export_RedactThenClean_LeavesNoSensitiveValueNameOrPathAsync()
    {
        string sourcePath = MetadataXlsxFixture.Create(PathOf("source.xlsx"), "Gọi 0912345678", "an.nguyen@example.com", "0987654321");
        DocumentSource source = DocumentSource.FromFile(sourcePath);
        string hashBefore = Hash(sourcePath);
        var segments = await ExtractAsync(source);
        List<TextEdit> edits = BuildDefaultEdits(segments, out Scanner scanner, out PseudonymMap map);
        Assert.True(edits.Count >= 3);

        var (output, _) = await ApplyAsync(source, edits);
        MetadataReport report;
        await using (var stream = new FileStream(output.FilePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Xlsx, new MetadataOptions(true, true, true, true, true, true), Token);
        }

        string all = FullText(output.FilePath!);
        Assert.All([.. Names, AbsolutePath, OldCellValue, PrinterName, CustomValue, .. _secrets, "0912345678", "0987654321", "an.nguyen@example.com"], secret => Assert.DoesNotContain(secret, all, StringComparison.Ordinal));
        Assert.True(report.Total > 20);
        Assert.Equal(hashBefore, Hash(sourcePath));
        AssertNoNewValidationErrors(sourcePath, output.FilePath!);

        var after = await ExtractAsync(output);
        Assert.NotEmpty(after);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment, map.IsGenerated).Findings));
    }

    private static string EntryTextOf(string path, string nameContains, string textContains)
    {
        foreach ((string name, string text) in PackageText(path))
        {
            if (name.Contains(nameContains, StringComparison.OrdinalIgnoreCase) && text.Contains(textContains, StringComparison.Ordinal))
            {
                return text;
            }
        }

        throw new InvalidOperationException($"No entry with '{nameContains}' holds '{textContains}'.");
    }

    private static string[] Values(string xml, string localName) =>
        [.. XDocument.Parse(xml).Descendants().Where(element => element.Name.LocalName == localName).Select(element => element.Value)];

    internal static List<TextEdit> BuildDefaultEdits(IEnumerable<TextSegment> segments, out Scanner scanner, out PseudonymMap map)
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
