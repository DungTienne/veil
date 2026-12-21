namespace Veil.Core.Restoration;

/// <summary>The outcome of a store operation that changes data (save, import, export, delete).</summary>
/// <param name="Id">The id of the key that was written or removed; also set when an import found the key already present.</param>
/// <param name="Error">Why the operation failed; <see langword="null"/> on success.</param>
public sealed record RecoveryKeyOperationResult(Guid? Id, RecoveryKeyErrorCode? Error)
{
    /// <summary>Whether the operation succeeded.</summary>
    public bool IsSuccess => Error is null;

    internal static RecoveryKeyOperationResult Success(Guid id) => new(id, null);

    internal static RecoveryKeyOperationResult Failure(RecoveryKeyErrorCode error, Guid? id = null) => new(id, error);
}
