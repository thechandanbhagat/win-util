using System.Windows;
using System.Windows.Input;
using WinUtil.Models;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void EditorRestoresTheRememberedToolAndTracksToolChanges() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { Tool = ScreenshotAnnotationKind.Rectangle });
        try
        {
            TestAssert.True(window.RectangleTool.IsChecked == true);
            TestAssert.Equal(window.InitialOptions, window.DrawingOptions);

            window.PenTool.IsChecked = true;
            TestAssert.Equal(ScreenshotAnnotationKind.Pen, window.DrawingOptions.Tool);

            window.SelectTool.IsChecked = true;
            TestAssert.Equal(ScreenshotAnnotationKind.Pen, window.DrawingOptions.Tool);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void EditorNudgesAndDuplicatesTheSelectedAnnotation() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { Tool = ScreenshotAnnotationKind.Rectangle });
        try
        {
            TestAssert.False(window.HandleSelectionKey(Key.Right, ModifierKeys.None));

            var start = new Point(40, 40);
            window.CommitAnnotation(start, new Point(100, 60));
            window.SelectAnnotationAt(new Point(40, 50));
            TestAssert.Equal(0, window.SelectedAnnotationIndex!.Value);

            TestAssert.True(window.HandleSelectionKey(Key.Right, ModifierKeys.None));
            TestAssert.True(window.HandleSelectionKey(Key.Down, ModifierKeys.Shift));
            TestAssert.Equal(new Point(41, 50), window.Annotations[0].Start);
            TestAssert.False(window.HandleSelectionKey(Key.Right, ModifierKeys.Alt));
            TestAssert.False(window.HandleSelectionKey(Key.A, ModifierKeys.None));

            TestAssert.True(window.HandleSelectionKey(Key.D, ModifierKeys.Control));
            TestAssert.Equal(2, window.Annotations.Count);
            TestAssert.Equal(1, window.SelectedAnnotationIndex!.Value);
            TestAssert.Equal(new Point(53, 62), window.Annotations[1].Start);
            TestAssert.Equal(new Point(41, 50), window.Annotations[0].Start);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void EditorConstrainsDrawnShapesWhileShiftIsHeld() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            new ScreenshotEditorOptions { Tool = ScreenshotAnnotationKind.Rectangle });
        try
        {
            window.BeginCanvasGesture(new Point(20, 20));
            window.PreviewCanvasGesture(new Point(80, 50), constrain: true);
            window.CompleteCanvasGesture(new Point(80, 50), constrain: true);
            TestAssert.Equal(new Point(80, 80), TestAssert.Single(window.Annotations).End);

            window.BeginCanvasGesture(new Point(100, 20));
            window.CompleteCanvasGesture(new Point(130, 40));
            TestAssert.Equal(new Point(130, 40), window.Annotations[1].End);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });
}
