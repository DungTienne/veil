namespace Veil.App.ViewModels.Restore;

/// <summary>How the restore of one file ended, as the result table shows it.</summary>
public enum RestoreResultKind
{
    /// <summary>The restored file was written.</summary>
    Restored,

    /// <summary>There was nothing to restore in the file; no file was written.</summary>
    Nothing,

    /// <summary>The file could not be read or written.</summary>
    Failed,

    /// <summary>The restore was cancelled before the file was done.</summary>
    Cancelled,
}
