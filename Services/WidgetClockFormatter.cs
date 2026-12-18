using System.Globalization;
using WinUtil.Models;

namespace WinUtil.Services;

internal static class WidgetClockFormatter
{
    internal static string FormatTime(DateTime time, WidgetSettings settings, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(culture);
        var format = (settings.Use24HourClock, settings.ShowSeconds) switch
        {
            (true, true) => "HH:mm:ss",
            (true, false) => "HH:mm",
            (false, true) => "h:mm:ss tt",
            (false, false) => "h:mm tt"
        };

        return time.ToString(format, culture);
    }

    internal static string FormatDate(DateTime date, WidgetDateFormat format, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        return date.ToString(format switch
        {
            WidgetDateFormat.Short => "ddd, d MMM",
            WidgetDateFormat.Numeric => "d",
            _ => "dddd, d MMMM"
        }, culture);
    }
}
