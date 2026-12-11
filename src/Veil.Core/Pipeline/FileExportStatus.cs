namespace Veil.Core.Pipeline;

/// <summary>How the export of one file ended.</summary>
public enum FileExportStatus
{
    /// <summary>The new file was written and moved to its final name.</summary>
    Exported,

    /// <summary>The new file could not be written for an expected reason; see <see cref="FileExportResult.Error"/>. Nothing was left behind.</summary>
    Failed,

    /// <summary>The export was cancelled before this file was finished; nothing was left behind.</summary>
    Cancelled,

    /// <summary>The file was not exported because its scan did not finish (it was failed or cancelled); the scan error is the error of the result.</summary>
    Skipped,
}
