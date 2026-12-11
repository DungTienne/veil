using Avalonia.Styling;

namespace Veil.App.Services;

/// <summary>Reads and changes the application theme variant.</summary>
public interface IThemeService
{
    /// <summary>Gets the requested variant; <see cref="ThemeVariant.Default"/> follows the system.</summary>
    ThemeVariant Current { get; }

    /// <summary>Sets the requested variant (Light, Dark or Default for "follow the system").</summary>
    void SetTheme(ThemeVariant variant);
}
