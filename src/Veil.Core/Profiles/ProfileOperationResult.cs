namespace Veil.Core.Profiles;

/// <summary>The outcome of a profile operation that changes data (save, import, delete, export, restore).</summary>
/// <param name="Name">The name of the profile that was written or removed; <c>null</c> when <see cref="Error"/> is set.</param>
/// <param name="Error">Why the operation failed; <c>null</c> on success.</param>
/// <param name="AddedBuiltInKinds">
/// For an import: how many built-in rules were added to the imported profile because it came from an older version
/// (see <see cref="BuiltInRuleUpgrade"/>); 0 for every other operation.
/// </param>
public sealed record ProfileOperationResult(string? Name, ProfileErrorCode? Error, int AddedBuiltInKinds = 0)
{
    /// <summary>Whether the operation succeeded.</summary>
    public bool IsSuccess => Error is null;

    internal static ProfileOperationResult Success(string name, int addedBuiltInKinds = 0) => new(name, null, addedBuiltInKinds);

    internal static ProfileOperationResult Failure(ProfileErrorCode error) => new(null, error);
}
