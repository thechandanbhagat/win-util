using System.Drawing;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    private static readonly TimeSpan SlideSettleTime = TimeSpan.FromMilliseconds(400);

    internal static void TaskListerUsesTheTopOfTheSelectedWorkArea()
    {
        var portrait = new Rectangle(-1440, -1200, 1440, 2500);
        TestAssert.Equal(new Rectangle(-1440, -1200, 1440, 1500),
            TaskListerWindow.CalculateBounds(portrait, WidgetSettings.DefaultTaskListerHeightPercent));
        TestAssert.Equal(new Rectangle(-1440, -1200, 1440, 500), TaskListerWindow.CalculateBounds(portrait, int.MinValue));
        TestAssert.Equal(portrait, TaskListerWindow.CalculateBounds(portrait, int.MaxValue));
    }

    internal static void TaskListerShortcutOpensTheChecklistUsingCurrentSettings() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var view = new TaskListView(new TaskListStore(directory.PathFor("tasks.json")));
        var window = new TaskListerWindow(view, animationsEnabled: () => false);
        var widget = new WidgetWindow(WidgetSettings.Default, _ => { }, new ImportBatteryProvider(), new ImportAudioProvider());
        var app = (App)System.Windows.Application.Current;
        const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        var widgetField = typeof(App).GetField("widgetWindow", privateInstance)!;
        var taskListerField = typeof(App).GetField("taskListerWindow", privateInstance)!;
        var shortcutHandler = typeof(App).GetMethod("HandleShortcutAction", privateInstance)!;
        var previousWidget = widgetField.GetValue(app);
        var previousLister = taskListerField.GetValue(app);
        try
        {
            widgetField.SetValue(app, widget);
            taskListerField.SetValue(app, window);
            void ToggleFromShortcut() => shortcutHandler.Invoke(app, [SpotlightShortcuts.TaskListerBindingId]);
            ToggleFromShortcut();
            TestAssert.True(window.IsVisible);
            TestAssert.True(view.NewTaskTextBox.IsKeyboardFocused);
            var defaultHeight = window.ActualHeight;
            ToggleFromShortcut();
            TestAssert.False(window.IsVisible);

            widget.ApplySettings(WidgetSettings.Default with { TaskListerHeightPercent = WidgetSettings.MaximumTaskListerHeightPercent });
            ToggleFromShortcut();
            TestAssert.True(window.ActualHeight > defaultHeight);
            ToggleFromShortcut();
            TestAssert.False(window.IsVisible);
        }
        finally
        {
            taskListerField.SetValue(app, previousLister);
            widgetField.SetValue(app, previousWidget);
            window.Close();
            widget.AllowClose();
        }
    });

    internal static void TaskListerReopensOnEachPointerMonitorAndHonorsReducedMotion() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var pointer = Point.Empty;
        var window = new TaskListerWindow(new Border(), () => pointer, () => false);
        try
        {
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var area = screen.WorkingArea;
                pointer = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
                window.Toggle(WidgetSettings.DefaultTaskListerHeightPercent);
                TestAssert.True(window.IsVisible && window.Topmost && !window.ShowInTaskbar);
                TestAssert.Equal(0.0, window.SlideOffset.Y);
                var bounds = TaskListerWindow.CalculateBounds(area, WidgetSettings.DefaultTaskListerHeightPercent);
                var topLeft = window.PointToScreen(new System.Windows.Point());
                var bottomRight = window.PointToScreen(new System.Windows.Point(window.ActualWidth, window.ActualHeight));
                TestAssert.Equal(bounds.Left, (int)Math.Round(topLeft.X));
                TestAssert.Equal(bounds.Top, (int)Math.Round(topLeft.Y));
                TestAssert.Equal(bounds.Right, (int)Math.Round(bottomRight.X));
                TestAssert.Equal(bounds.Bottom, (int)Math.Round(bottomRight.Y));
                window.DismissButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TestAssert.False(window.IsVisible);
            }
        }
        finally { window.Close(); }
    });

    internal static void TaskListerReversesPendingDismissalAndHandlesEscape() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new TaskListerWindow(new Border(), animationsEnabled: () => true);
        try
        {
            window.Toggle(WidgetSettings.DefaultTaskListerHeightPercent);
            TestAssert.True(window.SlideOffset.HasAnimatedProperties);
            CompleteTask(Task.Delay(SlideSettleTime));
            TestAssert.Equal(0.0, window.SlideOffset.Y);
            window.Toggle(WidgetSettings.DefaultTaskListerHeightPercent);
            TestAssert.True(window.IsVisible && window.SlideOffset.HasAnimatedProperties);
            window.Toggle(WidgetSettings.DefaultTaskListerHeightPercent);
            CompleteTask(Task.Delay(SlideSettleTime));
            TestAssert.True(window.IsVisible);
            var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, source!, Environment.TickCount, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            window.RaiseEvent(escape);
            TestAssert.True(escape.Handled);
            CompleteTask(Task.Delay(SlideSettleTime));
            TestAssert.False(window.IsVisible);
        }
        finally { window.Close(); }
    });
}
