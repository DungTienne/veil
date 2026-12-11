namespace Veil.Core.Pipeline;

/// <summary>Where a file is in an export.</summary>
public enum FileExportPhase
{
    /// <summary>Waiting for its turn.</summary>
    Queued,

    /// <summary>The new file is being written and its hidden information removed.</summary>
    Writing,

    /// <summary>The new file is being scanned again (F20).</summary>
    Verifying,

    /// <summary>Finished; the result is in <see cref="ExportProgress.Result"/>.</summary>
    Done,
}
