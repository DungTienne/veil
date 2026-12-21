using Veil.Core.Model;

namespace Veil.Core.Restoration;

/// <summary>
/// Names one pending fuzzy match of a restore: the file (its position in the analysis), the place of the text in the file and the
/// offset of the code in that text. The same unchanged files give the same ids, so the screen can keep them between the analysis
/// and the restore.
/// </summary>
/// <param name="FileIndex">Position of the file in <see cref="RestoreAnalysis.Files"/>.</param>
/// <param name="Location">The segment of the file that holds the code.</param>
/// <param name="InputStart">Offset of the code in the text of that segment.</param>
public readonly record struct FuzzyItemId(int FileIndex, Location Location, int InputStart);
