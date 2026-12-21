using Veil.Core.Documents;

namespace Veil.Core.Restoration;

/// <summary>The outcome of restoring one file. It holds no original value.</summary>
/// <param name="Path">Full path of the file the AI returned (it is never changed).</param>
/// <param name="OutputPath">Full path of the restored file; null unless <paramref name="Status"/> is <see cref="RestoreFileStatus.Restored"/>.</param>
/// <param name="Type">The type of the file; null when it is not a supported type.</param>
/// <param name="Status">How it ended.</param>
/// <param name="Error">The reason when the file was skipped, failed or cancelled.</param>
/// <param name="ExactCount">How many exact codes were restored.</param>
/// <param name="AcceptedFuzzyCount">How many bent codes were restored because the user accepted them.</param>
/// <param name="SkippedFuzzyCount">How many bent codes were left as written.</param>
/// <param name="UnknownCount">How many codes of the right shape are not in the key (left as written).</param>
/// <param name="OutputSize">Size of the restored file in bytes, when known.</param>
/// <param name="Duration">How long the file took to write.</param>
public sealed record RestoreFileResult(
    string Path,
    string? OutputPath,
    DocumentType? Type,
    RestoreFileStatus Status,
    FileErrorCode? Error,
    int ExactCount,
    int AcceptedFuzzyCount,
    int SkippedFuzzyCount,
    int UnknownCount,
    long? OutputSize,
    TimeSpan Duration);
