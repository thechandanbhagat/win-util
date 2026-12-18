using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.ViewModels;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class SettingsWindowTests
{
    internal static void TaskListerDefaultsAndHeightLimitsSurviveSettingsLoad()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.PathFor("settings.json");
        var store = new SettingsStore(path);
        File.WriteAllText(path, "{}");
        var legacySettings = store.Load().Settings;
        TestAssert.Equal(WidgetSettings.DefaultTaskListerHeightPercent, legacySettings.TaskListerHeightPercent);
        TestAssert.Equal<GlobalShortcut?>(null, legacySettings.SpotlightShortcuts.TaskLister);

        foreach (var (value, expected) in new[]
        {
            (int.MinValue, WidgetSettings.MinimumTaskListerHeightPercent),
            (WidgetSettings.MaximumTaskListerHeightPercent, WidgetSettings.MaximumTaskListerHeightPercent),
            (int.MaxValue, WidgetSettings.MaximumTaskListerHeightPercent)
        })
        {
            store.Save(legacySettings with { TaskListerHeightPercent = value });
            TestAssert.Equal(expected, store.Load().Settings.TaskListerHeightPercent);
        }
    }

    internal static void TaskListerSettingsCaptureSaveAndReload() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var store = new SettingsStore(directory.PathFor("settings.json"));
        Action<ShortcutCaptureResult>? capture = null;
        var applied = new List<SpotlightShortcuts>();
        var window = new SettingsWindow(store, WidgetSettings.Default, shortcuts =>
        {
            applied.Add(shortcuts);
            return null;
        }, callback => capture = callback, () => { }, _ => null);

        try
        {
            ShowTaskListerSettings(window);
            var input = FindDescendants<TextBox>(window.TaskListerSettingsPanel).Single();
            TestAssert.Equal(ShortcutFormatter.UnassignedText, input.Text);
            TestAssert.Equal((double)WidgetSettings.DefaultTaskListerHeightPercent, window.TaskListerHeightSlider.Value);
            input.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, input)
            {
                RoutedEvent = Keyboard.GotKeyboardFocusEvent
            });
            TestAssert.True(capture is not null);
            capture!(ShortcutCaptureResult.Capture(TestPalette));
            window.TaskListerHeightSlider.Value = WidgetSettings.MaximumTaskListerHeightPercent;
            SaveSettings(window);
            TestAssert.Equal(TestPalette, applied.Single().TaskLister);
        }
        finally { window.Close(); }

        var saved = store.Load().Settings;
        var reopened = new SettingsWindow(store, saved, _ => null, _ => { }, () => { }, _ => null);
        try
        {
            ShowTaskListerSettings(reopened);
            TestAssert.Equal(ShortcutFormatter.Format(TestPalette), FindDescendants<TextBox>(reopened.TaskListerSettingsPanel).Single().Text);
            TestAssert.Equal((double)WidgetSettings.MaximumTaskListerHeightPercent, reopened.TaskListerHeightSlider.Value);
            var clear = FindDescendants<Button>(reopened.TaskListerSettingsPanel).Single(button => Equals(button.Content, "Clear"));
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SaveSettings(reopened);
            TestAssert.Equal<GlobalShortcut?>(null, store.Load().Settings.SpotlightShortcuts.TaskLister);
        }
        finally { reopened.Close(); }
    });

    internal static void TaskListerSettingsShowConflictsAndCancelEdits() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var store = new SettingsStore(directory.PathFor("settings.json"));
        var initial = WidgetSettings.Default with
        {
            SpotlightShortcuts = new SpotlightShortcuts { TaskLister = TestPalette }
        };
        store.Save(initial);
        var window = new SettingsWindow(store, initial, _ => throw new InvalidOperationException("A conflicting shortcut was applied."),
            _ => { }, () => { }, _ => null);
        try
        {
            ShowTaskListerSettings(window);
            var viewModel = (ShortcutSettingsViewModel)window.DataContext;
            viewModel.TaskLister.Shortcut = viewModel.Palette.Shortcut;
            window.TaskListerHeightSlider.Value = WidgetSettings.MinimumTaskListerHeightPercent;
            SaveSettings(window);
            TestAssert.True(window.IsVisible);
            TestAssert.Equal(Visibility.Visible, window.ShortcutErrorText.Visibility);
            TestAssert.True(window.ShortcutErrorText.Text.Contains("Alt+2", StringComparison.Ordinal));
            var cancel = FindDescendants<Button>(window).Single(button => button.IsCancel);
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.False(window.IsVisible);
            var saved = store.Load().Settings;
            TestAssert.Equal(TestPalette, saved.SpotlightShortcuts.TaskLister);
            TestAssert.Equal(initial.TaskListerHeightPercent, saved.TaskListerHeightPercent);
        }
        finally { window.Close(); }
    });

    private static void ShowTaskListerSettings(SettingsWindow window)
    {
        window.Show();
        window.SettingsNavigationListBox.SelectedItem = window.SettingsNavigationListBox.Items.Cast<ListBoxItem>()
            .Single(item => Equals(item.Content, "Task lister"));
        UpdateBindingsAndLayout(window);
        TestAssert.Equal(Visibility.Visible, window.TaskListerSettingsPanel.Visibility);
        TestAssert.Equal(Visibility.Collapsed, window.WidgetSettingsPanel.Visibility);
    }
}
