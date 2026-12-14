using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Veil.App.Views.Converters;

/// <summary>
/// For the selected item of a list whose view model property cannot be null: a list that loses its items (the view model
/// replaces the list) clears its selection, and this converter keeps that null from reaching the view model.
/// </summary>
public sealed class IgnoreNullConverter : IValueConverter
{
    /// <summary>Gets the shared instance for use from XAML.</summary>
    public static IgnoreNullConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value ?? BindingOperations.DoNothing;
}
