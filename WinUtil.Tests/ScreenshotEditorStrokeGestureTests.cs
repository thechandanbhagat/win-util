using System.Windows;
using System.Windows.Controls;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;
using PathShape = System.Windows.Shapes.Path;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void PenGesturePreviewsAndCommitsAClosedStrokeAsOneUndoStep() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.PenTool.IsChecked = true;
            var start = new Point(16, 20);
            var bend = new Point(80, 20);
            var turn = new Point(80, 75);
            TestAssert.True(window.BeginCanvasGesture(start));
            window.PreviewCanvasGesture(bend);
            window.PreviewCanvasGesture(bend);
            window.PreviewCanvasGesture(turn);
            window.PreviewCanvasGesture(start);
            var preview = (PathShape)window.AnnotationCanvas.Children.Cast<UIElement>().Single();
            TestAssert.Empty(window.Annotations);
            window.CompleteCanvasGesture(start);
            var stroke = TestAssert.Single(window.Annotations);
            TestAssert.Equal(ScreenshotAnnotationKind.Pen, stroke.Kind);
            TestAssert.Equal(start, stroke.Start);
            TestAssert.Equal(start, stroke.End);
            TestAssert.SequenceEqual(new[] { start, bend, turn, start }, stroke.Points);
            TestAssert.Equal(ScreenshotStrokeGeometry.CreateGeometry(stroke).ToString(), preview.Data.ToString());
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Empty(window.Annotations);
            window.RedoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(stroke, TestAssert.Single(window.Annotations));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void PenCancellationClearsSamplesAndTapsDrawOrSelectADot() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.PenTool.IsChecked = true;
            var start = new Point(30, 30);
            window.BeginCanvasGesture(start);
            window.PreviewCanvasGesture(new Point(50, 90));
            window.CancelSelectionDrag();
            window.CompleteCanvasGesture(new Point(60, 70));
            TestAssert.Empty(window.Annotations);
            TestAssert.Equal(0, window.AnnotationCanvas.Children.Count);
            TestAssert.False(window.HasUnsavedChanges);

            window.BeginCanvasGesture(start);
            window.CompleteCanvasGesture(start);
            TestAssert.SequenceEqual(new[] { start }, TestAssert.Single(window.Annotations).Points);
            window.BeginCanvasGesture(start);
            window.CompleteCanvasGesture(start);
            TestAssert.Equal<int?>(0, window.SelectedAnnotationIndex);
            TestAssert.Equal(1, window.Annotations.Count);
            var movedDot = new Point(40, 35);
            window.BeginCanvasGesture(start);
            window.CompleteCanvasGesture(movedDot);
            TestAssert.SequenceEqual(new[] { movedDot }, window.Annotations[0].Points);

            var tinyStart = new Point(60, 60);
            var tinyEnd = new Point(61, 60);
            window.BeginCanvasGesture(tinyStart);
            window.CompleteCanvasGesture(tinyEnd);
            TestAssert.SequenceEqual(new[] { tinyStart, tinyEnd }, window.Annotations[1].Points);

            var clippedStart = new Point(10, 30);
            window.BeginCanvasGesture(clippedStart);
            window.CompleteCanvasGesture(new Point(-10, 30));
            TestAssert.SequenceEqual(new[] { clippedStart, new Point(0, 30) }, window.Annotations[2].Points);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void PenSelectionMovesAndResizesTheEntireCurve() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            window.PenTool.IsChecked = true;
            var start = new Point(25, 25);
            var bend = new Point(55, 5);
            var end = new Point(85, 25);
            window.BeginCanvasGesture(start);
            window.PreviewCanvasGesture(bend);
            window.CompleteCanvasGesture(end);
            var midpoint = new Point(55, 15);
            TestAssert.Equal<int?>(0, window.SelectAnnotationAt(midpoint));
            var offset = new Vector(10, 10);
            TestAssert.True(window.BeginSelectionDrag(midpoint));
            window.CompleteSelectionDrag(midpoint + offset);
            var moved = TestAssert.Single(window.Annotations);
            TestAssert.SequenceEqual(new[] { start + offset, bend + offset, end + offset }, moved.Points);
            var resizedEnd = new Point(125, 65);
            TestAssert.True(window.BeginSelectionDrag(moved.End));
            window.CompleteSelectionDrag(resizedEnd);
            var resized = TestAssert.Single(window.Annotations);
            TestAssert.Equal(resizedEnd, resized.End);
            TestAssert.Equal(new Point(80, 15), resized.Points[1]);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(moved, TestAssert.Single(window.Annotations));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void LineGesturePreviewsEachStyleAndLetsUsersEditItsEndpoints() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            var left = new Point(20, 40);
            var right = new Point(110, 40);
            foreach (var style in Enum.GetValues<ScreenshotLineStyle>())
            {
                window.LineTool.IsChecked = true;
                window.LineStylePicker.SelectedValue = style;
                window.BeginCanvasGesture(left);
                window.PreviewCanvasGesture(right);
                var preview = (PathShape)window.AnnotationCanvas.Children.Cast<UIElement>().Single();
                window.CompleteCanvasGesture(right);
                var line = TestAssert.Single(window.Annotations);
                TestAssert.Equal(ScreenshotAnnotationKind.Line, line.Kind);
                TestAssert.Equal(style, line.LineStyle);
                var expectedPen = ScreenshotStrokeGeometry.CreatePen(line);
                TestAssert.Equal(ScreenshotStrokeGeometry.CreateGeometry(line).ToString(), preview.Data.ToString());
                TestAssert.SequenceEqual(expectedPen.DashStyle.Dashes, preview.StrokeDashArray);
                TestAssert.Equal(expectedPen.DashCap, preview.StrokeDashCap);

                TestAssert.Equal<int?>(0, window.SelectAnnotationAt(left));
                TestAssert.Equal(Visibility.Visible, window.LineStyleOptionPanel.Visibility);
                TestAssert.Equal(style, window.LineStylePicker.SelectedValue);
                var newRight = new Point(125, 65);
                TestAssert.True(window.BeginSelectionDrag(right));
                window.CompleteSelectionDrag(newRight);
                TestAssert.Equal(left, TestAssert.Single(window.Annotations).Start);
                TestAssert.Equal(newRight, TestAssert.Single(window.Annotations).End);
                var updated = style == ScreenshotLineStyle.Double ? ScreenshotLineStyle.Dashed : ScreenshotLineStyle.Double;
                window.LineStylePicker.SelectedValue = updated;
                TestAssert.Equal(updated, TestAssert.Single(window.Annotations).LineStyle);
                window.DeleteSelectedAnnotation();
            }
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });
}
