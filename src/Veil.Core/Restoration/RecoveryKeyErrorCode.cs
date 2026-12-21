namespace Veil.Core.Restoration;

/// <summary>Expected reasons an operation on a recovery key fails (reported as results, not as exceptions).</summary>
public enum RecoveryKeyErrorCode
{
    /// <summary>The file is not a recovery key, or it is cut short or its content does not have the expected shape.</summary>
    Corrupted,

    /// <summary>The file was written by a newer version of the app.</summary>
    NewerVersion,

    /// <summary>
    /// The password does not open the key. AES-GCM cannot tell a wrong password from a file that was changed after it was
    /// written, so this code covers both.
    /// </summary>
    WrongPassword,

    /// <summary>The password is empty.</summary>
    InvalidPassword,

    /// <summary>No key (or file) with that id or path exists.</summary>
    NotFound,

    /// <summary>A key with the same id is already in the store, so an import changed nothing.</summary>
    AlreadyExists,

    /// <summary>The file to write is already there, so an export changed nothing.</summary>
    DestinationExists,

    /// <summary>A file system problem (full disk, no permission, file in use) stopped the operation.</summary>
    IoError,
}
