using Veil.Core.Documents;
using Veil.Core.Pipeline;

namespace Veil.Core.Restoration;

/// <summary>What the analysis found in one file the AI returned. It holds no original value.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="Type">The type of the file; null when it is not a supported type.</param>
/// <param name="Error">Why the file could not be read (unsupported, password, damaged, locked, missing, cancelled); null when it was read.</param>
/// <param name="ExactCount">How many codes are written exactly; they are restored without asking.</param>
/// <param name="Pending">The codes the AI bent, in file order. They are restored only when the user accepts them.</param>
/// <param name="Unknown">Codes of the right shape that the key does not have, in file order; they are left as written.</param>
/// <param name="FoundPseudonyms">Every pseudonym of the key that has a code in the file, exact or bent.</param>
/// <param name="Duration">How long the file took to read.</param>
public sealed record RestoreFileAnalysis(
    string Path,
    DocumentType? Type,
    FileErrorCode? Error,
    int ExactCount,
    IReadOnlyList<PendingRestoreItem> Pending,
    IReadOnlyList<LocatedUnknownCode> Unknown,
    IReadOnlySet<string> FoundPseudonyms,
    TimeSpan Duration)
{
    /// <summary>Gets a value indicating whether the file was read completely.</summary>
    public bool IsRead => Error is null;

    // The codes of the file with their places, and the file as it was read, for the restore.
    internal IReadOnlyList<FoundCode> Codes { get; init; } = [];

    internal DocumentSource? Source { get; init; }

    internal FileStamp? Stamp { get; init; }
}
