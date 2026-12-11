using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace Veil.App.Views.Converters;

/// <summary>Maps "is footer" to <see cref="Dock.Bottom"/> and everything else to <see cref="Dock.Top"/>.</summary>
public sealed class FooterDockConverter : IValueConverter
{
    /// <summary>Gets the shared instance for use from XAML.</summary>
    public static FooterDockConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Dock.Bottom : Dock.Top;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
