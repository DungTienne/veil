namespace Veil.Core.Restoration;

/// <summary>The outcome of restoring the files of an analysis.</summary>
/// <param name="Files">One result per file of the analysis, in the same order.</param>
/// <param name="Elapsed">How long the restore took.</param>
public sealed record RestoreResult(IReadOnlyList<RestoreFileResult> Files, TimeSpan Elapsed)
{
    /// <summary>Gets how many codes were restored in the files that were written.</summary>
    public int TotalRestored => Files.Where(static file => file.Status == RestoreFileStatus.Restored).Sum(static file => file.ExactCount + file.AcceptedFuzzyCount);
}
