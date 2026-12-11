#pragma warning disable OOXML0001 // The core properties API of the SDK is marked experimental; tests set and read them through it.

using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;
using static Veil.Core.Tests.Metadata.MetadataDocxFixture;

namespace Veil.Core.Tests.Metadata;

/// <summary>The properties that every package has, cleaned in a workbook (and in the workbook a .xls export is).</summary>
public sealed class XlsxPackageMetadataTests : XlsxApplyTestBase
{
    private string CreateWorkbook()
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec sheet = builder.AddSheet("Data");
        sheet.Rows.Add("<row r=\"1\">" + XlsxTestFileBuilder.Number("A1", "5") + "</row>");
        string path = builder.Save(PathOf("book.xlsx"));

        using var document = SpreadsheetDocument.Open(path, true);
        document.PackageProperties.Creator = AuthorAn;
        document.PackageProperties.LastModifiedBy = AuthorCuong;
        document.PackageProperties.Title = Title;
        document.PackageProperties.Created = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        document.PackageProperties.Revision = "3";
        Feed(document.AddExtendedFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">"
            + $"<Application>Microsoft Excel</Application><Manager>{Manager}</Manager><Company>{Company}</Company><HyperlinkBase>{HyperlinkBase}</HyperlinkBase></Properties>");
        Feed(document.AddCustomFilePropertiesPart(),
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + $"<property fmtid=\"{{D5CDD505-2E9C-101B-9397-08002B2CF9AE}}\" pid=\"2\" name=\"ProjectCode\"><vt:lpwstr>{CustomValue}</vt:lpwstr></property></Properties>");
        using var picture = new MemoryStream(Encoding.UTF8.GetBytes(ThumbnailMarker));
        document.AddThumbnailPart(ThumbnailPartType.Jpeg).FeedData(picture);
        return path;
    }

    // Every entry of the package, including the core properties (a .psmdcp file) that the base class does not read.
    private static string FullText(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        return string.Join("\n", zip.Entries.Select(entry =>
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }));
    }

    private static void Feed(OpenXmlPart part, string xml)
    {
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>{xml}"));
        part.FeedData(stream);
    }

    private static async Task<MetadataReport> CleanAsync(string path, DocumentType type, MetadataOptions options)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        return await new MetadataCleaner().CleanAsync(stream, type, options, Token);
    }

    [Theory]
    [InlineData(DocumentType.Xlsx)]
    [InlineData(DocumentType.Xls)]
    public async Task CleanAsync_Workbook_RemovesThePropertiesOfThePackageAsync(DocumentType type)
    {
        string path = CreateWorkbook();

        MetadataReport report = await CleanAsync(path, type, MetadataOptions.Default);

        string all = FullText(path);
        Assert.All(new[] { AuthorAn, AuthorCuong, Title, Manager, Company, HyperlinkBase }, value => Assert.DoesNotContain(value, all, StringComparison.Ordinal));
        Assert.Contains(CustomValue, all, StringComparison.Ordinal);
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("thumbnail", StringComparison.Ordinal));
        Assert.Equal(2, report.Count(MetadataCategory.Authors));
        Assert.Equal(2, report.Count(MetadataCategory.CompanyManager));
        Assert.Equal(1, report.Count(MetadataCategory.DocumentInfo));
        Assert.Equal(1, report.Count(MetadataCategory.Paths));
        Assert.Equal(2, report.Count(MetadataCategory.DatesAndHistory));
        Assert.Equal(1, report.Count(MetadataCategory.Thumbnail));
        Assert.Equal(0, report.Count(MetadataCategory.Comments));

        // The workbook still reads.
        var segments = await ExtractAsync(DocumentSource.FromFile(path));
        Assert.NotNull(segments);
    }

    [Fact]
    public async Task CleanAsync_WorkbookWithCustomPropertiesOption_RemovesThemAsync()
    {
        string path = CreateWorkbook();

        MetadataReport report = await CleanAsync(path, DocumentType.Xlsx, MetadataOptions.Default with { CustomProperties = true });

        Assert.DoesNotContain(CustomValue, FullText(path), StringComparison.Ordinal);
        Assert.Equal(1, report.Count(MetadataCategory.CustomProperties));
    }

    [Fact]
    public async Task CleanAsync_WorkbookWithMasterSwitchOff_RemovesOnlyThePreviewPictureAsync()
    {
        string path = CreateWorkbook();

        MetadataReport report = await CleanAsync(path, DocumentType.Xlsx, new MetadataOptions(Enabled: false));

        string all = FullText(path);
        Assert.Equal(1, report.Total);
        Assert.DoesNotContain(EntryNames(path), name => name.Contains("thumbnail", StringComparison.Ordinal));
        Assert.All(new[] { AuthorAn, Title, Company }, value => Assert.Contains(value, all, StringComparison.Ordinal));
    }
}
