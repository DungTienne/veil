using System.Globalization;
using System.Text;
using Veil.App.Resources;

namespace Veil.App.ViewModels.Export;

/// <summary>Formats how long an export took for the result of the export screen: "14 giây", "2 phút 5 giây", "1 giờ 3 phút".</summary>
internal static class ExportDurationFormatter
{
    private const int SecondsPerMinute = 60;
    private const int SecondsPerHour = 3600;

    private static readonly CompositeFormat _secondsFormat = CompositeFormat.Parse(Strings.Export_Duration_Seconds_Format);
    private static readonly CompositeFormat _minutesFormat = CompositeFormat.Parse(Strings.Export_Duration_Minutes_Format);
    private static readonly CompositeFormat _minutesSecondsFormat = CompositeFormat.Parse(Strings.Export_Duration_MinutesSeconds_Format);
    private static readonly CompositeFormat _hoursFormat = CompositeFormat.Parse(Strings.Export_Duration_Hours_Format);
    private static readonly CompositeFormat _hoursMinutesFormat = CompositeFormat.Parse(Strings.Export_Duration_HoursMinutes_Format);

    /// <summary>Formats a duration rounded to whole seconds (at least one second, so it never says "0 giây").</summary>
    /// <param name="duration">How long the export took.</param>
    /// <returns>The text.</returns>
    public static string Format(TimeSpan duration)
    {
        int seconds = (int)Math.Max(1, Math.Round(duration.TotalSeconds, MidpointRounding.AwayFromZero));
        if (seconds < SecondsPerMinute)
        {
            return string.Format(CultureInfo.CurrentCulture, _secondsFormat, seconds);
        }

        if (seconds < SecondsPerHour)
        {
            int minutes = seconds / SecondsPerMinute;
            int rest = seconds % SecondsPerMinute;
            return rest == 0
                ? string.Format(CultureInfo.CurrentCulture, _minutesFormat, minutes)
                : string.Format(CultureInfo.CurrentCulture, _minutesSecondsFormat, minutes, rest);
        }

        int hours = seconds / SecondsPerHour;
        int minutesOfHour = seconds % SecondsPerHour / SecondsPerMinute;
        return minutesOfHour == 0
            ? string.Format(CultureInfo.CurrentCulture, _hoursFormat, hours)
            : string.Format(CultureInfo.CurrentCulture, _hoursMinutesFormat, hours, minutesOfHour);
    }
}
