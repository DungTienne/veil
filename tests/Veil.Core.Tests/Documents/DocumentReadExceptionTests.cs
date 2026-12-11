using Veil.Core.Documents;
using Xunit;

namespace Veil.Core.Tests.Documents;

public sealed class DocumentReadExceptionTests
{
    [Fact]
    public void Constructor_CodeMessageAndInner_ExposesThem()
    {
        var inner = new InvalidDataException("inner");

        var exception = new DocumentReadException(FileErrorCode.Corrupted, "The file is damaged.", inner);

        Assert.Equal(FileErrorCode.Corrupted, exception.Code);
        Assert.Equal("The file is damaged.", exception.Message);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void Constructor_WithoutInner_HasNoInnerException()
    {
        var exception = new DocumentReadException(FileErrorCode.PasswordProtected, "Needs a password.");

        Assert.Null(exception.InnerException);
        Assert.Equal(FileErrorCode.PasswordProtected, exception.Code);
    }
}
