using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Xunit;

namespace Veil.Core.Tests.Metadata;

/// <summary>The entry point of the cleaner: arguments, damaged packages, cancellation and the types that have nothing to clean.</summary>
public sealed class MetadataCleanerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CleanAsync_NullArguments_ThrowAsync()
    {
        using var stream = new MemoryStream();
        var cleaner = new MetadataCleaner();

        await Assert.ThrowsAsync<ArgumentNullException>(() => cleaner.CleanAsync(null!, DocumentType.Docx, MetadataOptions.Default, Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => cleaner.CleanAsync(stream, DocumentType.Docx, null!, Token));
    }

    [Fact]
    public async Task CleanAsync_StreamThatCannotBeReadWrittenAndSought_ThrowsArgumentExceptionAsync()
    {
        var cleaner = new MetadataCleaner();
        using var readOnly = new MemoryStream([1, 2, 3], writable: false);
        using var noSeek = new NoSeekStream();

        await Assert.ThrowsAsync<ArgumentException>(() => cleaner.CleanAsync(readOnly, DocumentType.Docx, MetadataOptions.Default, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => cleaner.CleanAsync(noSeek, DocumentType.Xlsx, MetadataOptions.Default, Token));
    }

    [Fact]
    public async Task CleanAsync_PlainText_ReturnsAnEmptyReportAndLeavesTheStreamAsync()
    {
        using var stream = new MemoryStream([1, 2, 3]);

        MetadataReport report = await new MetadataCleaner().CleanAsync(stream, DocumentType.PlainText, MetadataOptions.Default, Token);

        Assert.Equal(0, report.Total);
        Assert.Equal([1, 2, 3], stream.ToArray());
    }

    [Theory]
    [InlineData(DocumentType.Docx)]
    [InlineData(DocumentType.Xlsx)]
    [InlineData(DocumentType.Xls)]
    public async Task CleanAsync_DamagedPackage_ThrowsCorruptedAsync(DocumentType type)
    {
        using var stream = new MemoryStream("PK not really a package"u8.ToArray());

        DocumentReadException error = await Assert.ThrowsAsync<DocumentReadException>(() => new MetadataCleaner().CleanAsync(stream, type, MetadataOptions.Default, Token));

        Assert.Equal(FileErrorCode.Corrupted, error.Code);
        Assert.DoesNotContain("PK not", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CleanAsync_DocumentWithoutMainPart_ThrowsCorruptedAsync()
    {
        using var stream = new MemoryStream();
        using (WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            // No main document part is added.
        }

        DocumentReadException error = await Assert.ThrowsAsync<DocumentReadException>(() => new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, MetadataOptions.Default, Token));

        Assert.Equal(FileErrorCode.Corrupted, error.Code);
    }

    [Fact]
    public async Task CleanAsync_Cancelled_ThrowsOperationCanceledAsync()
    {
        using var stream = new MemoryStream();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, MetadataOptions.Default, cancelled.Token));
    }

    [Fact]
    public async Task CleanAsync_StreamNotAtTheStart_IsReadFromTheStartAsync()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            MainDocumentPart main = document.AddMainDocumentPart();
            main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new DocumentFormat.OpenXml.Wordprocessing.Body());
            main.Document.Save();
        }

        stream.Position = 7;
        MetadataReport report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, MetadataOptions.Default, Token);

        Assert.Equal(0, report.Total);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void Default_IsTheMasterSwitchWithTheFirstThreeItems()
    {
        Assert.Equal(new MetadataOptions(Enabled: true, Authors: true, CompanyManager: true, Comments: true, CustomProperties: false, UnhideSheets: false), MetadataOptions.Default);
    }

    [Fact]
    public void Report_Empty_HasEveryGroupAtZero()
    {
        Assert.Equal(Enum.GetValues<MetadataCategory>().Length, MetadataReport.Empty.Removed.Count);
        Assert.Equal(0, MetadataReport.Empty.Total);
        Assert.Equal(0, new MetadataReport(new Dictionary<MetadataCategory, int>()).Count(MetadataCategory.Comments));
    }

    [Fact]
    public void Tally_CountsPerGroupAndSumsTheTotal()
    {
        var tally = new MetadataTally();
        tally.Add(MetadataCategory.Authors);
        tally.Add(MetadataCategory.Authors, 2);
        tally.Add(MetadataCategory.Paths, 4);

        MetadataReport report = tally.ToReport();

        Assert.Equal(3, report.Count(MetadataCategory.Authors));
        Assert.Equal(4, report.Count(MetadataCategory.Paths));
        Assert.Equal(7, report.Total);
    }

    private sealed class NoSeekStream : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
