using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Veil.App.Views.Converters;

/// <summary>
/// Resolves an icon name (for example <c>broom</c>) to the <see cref="Geometry"/> resource
/// <c>Icon.&lt;name&gt;.&lt;variant&gt;</c> from Resources/Icons.axaml. The variant is the converter parameter.
/// </summary>
public sealed class IconGeometryConverter : IValueConverter
{
    /// <summary>Gets the shared instance for use from XAML.</summary>
    public static IconGeometryConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string name
            && parameter is string variant
            && Application.Current is { } application
            && application.TryGetResource($"Icon.{name}.{variant}", null, out var resource))
        {
            return resource as Geometry;
        }

        return null;
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
