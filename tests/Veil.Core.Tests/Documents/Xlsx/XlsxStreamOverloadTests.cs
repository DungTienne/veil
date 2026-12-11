using Veil.Core.Documents;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

/// <summary>The overloads that read and write a workbook held in a stream give the same results as the file ones.</summary>
public sealed class XlsxStreamOverloadTests : XlsxApplyTestBase
{
    private DocumentSource SaveSample() => Save(XlsxTestFileBuilder.CreateFullSample());

    private static async Task<List<TextSegment>> ReadWorkbookAsync(XlsxWorkbook workbook)
    {
        var list = new List<TextSegment>();
        await foreach (TextSegment segment in XlsxHandler.ReadWorkbookAsync(workbook, Token))
        {
            list.Add(segment);
        }

        return list;
    }

    [Fact]
    public async Task ReadWorkbookAsync_StreamOfTheSample_ReturnsTheSegmentsOfTheFileAsync()
    {
        var source = SaveSample();
        var expected = await ExtractAsync(source);
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!));

        List<TextSegment> actual;
        using (XlsxWorkbook workbook = XlsxWorkbook.Open(content, source.DocumentId))
        {
            actual = await ReadWorkbookAsync(workbook);
        }

        Assert.NotEmpty(expected);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ReadWorkbookAsync_FileWorkbook_ReturnsTheSegmentsOfExtractAsync()
    {
        var source = SaveSample();
        var expected = await ExtractAsync(source);

        List<TextSegment> actual;
        using (XlsxWorkbook workbook = XlsxWorkbook.Open(source))
        {
            actual = await ReadWorkbookAsync(workbook);
        }

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Open_StreamPositionedInTheMiddle_ReadsFromTheStart()
    {
        var source = SaveSample();
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!)) { Position = 100 };

        using XlsxWorkbook workbook = XlsxWorkbook.Open(content, source.DocumentId);

        Assert.Equal(source.DocumentId, workbook.DocumentId);
        Assert.NotEmpty(workbook.Sheets);
    }

    [Fact]
    public void Dispose_WorkbookOpenedFromStream_LeavesTheStreamOpen()
    {
        var source = SaveSample();
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!));

        XlsxWorkbook.Open(content, source.DocumentId).Dispose();

        Assert.True(content.CanRead);
        Assert.True(content.CanSeek);
    }

    [Fact]
    public void Open_StreamThatCannotSeek_ThrowsArgumentException()
    {
        using var content = new NonSeekableStream();

        Assert.Throws<ArgumentException>(() => XlsxWorkbook.Open(content, "id"));
    }

    [Fact]
    public void Open_EncryptedStream_ThrowsPasswordProtected()
    {
        using var content = new MemoryStream(CompoundFileTestBuilder.Create("EncryptionInfo"));

        var exception = Assert.Throws<DocumentReadException>(() => XlsxWorkbook.Open(content, "id"));

        Assert.Equal(FileErrorCode.PasswordProtected, exception.Code);
        Assert.True(content.CanRead);
    }

    [Fact]
    public void Open_StreamOfAnotherCompoundFile_ThrowsUnsupportedFormat()
    {
        using var content = new MemoryStream(CompoundFileTestBuilder.Create("Workbook"));

        var exception = Assert.Throws<DocumentReadException>(() => XlsxWorkbook.Open(content, "id"));

        Assert.Equal(FileErrorCode.UnsupportedFormat, exception.Code);
    }

    [Fact]
    public void Open_StreamOfJunk_ThrowsCorrupted()
    {
        using var content = new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var exception = Assert.Throws<DocumentReadException>(() => XlsxWorkbook.Open(content, "id"));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
    }

    [Fact]
    public void Open_TruncatedZipStream_ThrowsCorrupted()
    {
        var source = SaveSample();
        byte[] bytes = File.ReadAllBytes(source.FilePath!);
        using var content = new MemoryStream(bytes[..(bytes.Length / 2)]);

        var exception = Assert.Throws<DocumentReadException>(() => XlsxWorkbook.Open(content, "id"));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
    }

    [Fact]
    public async Task Apply_StreamSource_WritesTheSamePackageAsTheFileSourceAsync()
    {
        var source = SaveSample();
        var segments = await ExtractAsync(source);
        TextSegment target = CellSegment(segments, "Data", "A3");
        TextEdit[] edits = [Replace(target, "Nguyen Van A", "[NAME]")];

        string filePath = PathOf("from-file.xlsx");
        using (var fileOutput = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite))
        {
            new XlsxWriter().Apply(source, fileOutput, edits, Token);
        }

        byte[] sourceBytes = File.ReadAllBytes(source.FilePath!);
        using var sourceContent = new MemoryStream(sourceBytes);
        string streamPath = PathOf("from-stream.xlsx");
        XlsxApplyReport streamReport;
        using (var streamOutput = new FileStream(streamPath, FileMode.Create, FileAccess.ReadWrite))
        {
            streamReport = new XlsxWriter().Apply(sourceContent, source.DocumentId, streamOutput, edits, Token);
        }

        Assert.Equal(PackageText(filePath), PackageText(streamPath));
        Assert.True(streamReport.HasPivotTables);
        Assert.Equal(sourceBytes, sourceContent.ToArray());
        Assert.True(sourceContent.CanRead);
        var after = await ExtractAsync(DocumentSource.FromFile(streamPath));
        Assert.Equal("[NAME]", CellSegment(after, "Data", "A3").Text);
    }

    [Fact]
    public void Apply_StreamSourceAndSameOutput_ThrowsArgumentException()
    {
        var source = SaveSample();
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!));

        Assert.Throws<ArgumentException>(() => new XlsxWriter().Apply(content, source.DocumentId, content, [], Token));
    }

    [Fact]
    public void Apply_StreamSourceAndOutputThatCannotWrite_ThrowsArgumentException()
    {
        var source = SaveSample();
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!));
        using var output = new MemoryStream([], writable: false);

        Assert.Throws<ArgumentException>(() => new XlsxWriter().Apply(content, source.DocumentId, output, [], Token));
    }

    [Fact]
    public void Apply_DamagedStreamSource_ThrowsCorrupted()
    {
        using var content = new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        using var output = new MemoryStream();

        var exception = Assert.Throws<DocumentReadException>(() => new XlsxWriter().Apply(content, "id", output, [], Token));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
    }

    [Fact]
    public void Apply_CancelledToken_ThrowsOperationCanceled()
    {
        var source = SaveSample();
        using var content = new MemoryStream(File.ReadAllBytes(source.FilePath!));
        using var output = new MemoryStream();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => new XlsxWriter().Apply(content, source.DocumentId, output, [], cancelled.Token));
    }

    private sealed class NonSeekableStream : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
