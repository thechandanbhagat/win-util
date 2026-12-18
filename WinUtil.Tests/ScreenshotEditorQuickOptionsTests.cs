using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using WinUtil.Models;
using WinUtil.Views;
using Point = System.Windows.Point;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void EditorQuickOptionsApplyToNewAndSelectedAnnotations() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));

        try
        {
            var initialPixels = Pixels(window.RenderedImage);
            var blue = window.ColorPicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, "#FF52A8FF"));
            SelectQuickOption(blue);
            SelectQuickOption(window.StrokePicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, 12d)));
            TestAssert.Equal("#FF52A8FF", window.Options.Color);
            TestAssert.Equal(12d, window.Options.StrokeWidth);
            TestAssert.False(window.HasUnsavedChanges);
            TestAssert.SequenceEqual(initialPixels, Pixels(window.RenderedImage));

            window.CommitAnnotation(new Point(12, 12), new Point(120, 72));
            var original = TestAssert.Single(window.Annotations);
            TestAssert.Equal((Color)ColorConverter.ConvertFromString(window.Options.Color), original.Color);
            TestAssert.Equal(window.Options.StrokeWidth, original.StrokeWidth);
            TestAssert.Equal<int?>(0, window.SelectAnnotationAt(new Point(66, 42)));

            var green = window.ColorPicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, "#FF71E5A0"));
            SelectQuickOption(green);
            TestAssert.True(green.IsSelected);
            TestAssert.False(blue.IsSelected);
            TestAssert.Equal((Color)ColorConverter.ConvertFromString((string)green.Tag), TestAssert.Single(window.Annotations).Color);
            SelectQuickOption(window.StrokePicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, ScreenshotEditorOptions.MaximumStrokeWidth)));
            TestAssert.Equal(ScreenshotEditorOptions.MaximumStrokeWidth, TestAssert.Single(window.Annotations).StrokeWidth);

            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(original.StrokeWidth, TestAssert.Single(window.Annotations).StrokeWidth);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(original, TestAssert.Single(window.Annotations));
            window.SelectAnnotationAt(new Point(66, 42));
            TestAssert.True(blue.IsSelected);
            TestAssert.False(green.IsSelected);
            TestAssert.Equal(original.StrokeWidth, (double)window.StrokePicker.SelectedValue);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void EditorQuickOptionsRestoreCustomAndBoundaryPreferences() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();

        foreach (var saved in new ScreenshotEditorOptions?[]
        {
            null,
            new() { Color = string.Empty, StrokeWidth = 0, FontSize = 0, BlurRadius = 0 },
            new() { Color = "#801234AB", StrokeWidth = 17.5, FontSize = 30.5, BlurRadius = 15.5 },
            new() { StrokeWidth = double.MaxValue, FontSize = double.MaxValue, BlurRadius = double.MaxValue },
            new() { StrokeWidth = double.NaN, FontSize = double.NaN, BlurRadius = double.NaN }
        })
        {
            var expected = (saved ?? new ScreenshotEditorOptions()).Normalize();
            var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi), saved);

            try
            {
                TestAssert.Equal(expected.Color, (string)window.ColorPicker.SelectedValue);
                TestAssert.Equal(expected.StrokeWidth, (double)window.StrokePicker.SelectedValue);
                TestAssert.Equal(expected.FontSize, (double)window.FontSizePicker.SelectedValue);
                TestAssert.Equal(expected.BlurRadius, (double)window.BlurPicker.SelectedValue);
                TestAssert.Equal(1, window.ColorPicker.SelectedItems.Count);
                TestAssert.Equal(1, window.StrokePicker.SelectedItems.Count);
                window.CommitAnnotation(new Point(12, 12), new Point(120, 72));
                var colorCount = window.ColorPicker.Items.Count;
                var strokeCount = window.StrokePicker.Items.Count;
                window.ColorPicker.SelectedValue = "#FFFFFFFF";
                window.StrokePicker.SelectedValue = 8d;
                window.SelectAnnotationAt(new Point(66, 42));
                TestAssert.Equal(expected.Color, (string)window.ColorPicker.SelectedValue);
                TestAssert.Equal(expected.StrokeWidth, (double)window.StrokePicker.SelectedValue);
                TestAssert.Equal(colorCount, window.ColorPicker.Items.Count);
                TestAssert.Equal(strokeCount, window.StrokePicker.Items.Count);

                var reopened = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi), window.Options);

                try
                {
                    TestAssert.Equal(window.Options, reopened.Options);
                    TestAssert.Equal(expected.Color, (string)reopened.ColorPicker.SelectedValue);
                    TestAssert.Equal(expected.StrokeWidth, (double)reopened.StrokePicker.SelectedValue);
                    TestAssert.Equal(expected.FontSize, (double)reopened.FontSizePicker.SelectedValue);
                    TestAssert.Equal(expected.BlurRadius, (double)reopened.BlurPicker.SelectedValue);
                }
                finally
                {
                    reopened.CloseAfterConfirmation();
                }
            }
            finally
            {
                window.CloseAfterConfirmation();
            }
        }
    });

    internal static void EditorQuickOptionsFitAboveTheCanvasAtSupportedWindowSizes() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { Color = "#FF123ABC", StrokeWidth = 17.5, FontSize = 30.5, BlurRadius = 15.5 });

        try
        {
            window.CommitAnnotation(new Point(12, 12), new Point(120, 72));
            window.Show();
            TestAssert.True(window.EditorToolbar.IsAncestorOf(window.ColorPicker));
            TestAssert.True(window.EditorToolbar.IsAncestorOf(window.StrokePicker));

            foreach (var width in new[] { window.Width, window.MinWidth })
            {
                window.Width = width;

                foreach (var tool in new[] { window.ArrowTool, window.SelectTool, window.TextTool, window.BlurTool, window.CropTool })
                {
                    tool.IsChecked = true;

                    if (tool == window.SelectTool)
                    {
                        window.SelectAnnotationAt(new Point(66, 42));
                    }

                    window.UpdateLayout();
                    var toolbarBounds = new Rect(window.EditorToolbar.RenderSize);

                    foreach (var picker in new[] { window.ColorPicker, window.StrokePicker, window.FontSizePicker, window.BlurPicker }.Where(picker => picker.IsVisible))
                    {
                        foreach (var item in picker.Items.Cast<ListBoxItem>())
                        {
                            TestAssert.True(item.IsVisible);
                            TestAssert.True(item.ActualWidth > 0);
                            TestAssert.True(toolbarBounds.Contains(item.TransformToAncestor(window.EditorToolbar).TransformBounds(new Rect(item.RenderSize))));
                            TestAssert.True(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(item)));
                            TestAssert.True(item.ToolTip is string);
                        }
                    }

                    foreach (var command in window.QuickOptionsToolbar.Children.OfType<FrameworkElement>().Where(element => element.IsVisible))
                    {
                        TestAssert.True(toolbarBounds.Contains(command.TransformToAncestor(window.EditorToolbar).TransformBounds(new Rect(command.RenderSize))));
                    }

                    var toolbarBottom = window.EditorToolbar.TranslatePoint(new Point(0, window.EditorToolbar.ActualHeight), window).Y;
                    TestAssert.True(toolbarBottom <= window.ImageScrollViewer.TranslatePoint(new Point(), window).Y);
                }
            }
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void EditorQuickTextAndBlurPresetsApplyToDraftsAndSelectedMarks() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { FontSize = 17.5, BlurRadius = 6.5 });

        try
        {
            window.BeginTextEntry(new Point(8, 8));
            window.AnnotationTextBox.Text = "Label";
            SelectQuickOption(window.FontSizePicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, 32d)));
            TestAssert.Equal(32d, window.AnnotationTextBox.FontSize);
            window.FinishTextEntry(commit: true);
            TestAssert.Equal(32d, TestAssert.Single(window.Annotations).FontSize);
            window.SelectAnnotationAt(new Point(10, 10));
            SelectQuickOption(window.FontSizePicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, 17.5d)));
            TestAssert.Equal(17.5d, TestAssert.Single(window.Annotations).FontSize);

            window.BlurTool.IsChecked = true;
            SelectQuickOption(window.BlurPicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, 8d)));
            window.CommitAnnotation(new Point(40, 50), new Point(120, 90));
            TestAssert.Equal(8d, window.Annotations.Last().BlurRadius);
            var original = window.RenderedImage;
            window.SelectAnnotationAt(new Point(80, 70));
            SelectQuickOption(window.BlurPicker.Items.Cast<ListBoxItem>().Single(item => Equals(item.Tag, 6.5d)));
            TestAssert.Equal(6.5d, window.Annotations.Last().BlurRadius);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(8d, window.Annotations.Last().BlurRadius);
            TestAssert.SequenceEqual(Pixels(original), Pixels(window.RenderedImage));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    private static void SelectQuickOption(ListBoxItem item)
    {
        var picker = (ListBox)ItemsControl.ItemsControlFromItemContainer(item);
        var peer = new ListBoxItemAutomationPeer(item, new ListBoxAutomationPeer(picker));
        var selection = (ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem);
        selection.Select();
    }
}
