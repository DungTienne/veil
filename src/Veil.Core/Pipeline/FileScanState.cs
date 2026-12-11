namespace Veil.Core.Pipeline;

/// <summary>Where a file is in a scan.</summary>
public enum FileScanState
{
    /// <summary>Waiting for its turn.</summary>
    Queued,

    /// <summary>Being scanned.</summary>
    Scanning,

    /// <summary>Scanned completely; the findings are in the result.</summary>
    Scanned,

    /// <summary>Could not be scanned for an expected reason; see <see cref="FileScanResult.Error"/>.</summary>
    Failed,

    /// <summary>The scan was cancelled before this file was finished; it has no findings.</summary>
    Cancelled,
}
