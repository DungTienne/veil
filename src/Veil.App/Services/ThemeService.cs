using Avalonia;
using Avalonia.Styling;

namespace Veil.App.Services;

/// <summary>Wraps <see cref="Application.RequestedThemeVariant"/>.</summary>
public sealed class ThemeService : IThemeService
{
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
}
