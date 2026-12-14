using System.Globalization;
using System.Text;
using Veil.App.Resources;

namespace Veil.App.ViewModels;

/// <summary>Formats sizes and counts the way the clean files page shows them (Vietnamese: decimal comma, dot for thousands).</summary>
internal static class FileSizeFormatter
{
    private const double Step = 1024;

    private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("vi-VN");

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat[] _unitFormats =
    [
        CompositeFormat.Parse(Strings.Common_Size_Bytes_Format),
        CompositeFormat.Parse(Strings.Common_Size_Kilobytes_Format),
        CompositeFormat.Parse(Strings.Common_Size_Megabytes_Format),
        CompositeFormat.Parse(Strings.Common_Size_Gigabytes_Format),
    ];

    /// <summary>Formats a number with the thousands separator, for example 8412 as "8.412".</summary>
    /// <param name="value">The number.</param>
    public static string FormatCount(int value) => value.ToString("N0", _culture);

    /// <summary>
    /// Formats a size with the largest fitting unit: a whole number from 10 up, one decimal below, for example
    /// "86 MB" and "2,1 MB". Bytes are always whole.
    /// </summary>
    /// <param name="bytes">The size in bytes (negative values count as 0).</param>
    public static string Format(long bytes)
    {
        double value = Math.Max(0, bytes);
        int unit = 0;
        while (unit < _unitFormats.Length - 1 && value >= Step)
        {
            value /= Step;
            unit++;
        }

        string number;
        if (unit == 0)
        {
            number = value.ToString("0", _culture);
        }
        else
        {
            double rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);

            // 1023.96 KB is shown as 1 MB, not as "1.024 KB".
            if (rounded >= Step && unit < _unitFormats.Length - 1)
            {
                rounded = Math.Round(rounded / Step, 1, MidpointRounding.AwayFromZero);
                unit++;
            }

            number = rounded >= 10 ? rounded.ToString("0", _culture) : rounded.ToString("0.0", _culture);
        }

        return string.Format(CultureInfo.CurrentCulture, _unitFormats[unit], number);
    }
}
