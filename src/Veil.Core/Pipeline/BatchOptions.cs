namespace Veil.Core.Pipeline;

/// <summary>How much work a batch scan does at the same time.</summary>
/// <param name="MaxParallelFiles">How many files are scanned at once (at least 1).</param>
/// <param name="MaxParallelSheets">
/// How many sheets are scanned at once across the whole batch, shared by all files (at least 1). Defaults to the
/// number of processors minus one.
/// </param>
public sealed record BatchOptions(int MaxParallelFiles, int MaxParallelSheets)
{
    /// <summary>Creates options with the default limit of parallel sheets.</summary>
    /// <param name="maxParallelFiles">How many files are scanned at once (at least 1).</param>
    public BatchOptions(int maxParallelFiles)
        : this(maxParallelFiles, DefaultMaxParallelSheets)
    {
    }

    /// <summary>The default for <see cref="MaxParallelSheets"/>: the number of processors minus one, at least 1.</summary>
    public static int DefaultMaxParallelSheets => Math.Max(1, Environment.ProcessorCount - 1);
}
