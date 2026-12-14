using Veil.Core.Model;

namespace Veil.App.Services;

/// <summary>Describes a change of the profile in use.</summary>
public sealed class ProfileChangedEventArgs : EventArgs
{
    /// <summary>Initializes the arguments.</summary>
    /// <param name="profile">The profile in use after the change.</param>
    /// <param name="reason">Why it changed.</param>
    /// <param name="origin">Who made the change.</param>
    public ProfileChangedEventArgs(Profile profile, ProfileChangeReason reason, ProfileChangeOrigin origin = ProfileChangeOrigin.Editor)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
        Reason = reason;
        Origin = origin;
    }

    /// <summary>Gets the profile in use after the change.</summary>
    public Profile Profile { get; }

    /// <summary>Gets why the profile changed.</summary>
    public ProfileChangeReason Reason { get; }

    /// <summary>Gets who made the change; <see cref="ProfileChangeOrigin.Editor"/> unless stated.</summary>
    public ProfileChangeOrigin Origin { get; }
}
