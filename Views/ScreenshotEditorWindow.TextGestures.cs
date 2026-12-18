using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Canvas = System.Windows.Controls.Canvas;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Mouse = System.Windows.Input.Mouse;
using Point = System.Windows.Point;

namespace WinUtil.Views;

public partial class ScreenshotEditorWindow
{
    private const double TextGripGap = 2;
    private const double TextGripKeyStep = 1;
    private const double TextGripLargeKeyStep = 10;
    private Point? previousTextGripPointer;

    private void HandleTextDraftLayoutUpdated(object? sender, EventArgs e)
    {
        if (textAnchor is null || TextGripBar.ActualWidth <= 0 || TextGripBar.ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Min(1 / ViewScale, Math.Min(document.Width / TextGripBar.ActualWidth, document.Height / TextGripBar.ActualHeight));
        var width = TextGripBar.ActualWidth * scale;
        var height = TextGripBar.ActualHeight * scale;
        var bounds = TextInputPanel.TransformToAncestor(TextOverlayCanvas).TransformBounds(new Rect(TextInputPanel.RenderSize));
        var gap = TextGripGap * scale;
        var top = bounds.Top >= height + gap ? bounds.Top - height - gap : bounds.Bottom + gap;
        var left = Math.Clamp(bounds.Right - width, 0, Math.Max(0, document.Width - width));
        top = Math.Clamp(top, 0, Math.Max(0, document.Height - height));

        if (TextGripScale.ScaleX != scale)
        {
            TextGripScale.ScaleX = scale;
            TextGripScale.ScaleY = scale;
        }

        if (Canvas.GetLeft(TextGripBar) != left) { Canvas.SetLeft(TextGripBar, left); }
        if (Canvas.GetTop(TextGripBar) != top) { Canvas.SetTop(TextGripBar, top); }

        var widthAxis = TextInputPanel.RenderTransform.Value.Transform(new Vector(1, 0));
        TextWidthThumb.Cursor = Math.Abs(widthAxis.X) >= Math.Abs(widthAxis.Y) ? Cursors.SizeWE : Cursors.SizeNS;
    }

    private void HandleTextGripDragStarted(object sender, DragStartedEventArgs e)
    {
        previousTextGripPointer = Mouse.GetPosition(TextOverlayCanvas);
        e.Handled = true;
    }

    private void HandleTextGripDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (previousTextGripPointer is not Point previous || textAnchor is null) { return; }

        // Thumb deltas are relative to the grip, which moves as the text reflows.
        var current = Mouse.GetPosition(TextOverlayCanvas);
        previousTextGripPointer = current;
        AdjustDraftFromGrip(e.OriginalSource, current - previous);
        e.Handled = true;
    }

    private void HandleTextGripDragCompleted(object sender, DragCompletedEventArgs e)
    {
        previousTextGripPointer = null;
        if (textAnchor is not null) { AnnotationTextBox.Focus(); }
        e.Handled = true;
    }

    private void HandleTextGripKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift) || textAnchor is null) { return; }
        var step = Keyboard.Modifiers == ModifierKeys.Shift ? TextGripLargeKeyStep : TextGripKeyStep;
        var delta = e.Key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            Key.Down => new Vector(0, step),
            _ => default
        };
        if (delta == default) { return; }

        AdjustDraftFromGrip(e.OriginalSource, delta);
        e.Handled = true;
    }

    private void AdjustDraftFromGrip(object grip, Vector outputDelta)
    {
        if (grip == TextMoveThumb)
        {
            MoveTextDraft(outputDelta);
        }
        else if (grip == TextWidthThumb)
        {
            var inverse = TextInputPanel.RenderTransform.Value;
            inverse.Invert();
            var widthDelta = inverse.Transform(outputDelta).X;
            if (widthDelta != 0) { ResizeTextDraft(widthDelta); }
        }
    }
}
