using System.Text;
using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

/// <summary>The expected failures of an .xls file: each one maps to a <see cref="FileErrorCode"/>, in every entry point.</summary>
public sealed class XlsHandlerErrorTests : XlsTestBase
{
    private DocumentSource WriteFile(string name, byte[] bytes)
    {
        string path = PathOf(name);
        File.WriteAllBytes(path, bytes);
        return DocumentSource.FromFile(path);
    }

    private static async Task<DocumentReadException> ExtractFailureAsync(DocumentSource source)
    {
        return await Assert.ThrowsAsync<DocumentReadException>(async () => await ExtractAsync(source));
    }

    private static async Task<DocumentReadException> ApplyFailureAsync(DocumentSource source)
    {
        using var output = new MemoryStream();
        return await Assert.ThrowsAsync<DocumentReadException>(() => new XlsHandler().ApplyAsync(source, output, [], Token));
    }

    private static async Task AssertEveryEntryPointFailsAsync(DocumentSource source, FileErrorCode expected)
    {
        Assert.Equal(expected, (await ExtractFailureAsync(source)).Code);
        Assert.Equal(expected, (await ApplyFailureAsync(source)).Code);
    }

    [Fact]
    public async Task Extract_PasswordProtectedFile_FailsWithPasswordProtectedAsync()
    {
        await AssertEveryEntryPointFailsAsync(Fixture("encrypted.xls"), FileErrorCode.PasswordProtected);
    }

    [Fact]
    public async Task Extract_EncryptedXlsxWithTheExtensionChanged_FailsWithPasswordProtectedAsync()
    {
        DocumentSource source = WriteFile("encrypted.xls", CompoundFileTestBuilder.Create("EncryptionInfo", "EncryptedPackage"));

        await AssertEveryEntryPointFailsAsync(source, FileErrorCode.PasswordProtected);
    }

    [Fact]
    public async Task Extract_XlsxWithTheExtensionChanged_FailsWithUnsupportedFormatAsync()
    {
        var builder = new XlsxTestFileBuilder();
        builder.AddSheet("Data").AddRow(1, builder.Shared("A1", "Text"));
        string xlsxPath = builder.Save(PathOf("real.xlsx"));
        string renamed = PathOf("renamed.xls");
        File.Copy(xlsxPath, renamed);

        await AssertEveryEntryPointFailsAsync(DocumentSource.FromFile(renamed), FileErrorCode.UnsupportedFormat);
    }

    [Fact]
    public async Task Extract_CompoundFileWithoutAWorkbookStream_FailsWithUnsupportedFormatAsync()
    {
        DocumentSource source = WriteFile("word.xls", CompoundFileTestBuilder.Create("WordDocument", "1Table"));

        await AssertEveryEntryPointFailsAsync(source, FileErrorCode.UnsupportedFormat);
    }

    [Fact]
    public async Task Extract_GarbageBytes_FailsWithCorruptedAsync()
    {
        byte[] garbage = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("this is not a workbook, only text. ", 200)));

        await AssertEveryEntryPointFailsAsync(WriteFile("garbage.xls", garbage), FileErrorCode.Corrupted);
    }

    [Fact]
    public async Task Extract_EmptyFile_FailsWithCorruptedAsync()
    {
        await AssertEveryEntryPointFailsAsync(WriteFile("zero.xls", []), FileErrorCode.Corrupted);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(512)]
    [InlineData(1500)]
    [InlineData(20000)]
    [InlineData(40000)]
    public async Task Extract_TruncatedWorkbook_FailsWithCorruptedAsync(int length)
    {
        byte[] bytes = File.ReadAllBytes(XlsFixtures.Path("basic.xls"));
        byte[] truncated = bytes[..length];

        await AssertEveryEntryPointFailsAsync(WriteFile("truncated.xls", truncated), FileErrorCode.Corrupted);
    }

    [Fact]
    public async Task Extract_CompoundFileWithOverwrittenSectors_FailsWithCorruptedAsync()
    {
        // The compound file header is intact but every sector after it is overwritten.
        byte[] bytes = File.ReadAllBytes(XlsFixtures.Path("basic.xls"));
        Array.Fill(bytes, (byte)0xFF, 512, bytes.Length - 512);

        DocumentReadException failure = await ExtractFailureAsync(WriteFile("damaged.xls", bytes));

        Assert.Equal(FileErrorCode.Corrupted, failure.Code);
    }

    [Fact]
    public async Task Extract_FileOpenInAnotherProgram_FailsWithLockedAsync()
    {
        string path = CopyFixture("basic.xls", "locked.xls");
        await using var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        DocumentSource source = DocumentSource.FromFile(path);

        await AssertEveryEntryPointFailsAsync(source, FileErrorCode.Locked);
        DocumentReadException inspect = await Assert.ThrowsAsync<DocumentReadException>(() => new XlsHandler().InspectAsync(source, Token));
        Assert.Equal(FileErrorCode.Locked, inspect.Code);
    }

    [Fact]
    public async Task Extract_FileOpenForReadingElsewhere_IsReadAsync()
    {
        string path = CopyFixture("basic.xls", "shared.xls");
        await using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.NotEmpty(await ExtractAsync(DocumentSource.FromFile(path)));
    }

    [Fact]
    public async Task Extract_MissingFile_ThrowsFileNotFoundAsync()
    {
        DocumentSource source = DocumentSource.FromFile(PathOf("missing.xls"));

        await Assert.ThrowsAsync<FileNotFoundException>(async () => await ExtractAsync(source));
    }

    [Fact]
    public async Task Extract_DoesNotChangeTheSourceWhenItFailsAsync()
    {
        string path = CopyFixture("encrypted.xls", "same.xls");
        string before = Hash(path);

        _ = await ExtractFailureAsync(DocumentSource.FromFile(path));

        Assert.Equal(before, Hash(path));
    }

    [Fact]
    public async Task Extract_FailureMessage_NeverHoldsTheContentOfTheFileAsync()
    {
        DocumentReadException failure = await ExtractFailureAsync(Fixture("encrypted.xls"));

        Assert.DoesNotContain("tam.mac@example.com", failure.ToString(), StringComparison.Ordinal);
    }
}
