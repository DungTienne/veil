using Avalonia;
using Avalonia.Styling;
using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>Wraps <see cref="Application.RequestedThemeVariant"/>; follows the theme of the settings once it is created.</summary>
public sealed class ThemeService : IThemeService
{
    /// <summary>Initializes the service without a link to the settings (the theme changes only when asked).</summary>
    public ThemeService()
    {
    }

    /// <summary>Initializes the service; the theme is applied again whenever the theme of the settings changes.</summary>
    /// <param name="settings">The settings of the user.</param>
    public ThemeService(ISettingsService settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Changed += (_, e) =>
        {
            if (e.Old.Theme != e.New.Theme)
            {
                Apply(e.New.Theme);
            }
        };
    }

    /// <inheritdoc />
    public ThemeVariant Current => Application.Current?.RequestedThemeVariant ?? ThemeVariant.Default;

    /// <inheritdoc />
    public void SetTheme(ThemeVariant variant)
    {
        ArgumentNullException.ThrowIfNull(variant);

        if (Application.Current is { } application)
        {
            application.RequestedThemeVariant = variant;
        }
    }

    /// <inheritdoc />
    public void Apply(ThemePreference preference) => SetTheme(ToVariant(preference));

    /// <summary>Maps a preference to the variant Avalonia understands: System is <see cref="ThemeVariant.Default"/>.</summary>
    /// <param name="preference">The preference.</param>
    /// <returns>The variant.</returns>
    internal static ThemeVariant ToVariant(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => ThemeVariant.Light,
        ThemePreference.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };
}
