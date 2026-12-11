namespace Veil.Core.Documents;

/// <summary>Expected reasons a file cannot be processed (reported as results, not shown as crashes).</summary>
public enum FileErrorCode
{
    /// <summary>The file is encrypted and needs a password.</summary>
    PasswordProtected,

    /// <summary>The file is open in another program and cannot be read.</summary>
    Locked,

    /// <summary>The file is damaged or is not a valid document of its type.</summary>
    Corrupted,

    /// <summary>The file type is not supported.</summary>
    UnsupportedFormat,

    /// <summary>The output location cannot be written to.</summary>
    OutputNotWritable,

    /// <summary>The operation was cancelled.</summary>
    Cancelled,
}
