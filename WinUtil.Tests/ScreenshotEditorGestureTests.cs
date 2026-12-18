using System.Windows;
using System.Windows.Controls;
using WinUtil.Models;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void ClickSelectsAndEditsWithoutLosingTheDrawingToolOrStyle() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.RectangleTool.IsChecked = true;
            window.CommitAnnotation(new Point(10, 10), new Point(50, 40));
            var original = window.Annotations[0];
            window.ArrowTool.IsChecked = true;
            window.ColorPicker.SelectedValue = "#FFFFFFFF";
            window.StrokePicker.SelectedValue = 8d;
            var arrowOptions = window.Options;
            var originalPixels = Pixels(window.RenderedImage);

            Gesture(new Point(30, 25), new Point(31, 25));
            TestAssert.Equal<int?>(0, window.SelectedAnnotationIndex);
            TestAssert.True(window.ArrowTool.IsChecked == true);
            TestAssert.Equal("Edit rectangle", window.ActiveToolText.Text);
            TestAssert.True(window.AnnotationCanvas.Children.Count > 0);
            TestAssert.SequenceEqual(originalPixels, Pixels(window.RenderedImage));
            window.StrokePicker.SelectedValue = 12d;
            TestAssert.Equal(original with { StrokeWidth = 12d }, window.Annotations[0]);
            TestAssert.Equal(arrowOptions, window.DrawingOptions);

            Gesture(new Point(30, 25), new Point(40, 35));
            TestAssert.Equal(new Point(20, 20), window.Annotations[0].Start);
            Gesture(new Point(60, 50), new Point(70, 65));
            TestAssert.Equal(new Point(70, 65), window.Annotations[0].End);
            Gesture(new Point(100, 10), new Point(120, 80));
            TestAssert.Equal<int?>(null, window.SelectedAnnotationIndex);
            TestAssert.Equal(ScreenshotAnnotationKind.Arrow, window.Annotations[1].Kind);
            TestAssert.Equal(arrowOptions.Color, window.Annotations[1].Color.ToString());
            TestAssert.Equal(arrowOptions.StrokeWidth, window.Annotations[1].StrokeWidth);
            TestAssert.Equal(arrowOptions, window.Options);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(1, window.Annotations.Count);

            void Gesture(Point start, Point end)
            {
                TestAssert.True(window.BeginCanvasGesture(start));
                window.CompleteCanvasGesture(end);
            }
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void DrawingGesturesDistinguishOverlappingMarksEmptySpaceAndCancellation() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            var centre = new Point(40, 40);
            window.RectangleTool.IsChecked = true;
            window.CommitAnnotation(new Point(20, 20), new Point(90, 70));
            window.EllipseTool.IsChecked = true;
            window.BeginCanvasGesture(centre);
            window.CompleteCanvasGesture(new Point(80, 65));
            TestAssert.Equal(ScreenshotAnnotationKind.Ellipse, window.Annotations[1].Kind);
            window.BeginCanvasGesture(centre);
            window.CompleteCanvasGesture(centre);
            TestAssert.Equal<int?>(1, window.SelectedAnnotationIndex);

            var blank = new Point(150, 95);
            window.BeginCanvasGesture(blank);
            window.CancelSelectionDrag();
            window.CompleteCanvasGesture(centre);
            TestAssert.Equal<int?>(1, window.SelectedAnnotationIndex);
            window.BeginCanvasGesture(blank);
            window.CompleteCanvasGesture(blank);
            TestAssert.Equal<int?>(null, window.SelectedAnnotationIndex);
            TestAssert.Equal(2, window.Annotations.Count);
            TestAssert.True(window.EllipseTool.IsChecked == true);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });
}
