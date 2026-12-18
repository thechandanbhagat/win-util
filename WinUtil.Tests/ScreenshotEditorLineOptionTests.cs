using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void EditorPenAndLineControlsWorkAtMinimumWindowSize() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.Show();
            window.AnnotationCanvas.Focus();

            foreach (var (key, tool) in new[] { (Key.P, window.PenTool), (Key.L, window.LineTool) })
            {
                var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent
                };
                window.AnnotationCanvas.RaiseEvent(press);
                TestAssert.True(press.Handled);
                TestAssert.True(tool.IsChecked == true);
                TestAssert.True(window.StrokeOptionPanel.IsVisible);
                TestAssert.True(window.ColorOptionPanel.IsVisible);
                TestAssert.Equal(key == Key.L, window.LineStyleOptionPanel.IsVisible);
            }

            window.UpdateLayout();
            var toolbarBounds = new Rect(window.EditorToolbar.RenderSize);
            var choices = window.LineStylePicker.Items.Cast<ListBoxItem>().ToArray();
            TestAssert.SequenceEqual(Enum.GetValues<ScreenshotLineStyle>(), choices.Select(item => (ScreenshotLineStyle)item.Tag));
            foreach (var item in choices)
            {
                TestAssert.True(item.IsVisible && item.ActualWidth > 0);
                TestAssert.True(toolbarBounds.Contains(item.TransformToAncestor(window.EditorToolbar).TransformBounds(new Rect(item.RenderSize))));
                TestAssert.True(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(item)));
            }

            window.ToolRail.ScrollToBottom();
            window.UpdateLayout();
            var blurBounds = window.BlurTool.TransformToAncestor(window.ToolRail).TransformBounds(new Rect(window.BlurTool.RenderSize));
            TestAssert.True(new Rect(window.ToolRail.RenderSize).Contains(blurBounds));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void EditorLineStyleEditsPreserveDrawingPreference() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { LineStyle = ScreenshotLineStyle.Dashed });
        try
        {
            window.LineTool.IsChecked = true;
            TestAssert.Equal(ScreenshotLineStyle.Dashed, (ScreenshotLineStyle)window.LineStylePicker.SelectedValue);
            var start = new Point(16, 16);
            var end = new Point(120, 16);
            window.CommitAnnotation(start, end);
            TestAssert.Equal(ScreenshotLineStyle.Dashed, TestAssert.Single(window.Annotations).LineStyle);

            window.LineStylePicker.SelectedValue = ScreenshotLineStyle.Dotted;
            window.SelectAnnotationAt(start);
            TestAssert.Equal(ScreenshotLineStyle.Dashed, (ScreenshotLineStyle)window.LineStylePicker.SelectedValue);
            window.LineStylePicker.SelectedValue = ScreenshotLineStyle.Double;
            TestAssert.Equal(ScreenshotLineStyle.Double, TestAssert.Single(window.Annotations).LineStyle);
            TestAssert.Equal(ScreenshotLineStyle.Dotted, window.DrawingOptions.LineStyle);

            window.SelectAnnotationAt(new Point(140, 80));
            TestAssert.Equal(ScreenshotLineStyle.Dotted, (ScreenshotLineStyle)window.LineStylePicker.SelectedValue);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(ScreenshotLineStyle.Dashed, TestAssert.Single(window.Annotations).LineStyle);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void LineStylePreferenceRoundTripsAndMergesAcrossEditors()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.PathFor("settings.json");
        File.WriteAllText(path, """{ "ScreenshotEditor": { "StrokeWidth": 8 } }""");
        var store = new SettingsStore(path);
        var initial = store.Load().Settings.ScreenshotEditor;
        TestAssert.Equal(ScreenshotLineStyle.Solid, initial.LineStyle);
        TestAssert.Equal(8d, initial.StrokeWidth);

        foreach (var style in Enum.GetValues<ScreenshotLineStyle>())
        {
            store.Save(WidgetSettings.Default with { ScreenshotEditor = initial with { LineStyle = style } });
            TestAssert.Equal(style, new SettingsStore(path).Load().Settings.ScreenshotEditor.LineStyle);
        }

        var dashed = initial with { LineStyle = ScreenshotLineStyle.Dashed };
        var wide = initial with { StrokeWidth = ScreenshotEditorOptions.MaximumStrokeWidth };
        var expected = wide with { LineStyle = ScreenshotLineStyle.Dashed };
        TestAssert.Equal(expected, wide.MergeChanges(initial, dashed));
        TestAssert.Equal(expected, dashed.MergeChanges(initial, wide));
        TestAssert.Equal(ScreenshotLineStyle.Solid, (initial with { LineStyle = (ScreenshotLineStyle)int.MaxValue }).Normalize().LineStyle);
    }
}
