using Avalonia.Styling;
using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>Reads and changes the application theme variant.</summary>
public interface IThemeService
{
    /// <summary>Gets the requested variant; <see cref="ThemeVariant.Default"/> follows the system.</summary>
    ThemeVariant Current { get; }

    /// <summary>Sets the requested variant (Light, Dark or Default for "follow the system").</summary>
    void SetTheme(ThemeVariant variant);

    /// <summary>Applies the theme the user chose in the settings (System follows the operating system).</summary>
    /// <param name="preference">The preference to apply.</param>
    void Apply(ThemePreference preference);
}
