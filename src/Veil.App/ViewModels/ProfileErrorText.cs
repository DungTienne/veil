using Veil.App.Resources;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels;

/// <summary>Turns a <see cref="ProfileErrorCode"/> into the message the user sees.</summary>
public static class ProfileErrorText
{
    /// <summary>Gets the message for an error of a profile operation.</summary>
    /// <param name="code">The error.</param>
    /// <returns>A Vietnamese sentence the user can act on.</returns>
    public static string For(ProfileErrorCode code) => code switch
    {
        ProfileErrorCode.Corrupted => Strings.ProfileError_Corrupted_Text,
        ProfileErrorCode.NewerVersion => Strings.ProfileError_NewerVersion_Text,
        ProfileErrorCode.NotFound => Strings.ProfileError_NotFound_Text,
        ProfileErrorCode.NameTaken => Strings.ProfileError_NameTaken_Text,
        ProfileErrorCode.InvalidName => Strings.ProfileError_InvalidName_Text,
        ProfileErrorCode.WriteFailed => Strings.ProfileError_WriteFailed_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "No message for this error."),
    };
}
