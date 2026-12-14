using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>Describes a change of the application settings.</summary>
public sealed class SettingsChangedEventArgs : EventArgs
{
    /// <summary>Initializes the arguments.</summary>
    /// <param name="oldSettings">The settings before the change.</param>
    /// <param name="newSettings">The settings after the change.</param>
    public SettingsChangedEventArgs(AppSettings oldSettings, AppSettings newSettings)
    {
        ArgumentNullException.ThrowIfNull(oldSettings);
        ArgumentNullException.ThrowIfNull(newSettings);

        Old = oldSettings;
        New = newSettings;
    }

    /// <summary>Gets the settings before the change.</summary>
    public AppSettings Old { get; }

    /// <summary>Gets the settings after the change.</summary>
    public AppSettings New { get; }
}
