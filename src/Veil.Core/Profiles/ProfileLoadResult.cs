using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>The outcome of loading one profile: the profile, or the reason it could not be loaded.</summary>
/// <param name="Profile">The profile; <c>null</c> when <see cref="Error"/> is set.</param>
/// <param name="Error">Why loading failed; <c>null</c> on success.</param>
public sealed record ProfileLoadResult(Profile? Profile, ProfileErrorCode? Error)
{
    /// <summary>Whether the profile was loaded.</summary>
    public bool IsSuccess => Profile is not null;

    internal static ProfileLoadResult Success(Profile profile) => new(profile, null);

    internal static ProfileLoadResult Failure(ProfileErrorCode error) => new(null, error);
}
