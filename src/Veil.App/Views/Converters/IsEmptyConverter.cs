using System.Collections;
using System.Globalization;
using Avalonia.Data.Converters;

namespace Veil.App.Views.Converters;

/// <summary>Maps an empty collection to true; anything else (including null) to false.</summary>
public sealed class IsEmptyConverter : IValueConverter
{
    /// <summary>Gets the shared instance for use from XAML.</summary>
    public static IsEmptyConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ICollection collection)
        {
            return collection.Count == 0;
        }

        if (value is IEnumerable enumerable)
        {
            return !enumerable.GetEnumerator().MoveNext();
        }

        return false;
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
