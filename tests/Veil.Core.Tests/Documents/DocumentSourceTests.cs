using Veil.Core.Documents;
using Xunit;

namespace Veil.Core.Tests.Documents;

public sealed class DocumentSourceTests
{
    [Theory]
    [InlineData("report.docx", DocumentType.Docx)]
    [InlineData("data.XLSX", DocumentType.Xlsx)]
    [InlineData("old.xls", DocumentType.Xls)]
    [InlineData("Mixed.DocX", DocumentType.Docx)]
    public void FromFile_SupportedExtension_ReturnsMatchingType(string fileName, DocumentType expected)
    {
        var source = DocumentSource.FromFile(fileName);

        Assert.Equal(expected, source.Type);
        Assert.Null(source.Text);
    }

    [Fact]
    public void FromFile_RelativePath_UsesFullPathAsFilePathAndDocumentId()
    {
        var source = DocumentSource.FromFile("report.docx");

        Assert.Equal(Path.GetFullPath("report.docx"), source.FilePath);
        Assert.Equal(source.FilePath, source.DocumentId);
    }

    [Theory]
    [InlineData("scan.pdf")]
    [InlineData("noextension")]
    public void FromFile_UnsupportedExtension_ThrowsArgumentException(string fileName)
    {
        Assert.Throws<ArgumentException>(() => DocumentSource.FromFile(fileName));
    }

    [Fact]
    public void FromFile_NullPath_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentSource.FromFile(null!));
    }

    [Fact]
    public void FromFile_EmptyPath_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => DocumentSource.FromFile(" "));
    }

    [Fact]
    public void FromText_Text_ReturnsPlainTextSource()
    {
        var source = DocumentSource.FromText("hello");

        Assert.Equal(DocumentType.PlainText, source.Type);
        Assert.Equal("hello", source.Text);
        Assert.Null(source.FilePath);
        Assert.Equal("text", source.DocumentId);
    }

    [Fact]
    public void FromText_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentSource.FromText(null!));
    }

    [Theory]
    [InlineData("a.docx", true, DocumentType.Docx)]
    [InlineData("a.XLS", true, DocumentType.Xls)]
    [InlineData("a.txt", false, default(DocumentType))]
    public void TryGetType_Extension_ReturnsExpected(string path, bool expectedResult, DocumentType expectedType)
    {
        var result = DocumentSource.TryGetType(path, out var type);

        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedType, type);
    }

    [Fact]
    public void TryGetType_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentSource.TryGetType(null!, out _));
    }
}
