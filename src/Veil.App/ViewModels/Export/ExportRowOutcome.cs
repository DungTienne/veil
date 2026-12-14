namespace Veil.App.ViewModels.Export;

/// <summary>How the export of one file ended; <see cref="Pending"/> until the file is finished.</summary>
public enum ExportRowOutcome
{
    /// <summary>The file is waiting, being written or being checked.</summary>
    Pending,

    /// <summary>The new file was written.</summary>
    Exported,

    /// <summary>The new file could not be written.</summary>
    Failed,

    /// <summary>The user cancelled before this file was finished; nothing was left behind.</summary>
    Cancelled,

    /// <summary>The file had nothing to export.</summary>
    Skipped,
}
