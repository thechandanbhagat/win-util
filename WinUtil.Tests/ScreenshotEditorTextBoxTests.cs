using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void TextBoxMoveAndWrapSurviveCopyAndPngExport() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var source = CreateImage(512, 256, StandardDpi);
        BitmapSource? copied = null;
        var window = new ScreenshotEditorWindow(source, copyImage: image => copied = image);

        try
        {
            var background = Pixels(window.RenderedImage);
            window.Show();
            window.BeginTextEntry(new Point(24, 24));
            window.AnnotationTextBox.Text = "Move this text box and wrap the entire phrase across several lines";
            window.ResizeTextDraft(-240);
            window.MoveTextDraft(new Vector(32, 24));
            window.UpdateLayout();
            TestAssert.True(window.AnnotationTextBox.LineCount > 1);
            TestAssert.True(window.TextMoveThumb.IsVisible);
            TestAssert.True(window.TextWidthThumb.IsVisible);
            var widthBeforeKey = window.AnnotationTextBox.Width;
            void PressArrow(UIElement grip, Key key)
            {
                var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent
                };
                grip.RaiseEvent(keyEvent);
                TestAssert.True(keyEvent.Handled);
            }
            PressArrow(window.TextMoveThumb, Key.Right);
            PressArrow(window.TextWidthThumb, Key.Left);
            TestAssert.True(window.AnnotationTextBox.Width < widthBeforeKey);
            window.UpdateLayout();
            var wrapWidth = window.AnnotationTextBox.ViewportWidth;
            var caret = window.AnnotationTextBox.GetRectFromCharacterIndex(0);
            var draftOrigin = window.AnnotationTextBox.TranslatePoint(caret.TopLeft, window.TextOverlayCanvas);
            CompleteTask(window.CopyImageAsync());

            var text = TestAssert.Single(window.Annotations);
            TestAssert.Equal(new Point(57, 48), text.Start);
            TestAssert.Equal(text.Start, text.End);
            TestAssert.True(text.TextWidth is > 0 and < 150);
            TestAssert.Equal<double?>(text.TextWidth, wrapWidth);
            TestAssert.Equal(text.Start.X, draftOrigin.X);
            TestAssert.False(window.HasUnsavedChanges);
            var copiedPixels = Pixels(copied!);
            var belowFirstLine = ((int)text.Start.Y + (int)Math.Ceiling(text.FontSize * 2)) * source.PixelWidth * BytesPerPixel;
            TestAssert.False(background.AsSpan(belowFirstLine).SequenceEqual(copiedPixels.AsSpan(belowFirstLine)));
            var path = directory.PathFor("wrapped.png");
            window.SavePng(path);
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            TestAssert.SequenceEqual(copiedPixels, Pixels(new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0)));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void TextBoxDraftMovementCanCancelOrCommitAsOneEdit() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var window = new ScreenshotEditorWindow(CreateImage(512, 256, StandardDpi));

        try
        {
            window.RectangleTool.IsChecked = true;
            window.CommitAnnotation(new Point(8, 8), new Point(80, 50));
            var otherMarks = Pixels(window.RenderedImage);
            window.BeginTextEntry(new Point(30, 30));
            window.AnnotationTextBox.Text = "Original label for review";
            window.FinishTextEntry(commit: true);
            window.SavePng(directory.PathFor("original.png"));
            var original = window.Annotations[1];
            var originalPixels = Pixels(window.RenderedImage);
            TestAssert.Equal<int?>(1, window.SelectAnnotationAt(new Point(32, 32)));
            window.BeginSelectedTextEdit();
            TestAssert.False(window.HasUnsavedChanges);
            window.MoveTextDraft(new Vector(50, 30));
            window.ResizeTextDraft(-40);
            TestAssert.True(window.HasUnsavedChanges);
            TestAssert.SequenceEqual(otherMarks, Pixels(window.RenderedImage));
            TestAssert.Equal(original, window.Annotations[1]);
            window.FinishTextEntry(commit: false);
            TestAssert.False(window.HasUnsavedChanges);
            TestAssert.SequenceEqual(originalPixels, Pixels(window.RenderedImage));

            window.BeginSelectedTextEdit();
            window.MoveTextDraft(new Vector(50, 30));
            window.ResizeTextDraft(-40);
            window.AnnotationTextBox.Text = "Edited label";
            window.FinishTextEntry(commit: true);
            var changed = window.Annotations[1];
            TestAssert.Equal(new Point(80, 60), changed.Start);
            TestAssert.Equal(changed.Start, changed.End);
            TestAssert.Equal(original.TextWidth - 40d, changed.TextWidth);
            TestAssert.Equal("Edited label", changed.Text);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(original, window.Annotations[1]);
            TestAssert.SequenceEqual(originalPixels, Pixels(window.RenderedImage));
            TestAssert.False(window.HasUnsavedChanges);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void TextBoxUsesLocalCoordinatesAfterCropRotationAndResize() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));

        try
        {
            window.BeginTextEntry(new Point(10, 10));
            window.ResizeTextDraft(-60);
            window.AnnotationTextBox.Text = "Source coordinates";
            window.FinishTextEntry(commit: true);
            var original = TestAssert.Single(window.Annotations);
            window.CropImage(new Int32Rect(30, 0, 100, 80));
            window.RotateImageClockwise();
            window.ResizeImage(160, 200);
            window.SavePng(directory.PathFor("transformed.png"));
            TestAssert.Equal<int?>(0, window.SelectAnnotationAt(new Point(130, 10)));
            window.BeginSelectedTextEdit();
            TestAssert.False(window.HasUnsavedChanges);
            window.MoveTextDraft(new Vector(-8, 12));
            window.ResizeTextDraft(-16);
            window.FinishTextEntry(commit: true);
            var moved = TestAssert.Single(window.Annotations);
            TestAssert.Equal(new Point(16, 14), moved.Start);
            TestAssert.Equal(moved.Start, moved.End);
            TestAssert.Equal(original.TextWidth - 16d, moved.TextWidth);
            TestAssert.Equal(original.LocalToSource, moved.LocalToSource);
            window.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.Equal(original, TestAssert.Single(window.Annotations));
            TestAssert.False(window.HasUnsavedChanges);
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });
}
