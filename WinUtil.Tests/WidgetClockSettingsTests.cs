using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class SettingsWindowTests
{
    internal static void WidgetClockAndFadeOptionsLoadPreviewAndSave() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var store = new SettingsStore(directory.PathFor("settings.json"));
        var initial = WidgetSettings.Default with
        {
            Use24HourClock = false,
            DateFormat = WidgetDateFormat.Short,
            AutoHideDelaySeconds = WidgetSettings.NeverAutoHideDelaySeconds
        };
        var window = new SettingsWindow(store, initial, _ => null, _ => { }, () => { }, _ => null);

        try
        {
            window.Show();
            TestAssert.True(window.Use24HourClockCheckBox.IsChecked == false);
            TestAssert.Equal(WidgetSettings.SupportedAutoHideDelaySeconds.Count, window.AutoHideDelayComboBox.Items.Count);
            TestAssert.Equal("Never", (string)window.AutoHideDelayComboBox.SelectedItem);
            TestAssert.Equal((int)WidgetDateFormat.Short, window.DateFormatComboBox.SelectedIndex);
            TestAssert.Equal((string)window.DateFormatComboBox.SelectedItem, window.WidgetPreviewDateText.Text);

            window.DateFormatComboBox.SelectedIndex = (int)WidgetDateFormat.Numeric;
            TestAssert.Equal(DateTime.Now.ToString("d", CultureInfo.CurrentCulture), window.WidgetPreviewDateText.Text);
            window.Use24HourClockCheckBox.IsChecked = true;
            window.AutoHideDelayComboBox.SelectedIndex = 0;

            FindDescendants<Button>(window).Single(button => Equals(button.Content, "Save changes"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var saved = store.Load().Settings;
            TestAssert.True(saved.Use24HourClock);
            TestAssert.Equal(WidgetDateFormat.Numeric, saved.DateFormat);
            TestAssert.Equal(WidgetSettings.SupportedAutoHideDelaySeconds[0], saved.AutoHideDelaySeconds);
        }
        finally
        {
            window.Close();
        }
    });
}
