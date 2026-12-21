namespace Veil.Core.Restoration;

/// <summary>A progress report of one file of an analysis or of a restore.</summary>
/// <param name="FileIndex">Position of the file in the list of paths of the analysis.</param>
/// <param name="Phase">The phase the file has just reached.</param>
/// <param name="Analysis">The analysis of the file, set when the phase is <see cref="RestorePhase.Read"/>.</param>
/// <param name="Result">The result of the file, set when the phase is <see cref="RestorePhase.Done"/>.</param>
public sealed record RestoreProgress(
    int FileIndex,
    RestorePhase Phase,
    RestoreFileAnalysis? Analysis = null,
    RestoreFileResult? Result = null);
