using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>The outcome of loading one profile: the profile, or the reason it could not be loaded.</summary>
/// <param name="Profile">The profile; <c>null</c> when <see cref="Error"/> is set.</param>
/// <param name="Error">Why loading failed; <c>null</c> on success.</param>
/// <param name="AddedBuiltInKinds">
/// How many built-in rules the load added because the file was written by an older version (see
/// <see cref="BuiltInRuleUpgrade"/>); 0 when the profile was already up to date, so a caller can tell the user once.
/// </param>
public sealed record ProfileLoadResult(Profile? Profile, ProfileErrorCode? Error, int AddedBuiltInKinds = 0)
{
    /// <summary>Whether the profile was loaded.</summary>
    public bool IsSuccess => Profile is not null;

    internal static ProfileLoadResult Success(Profile profile, int addedBuiltInKinds = 0) => new(profile, null, addedBuiltInKinds);

    internal static ProfileLoadResult Failure(ProfileErrorCode error) => new(null, error);
}
