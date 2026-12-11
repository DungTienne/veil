namespace Veil.Core.Documents;

/// <summary>
/// A document cannot be read for an expected reason (encrypted, locked, damaged). The caller turns it into a
/// file result with <see cref="Code"/>. The message never contains document content.
/// </summary>
public sealed class DocumentReadException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The reason the document cannot be read.</param>
    /// <param name="message">A message that must not contain document content.</param>
    /// <param name="innerException">The underlying error, if any.</param>
    public DocumentReadException(FileErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>The reason the document cannot be read.</summary>
    public FileErrorCode Code { get; }
}
