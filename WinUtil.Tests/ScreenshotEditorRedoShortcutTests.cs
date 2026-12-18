using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void EditorRedoesWithCtrlYAndCtrlShiftZ() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.CommitAnnotation(new Point(16, 16), new Point(120, 80));

            foreach (var (key, modifiers) in new[]
            {
                (Key.Y, ModifierKeys.Control),
                (Key.Z, ModifierKeys.Control | ModifierKeys.Shift)
            })
            {
                window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TestAssert.Equal(0, window.Annotations.Count());
                TestAssert.True(window.HandleRedoKey(key, modifiers));
                TestAssert.Equal(1, window.Annotations.Count());
            }

            TestAssert.False(window.HandleRedoKey(Key.Y, ModifierKeys.Control));
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.False(window.HandleRedoKey(Key.Z, ModifierKeys.Control));
            TestAssert.False(window.HandleRedoKey(Key.Y, ModifierKeys.None));
            TestAssert.Equal(0, window.Annotations.Count());
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });
}
