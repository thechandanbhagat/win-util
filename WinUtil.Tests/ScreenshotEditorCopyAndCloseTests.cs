using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    internal static void CopyAndCloseExportsPendingTextAndCloses() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        BitmapSource? copied = null;
        BitmapSource? exported = null;
        var window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi),
            promptClose: () => throw new InvalidOperationException("Copy & close prompted after export."),
            copyImage: image => copied = image);
        window.ImageExported += image => exported = image;

        try
        {
            window.Show();
            window.CopyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TestAssert.True(window.IsVisible);
            var initial = Pixels(copied!);
            window.BeginTextEntry(new Point(10, 10));
            window.AnnotationTextBox.Text = "Ready to share";
            window.CopyAndCloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            TestAssert.False(window.IsVisible);
            TestAssert.False(window.HasUnsavedChanges);
            TestAssert.Equal("Ready to share", TestAssert.Single(window.Annotations).Text);
            TestAssert.Equal(copied, exported);
            TestAssert.SequenceEqual(Pixels(window.RenderedImage), Pixels(copied!));
            TestAssert.False(initial.SequenceEqual(Pixels(copied!)));
        }
        finally
        {
            window.CloseAfterConfirmation();
        }
    });

    internal static void CopyAndCloseKeepsNewerEditsAndClipboardFailuresOpen() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var clipboardLocked = true;
        var startDraftDuringRetry = false;
        BitmapSource? copied = null;
        ScreenshotEditorWindow? window = null;
        window = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi), copyImage: image =>
        {
            if (clipboardLocked)
            {
                throw new ExternalException("Clipboard locked.");
            }

            if (startDraftDuringRetry)
            {
                startDraftDuringRetry = false;
                window!.Dispatcher.BeginInvoke(() =>
                {
                    window.BeginTextEntry(new Point(15, 15));
                    window.AnnotationTextBox.Text = "New draft";
                });
                throw new ExternalException("Retry copy.");
            }

            copied = image;
        });

        try
        {
            window.Show();
            window.CommitAnnotation(new Point(10, 10), new Point(50, 50));
            var original = Pixels(window.RenderedImage);
            var failedCopy = window.CopyImageAsync(closeAfterCopy: true);
            TestAssert.False(window.CopyButton.IsEnabled);
            TestAssert.False(window.CopyAndCloseButton.IsEnabled);
            CompleteTask(failedCopy);
            TestAssert.True(window.IsVisible);
            TestAssert.True(window.HasUnsavedChanges);
            TestAssert.True(window.CopyAndCloseButton.IsEnabled);
            TestAssert.True(window.StatusText.Text.StartsWith("Could not copy", StringComparison.Ordinal));

            clipboardLocked = false;
            startDraftDuringRetry = true;
            CompleteTask(window.CopyImageAsync(closeAfterCopy: true));
            TestAssert.SequenceEqual(original, Pixels(copied!));
            TestAssert.True(window.IsVisible);
            TestAssert.True(window.HasUnsavedChanges);
            TestAssert.Equal("New draft", window.AnnotationTextBox.Text);
            CompleteTask(window.CopyImageAsync(closeAfterCopy: true));
            TestAssert.False(window.IsVisible);
            TestAssert.False(original.SequenceEqual(Pixels(copied!)));
        }
        finally
        {
            window.CloseAfterConfirmation();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    });
}
