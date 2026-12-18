using System.IO;
using System.Windows;
using System.Windows.Controls;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class SettingsWindowTests
{
    internal static void SaveWithoutPasswordCharactersShowsThePasswordPageError() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var settingsPath = directory.PathFor("settings.json");
        var window = new SettingsWindow(new SettingsStore(settingsPath), WidgetSettings.Default, _ => null, _ => { }, () => { }, _ => null);

        try
        {
            window.Show();
            TestAssert.Equal(Visibility.Visible, window.WidgetSettingsPanel.Visibility);

            foreach (var checkBox in new[]
            {
                window.PasswordIncludesDigitsCheckBox,
                window.PasswordIncludesLowercaseCheckBox,
                window.PasswordIncludesSymbolsCheckBox,
                window.PasswordIncludesUppercaseCheckBox
            })
            {
                checkBox.IsChecked = false;
            }

            var saveButton = FindDescendants<Button>(window).Single(button => Equals(button.Content, "Save changes"));
            saveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            TestAssert.True(window.IsVisible);
            TestAssert.Equal(Visibility.Visible, window.PasswordSettingsPanel.Visibility);
            TestAssert.Equal(Visibility.Collapsed, window.WidgetSettingsPanel.Visibility);
            TestAssert.Equal(Visibility.Visible, window.PasswordCharacterSetErrorText.Visibility);
            TestAssert.False(File.Exists(settingsPath));
        }
        finally
        {
            window.Close();
        }
    });
}
