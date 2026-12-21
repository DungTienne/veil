namespace Veil.Core.Restoration;

/// <summary>The outcome of opening (decrypting) a recovery key.</summary>
/// <param name="Key">The key; <see langword="null"/> when <see cref="Error"/> is set.</param>
/// <param name="Error">Why the key could not be opened; <see langword="null"/> on success.</param>
public sealed record RecoveryKeyOpenResult(RecoveryKey? Key, RecoveryKeyErrorCode? Error)
{
    /// <summary>Whether the key was opened.</summary>
    public bool IsSuccess => Error is null;

    internal static RecoveryKeyOpenResult Success(RecoveryKey key) => new(key, null);

    internal static RecoveryKeyOpenResult Failure(RecoveryKeyErrorCode error) => new(null, error);
}
