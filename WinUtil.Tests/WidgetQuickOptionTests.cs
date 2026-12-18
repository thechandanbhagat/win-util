using System.Globalization;
using System.Windows;
using WinUtil.Models;
using WinUtil.Services;

namespace WinUtil.Tests;

internal static class WidgetQuickOptionTests
{
    private const int UnsupportedFadeDelaySeconds = 15;
    private static readonly DateTime Afternoon = new(2026, 10, 16, 14, 5, 9);

    internal static void ClockFormatterHonoursHourCycleSecondsAndDateFormat()
    {
        var culture = CultureInfo.InvariantCulture;
        var settings = WidgetSettings.Default;

        TestAssert.Equal("14:05:09", WidgetClockFormatter.FormatTime(Afternoon, settings, culture));
        TestAssert.Equal("14:05", WidgetClockFormatter.FormatTime(Afternoon, settings with { ShowSeconds = false }, culture));
        TestAssert.Equal("2:05:09 PM", WidgetClockFormatter.FormatTime(Afternoon, settings with { Use24HourClock = false }, culture));
        TestAssert.Equal("2:05 PM", WidgetClockFormatter.FormatTime(Afternoon, settings with { Use24HourClock = false, ShowSeconds = false }, culture));
        TestAssert.Equal("12:00 AM", WidgetClockFormatter.FormatTime(Afternoon.Date, settings with { Use24HourClock = false, ShowSeconds = false }, culture));
        TestAssert.Equal("Friday, 16 October", WidgetClockFormatter.FormatDate(Afternoon, WidgetDateFormat.Long, culture));
        TestAssert.Equal("Fri, 16 Oct", WidgetClockFormatter.FormatDate(Afternoon, WidgetDateFormat.Short, culture));
        TestAssert.Equal("10/16/2026", WidgetClockFormatter.FormatDate(Afternoon, WidgetDateFormat.Numeric, culture));
    }

    internal static void NormalizeKeepsSupportedFadeDelaysAndDateFormats()
    {
        foreach (var delay in WidgetSettings.SupportedAutoHideDelaySeconds)
        {
            TestAssert.Equal(delay, (WidgetSettings.Default with { AutoHideDelaySeconds = delay }).Normalize().AutoHideDelaySeconds);
        }

        TestAssert.True(WidgetSettings.SupportedAutoHideDelaySeconds.Contains(WidgetSettings.NeverAutoHideDelaySeconds));
        TestAssert.Equal(WidgetSettings.DefaultAutoHideDelaySeconds,
            (WidgetSettings.Default with { AutoHideDelaySeconds = UnsupportedFadeDelaySeconds }).Normalize().AutoHideDelaySeconds);
        TestAssert.Equal(WidgetDateFormat.Short, (WidgetSettings.Default with { DateFormat = WidgetDateFormat.Short }).Normalize().DateFormat);
        TestAssert.Equal(WidgetDateFormat.Long, (WidgetSettings.Default with { DateFormat = (WidgetDateFormat)int.MaxValue }).Normalize().DateFormat);
    }

    internal static void BatteryIsLowOnlyOnBatteryPowerAtOrBelowTheLowLevel()
    {
        TestAssert.True(new BatteryDevice("Mouse", BatteryDevice.LowPercentage).IsLow);
        TestAssert.True(new BatteryDevice("Mouse", BatteryDevice.MinimumPercentage) { IsCharging = false, IsPluggedIn = false }.IsLow);
        TestAssert.False(new BatteryDevice("Mouse", BatteryDevice.LowPercentage + 1).IsLow);
        TestAssert.False(new BatteryDevice("Laptop", BatteryDevice.LowPercentage) { IsCharging = true }.IsLow);
        TestAssert.False(new BatteryDevice("Laptop", BatteryDevice.LowPercentage) { IsPluggedIn = true }.IsLow);
        TestAssert.False(new BatteryDevice("Keyboard", null).IsLow);
    }
}
