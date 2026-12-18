using System.Windows;
using System.Windows.Media;
using WinUtil.Services;
using Canvas = System.Windows.Controls.Canvas;
using Point = System.Windows.Point;

namespace WinUtil.Views;

public partial class ScreenshotEditorWindow
{
    // WPF's text view reserves two DIPs on each side for its caret, even with zero padding.
    private const double TextViewCaretInset = 2;
    private const double TextViewHorizontalInsets = TextViewCaretInset * 2;
    private double? textDraftWidth;

    private double InitialTextWidth(Point anchor) =>
        Math.Clamp(document.Width - anchor.X, ScreenshotDocument.MinimumTextWidth, TextEditorMaximumWidth);

    private Matrix TextDraftToOutput => editingAnnotationIndex is int index
        ? document.GetAnnotationToOutput(document.Annotations[index]) : Matrix.Identity;

    private Rect VisibleTextDraftBounds(Matrix outputToLocal) =>
        new MatrixTransform(outputToLocal).TransformBounds(new Rect(0, 0, document.Width, document.Height));

    internal void MoveTextDraft(Vector outputDelta)
    {
        if (!double.IsFinite(outputDelta.X) || !double.IsFinite(outputDelta.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(outputDelta));
        }

        if (textAnchor is not Point anchor || outputDelta == default) { return; }
        var inverse = TextDraftToOutput;
        inverse.Invert();
        var target = anchor + inverse.Transform(outputDelta);
        var bounds = VisibleTextDraftBounds(inverse);

        // A crop can leave the original anchor outside the visible area. A drag starts there.
        textAnchor = new Point(
            Math.Clamp(target.X, Math.Min(anchor.X, bounds.Left), Math.Max(anchor.X, bounds.Right - LastPixelOffset)),
            Math.Clamp(target.Y, Math.Min(anchor.Y, bounds.Top), Math.Max(anchor.Y, bounds.Bottom - LastPixelOffset)));
        UpdateTextDraftLayout();
        UpdateUnsavedTitle();
    }

    internal void ResizeTextDraft(double localWidthDelta)
    {
        if (!double.IsFinite(localWidthDelta)) { throw new ArgumentOutOfRangeException(nameof(localWidthDelta)); }
        if (textAnchor is not Point anchor || localWidthDelta == 0) { return; }
        var inverse = TextDraftToOutput;
        inverse.Invert();
        var currentWidth = textDraftWidth ?? (AnnotationTextBox.Width - TextViewHorizontalInsets);
        var maximum = Math.Min(ScreenshotDocument.MaximumSourceDimension,
            Math.Max(currentWidth, VisibleTextDraftBounds(inverse).Right - anchor.X));
        textDraftWidth = Math.Clamp(currentWidth + localWidthDelta, ScreenshotDocument.MinimumTextWidth, maximum);
        UpdateTextDraftLayout();
        UpdateUnsavedTitle();
    }

    private void UpdateTextDraftLayout()
    {
        if (textAnchor is not Point anchor) { return; }
        var transform = TextDraftToOutput;
        var projected = transform.Transform(anchor);
        var inverse = transform;
        inverse.Invert();
        var bounds = VisibleTextDraftBounds(inverse);
        var fallbackWidth = Math.Clamp(bounds.Right - anchor.X, ScreenshotDocument.MinimumTextWidth, TextEditorMaximumWidth);
        AnnotationTextBox.Width = (textDraftWidth ?? fallbackWidth) + TextViewHorizontalInsets;
        AnnotationTextBox.TextWrapping = textDraftWidth.HasValue ? TextWrapping.Wrap : TextWrapping.NoWrap;
        AnnotationTextBox.MaxHeight = Math.Clamp(bounds.Bottom - anchor.Y, LastPixelOffset, TextEditorMaximumHeight);

        transform.OffsetX = 0;
        transform.OffsetY = 0;
        TextInputPanel.RenderTransform = new MatrixTransform(transform);
        var inset = transform.Transform(new Vector(TextEditorInset, TextEditorInset));
        Canvas.SetLeft(TextInputPanel, Math.Clamp(projected.X, 0, document.Width - LastPixelOffset) - inset.X);
        Canvas.SetTop(TextInputPanel, Math.Clamp(projected.Y, 0, document.Height - LastPixelOffset) - inset.Y);
    }
}
