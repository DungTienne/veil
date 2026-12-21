namespace Veil.Core.Restoration;

/// <summary>How the restore of one file ended.</summary>
public enum RestoreFileStatus
{
    /// <summary>The restored file was written and moved to its final name.</summary>
    Restored,

    /// <summary>The file has no code to restore (none found, or every one was a bent code the user did not accept); no file was written.</summary>
    NothingToRestore,

    /// <summary>The file was not restored because it could not be read in the analysis; its error is the error of the result.</summary>
    Skipped,

    /// <summary>The restored file could not be written for an expected reason; see <see cref="RestoreFileResult.Error"/>. Nothing was left behind.</summary>
    Failed,

    /// <summary>The restore was cancelled before this file was finished; nothing was left behind.</summary>
    Cancelled,
}
