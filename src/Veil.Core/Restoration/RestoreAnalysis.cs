namespace Veil.Core.Restoration;

/// <summary>
/// The analysis of the files the AI returned against one key: what is restored at once, what waits for the user and what is
/// wrong. Pass it to <see cref="RestoreService.RestoreAsync"/> with the choices of the user.
/// </summary>
/// <param name="Files">One entry per path, in the order of the paths.</param>
/// <param name="LostPseudonyms">
/// Codes of the key that no file has (the AI lost them), sorted, with brackets. Only the files that were read count.
/// </param>
/// <param name="LostIsComplete">
/// False when a file could not be read, so a code that looks lost may be in that file; the screen can say so.
/// </param>
/// <param name="Elapsed">How long the analysis took.</param>
public sealed record RestoreAnalysis(
    IReadOnlyList<RestoreFileAnalysis> Files,
    IReadOnlyList<string> LostPseudonyms,
    bool LostIsComplete,
    TimeSpan Elapsed)
{
    // The key the analysis was made with; the restore takes the original values from it.
    internal PseudonymLookup? Lookup { get; init; }
}
