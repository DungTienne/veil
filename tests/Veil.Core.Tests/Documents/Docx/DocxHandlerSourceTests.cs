using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>Files that cannot be read (encrypted, other format, damaged, locked), bad sources and cancellation.</summary>
public sealed class DocxHandlerSourceTests : DocxExtractTestBase
{
    [Fact]
    public async Task ExtractAsync_EncryptedFile_ThrowsPasswordProtectedAsync()
    {
        // Office wraps an encrypted document in an OLE compound file with an EncryptionInfo stream.
        var source = WriteBytes(CompoundFileTestBuilder.Create("EncryptionInfo", "EncryptedPackage"));

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.PasswordProtected, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_OtherCompoundFile_ThrowsUnsupportedFormatAsync()
    {
        // A binary .doc renamed to .docx is a compound file too, but it has no EncryptionInfo stream.
        var source = WriteBytes(CompoundFileTestBuilder.Create("WordDocument", "1Table"));

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.UnsupportedFormat, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_DamagedCompoundFile_ThrowsUnsupportedFormatAsync()
    {
        var truncated = WriteBytes(CompoundFileTestBuilder.Create("EncryptionInfo")[..600], "truncated.docx");
        var garbage = WriteBytes([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[512]], "garbage.docx");

        var first = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(truncated));
        var second = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(garbage));

        Assert.Equal(FileErrorCode.UnsupportedFormat, first.Code);
        Assert.Equal(FileErrorCode.UnsupportedFormat, second.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is plain text, not a zip package")]
    [InlineData("P")]
    public async Task ExtractAsync_NotAZipPackage_ThrowsCorruptedAsync(string content)
    {
        var source = WriteBytes(Encoding.UTF8.GetBytes(content));

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("plain text", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_TruncatedPackage_ThrowsCorruptedAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("Secret value 0912345678"));
        byte[] bytes = File.ReadAllBytes(builder.Save(PathOf("whole.docx")));
        var source = WriteBytes(bytes[..(bytes.Length / 2)]);

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_ZipWithoutDocument_ThrowsCorruptedAsync()
    {
        string path = PathOf("other.docx");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("hello.txt").Open());
            writer.Write("Secret text that must not leak");
        }

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(DocumentSource.FromFile(path)));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("Secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_DamagedDocumentXml_ThrowsCorruptedWithoutContentAsync()
    {
        string path = PathOf("damaged.docx");
        new DocxTestFileBuilder().Save(path);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            ZipArchiveEntry entry = archive.GetEntry("word/document.xml")!;
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("word/document.xml").Open());
            writer.Write($"<?xml version=\"1.0\"?><w:document {Namespaces}><w:body><w:p><w:r><w:t>Secret value</w:t></w:r></w:p><w:p><w:r");
        }

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(DocumentSource.FromFile(path)));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("Secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_DamagedCustomXml_ThrowsCorruptedAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(ParaText("body"));
        builder.AddCustomXml("<root><unclosed>Secret value");

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(Save(builder)));

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.DoesNotContain("Secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractAsync_FileOpenForWritingElsewhere_ThrowsLockedAsync()
    {
        var source = SaveBody(ParaText("text"));
        using var holder = new FileStream(source.FilePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var exception = await Assert.ThrowsAsync<DocumentReadException>(() => ExtractAsync(source));

        Assert.Equal(FileErrorCode.Locked, exception.Code);
    }

    [Fact]
    public async Task ExtractAsync_AlreadyCancelledToken_ThrowsOperationCanceledAsync()
    {
        var source = SaveBody(ParaText("text"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ToListAsync(new DocxHandler().ExtractAsync(source, cts.Token)));
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileStreamingParagraphs_StopsAsync()
    {
        var source = SaveBody([.. Enumerable.Range(0, 200).Select(i => ParaText("value " + i))]);
        using var cts = new CancellationTokenSource();
        int read = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TextSegment segment in new DocxHandler().ExtractAsync(source, cts.Token))
            {
                Assert.NotNull(segment);
                read++;
                if (read == 5)
                {
                    await cts.CancelAsync();
                }
            }
        });

        Assert.Equal(5, read);
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileStreamingTableRows_StopsAsync()
    {
        var source = SaveBody(Table([.. Enumerable.Range(0, 200).Select(i => TextRow("value " + i))]));
        using var cts = new CancellationTokenSource();
        int read = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TextSegment segment in new DocxHandler().ExtractAsync(source, cts.Token))
            {
                Assert.NotNull(segment);
                read++;
                if (read == 5)
                {
                    await cts.CancelAsync();
                }
            }
        });

        Assert.Equal(5, read);
    }

    [Fact]
    public void ExtractAsync_TextSource_ThrowsArgumentExceptionAtTheCall()
    {
        Assert.Throws<ArgumentException>(() => new DocxHandler().ExtractAsync(DocumentSource.FromText("hello"), Token));
    }

    [Fact]
    public void ExtractAsync_OtherFileType_ThrowsArgumentExceptionAtTheCall()
    {
        var source = DocumentSource.FromFile(PathOf("book.xlsx"));

        Assert.Throws<ArgumentException>(() => new DocxHandler().ExtractAsync(source, Token));
    }

    [Fact]
    public void ExtractAsync_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new DocxHandler().ExtractAsync(null!, Token));
    }

    [Fact]
    public async Task ApplyAsync_BadArguments_AreRejectedAtTheCallAsync()
    {
        var handler = new DocxHandler();
        var source = SaveBody(ParaText("text"));
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream([], writable: false);

        Assert.Throws<ArgumentException>(() => { _ = handler.ApplyAsync(DocumentSource.FromText("hello"), output, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyAsync(source, null!, [], Token); });
        Assert.Throws<ArgumentNullException>(() => { _ = handler.ApplyAsync(source, output, null!, Token); });

        // A stream that cannot be written is refused when the work starts.
        await Assert.ThrowsAsync<ArgumentException>(() => handler.ApplyAsync(source, readOnly, [], Token));
    }
    [Fact]
    public void DocumentSource_DocxExtension_IsDocxType()
    {
        Assert.True(DocumentSource.TryGetType("letter.DOCX", out DocumentType type));
        Assert.Equal(DocumentType.Docx, type);
    }

    [Fact]
    public async Task ExtractAsync_SourceFile_IsNotChangedAsync()
    {
        var source = SaveBody(ParaText("an.nguyen@example.com"));
        string before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source.FilePath!)));

        await ExtractAsync(source);

        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source.FilePath!))));
    }
}
