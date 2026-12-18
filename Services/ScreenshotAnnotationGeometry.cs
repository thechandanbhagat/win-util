using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinUtil.Models;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace WinUtil.Services;

internal enum ScreenshotResizeHandle
{
    Move,
    Start,
    End,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

internal static class ScreenshotAnnotationGeometry
{
    private const double ConstrainedAngleStep = Math.PI / 4;
    private const double LastPixelOffset = 1;

    internal static Rect GetBounds(ScreenshotAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        if (annotation.Kind == ScreenshotAnnotationKind.Pen)
        {
            var bounds = Rect.Empty;
            foreach (var sample in annotation.Points) { bounds.Union(sample); }
            return bounds;
        }

        if (annotation.Kind != ScreenshotAnnotationKind.Text)
        {
            return new Rect(annotation.Start, annotation.End);
        }

        var text = CreateTextLayout(annotation, Brushes.Black);
        return new Rect(annotation.Start, new Size(annotation.TextWidth ?? text.WidthIncludingTrailingWhitespace, text.Height));
    }

    internal static FormattedText CreateTextLayout(ScreenshotAnnotation annotation, Brush brush)
    {
        var text = new FormattedText(annotation.Text, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), annotation.FontSize, brush, 1);
        if (annotation.TextWidth is double width)
        {
            text.MaxTextWidth = width;
            text.Trimming = TextTrimming.None;
        }

        return text;
    }

    internal static bool HitTest(ScreenshotAnnotation annotation, Point point, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        ValidatePoint(point);
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);

        if (!double.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        if (annotation.Kind is ScreenshotAnnotationKind.Pen or ScreenshotAnnotationKind.Line)
        {
            var geometry = ScreenshotStrokeGeometry.CreateGeometry(annotation);
            var pen = ScreenshotStrokeGeometry.CreatePen(annotation);
            if (geometry.StrokeContains(pen, point)) { return true; }
            if (tolerance == 0) { return false; }
            var hitPen = new Pen(Brushes.Black, tolerance * 2) { LineJoin = PenLineJoin.Round };
            return geometry.GetWidenedPathGeometry(pen).StrokeContains(hitPen, point);
        }

        if (annotation.Kind == ScreenshotAnnotationKind.Arrow)
        {
            var direction = annotation.End - annotation.Start;
            var fraction = direction.LengthSquared == 0 ? 0 :
                Math.Clamp(Vector.Multiply(point - annotation.Start, direction) / direction.LengthSquared, 0, 1);
            return (point - (annotation.Start + direction * fraction)).Length <= tolerance + annotation.StrokeWidth;
        }

        var bounds = GetBounds(annotation);
        bounds.Inflate(tolerance, tolerance);
        return bounds.Contains(point);
    }

    internal static Point ConstrainDragEnd(ScreenshotAnnotationKind kind, Point start, Point end)
    {
        ValidatePoint(start);
        ValidatePoint(end);
        var offset = end - start;

        if (kind is ScreenshotAnnotationKind.Arrow or ScreenshotAnnotationKind.Line)
        {
            var snappedAngle = Math.Round(Math.Atan2(offset.Y, offset.X) / ConstrainedAngleStep) * ConstrainedAngleStep;
            return start + new Vector(Math.Cos(snappedAngle), Math.Sin(snappedAngle)) * offset.Length;
        }

        if (kind is ScreenshotAnnotationKind.Rectangle or ScreenshotAnnotationKind.Ellipse)
        {
            var side = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
            return start + new Vector(offset.X < 0 ? -side : side, offset.Y < 0 ? -side : side);
        }

        return end;
    }

    internal static ScreenshotAnnotation Move(ScreenshotAnnotation annotation, Vector offset, int width, int height)
    {
        ValidateDimensions(width, height);
        return Move(annotation, offset, new Rect(0, 0, width, height));
    }

    internal static ScreenshotAnnotation Move(ScreenshotAnnotation annotation, Vector offset, Rect limits)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        ValidatePoint(new Point(offset.X, offset.Y));
        ValidateLimits(limits);

        if (annotation.Kind == ScreenshotAnnotationKind.Text)
        {
            var anchor = new Point(
                Math.Clamp(annotation.Start.X + offset.X, limits.Left, Math.Max(limits.Left, limits.Right - LastPixelOffset)),
                Math.Clamp(annotation.Start.Y + offset.Y, limits.Top, Math.Max(limits.Top, limits.Bottom - LastPixelOffset)));
            return annotation with { Start = anchor, End = anchor };
        }

        var bounds = GetBounds(annotation);
        var maximumLeft = Math.Max(limits.Left, limits.Right - bounds.Width);
        var maximumTop = Math.Max(limits.Top, limits.Bottom - bounds.Height);
        var appliedOffset = new Vector(
            Math.Clamp(bounds.Left + offset.X, limits.Left, maximumLeft) - bounds.Left,
            Math.Clamp(bounds.Top + offset.Y, limits.Top, maximumTop) - bounds.Top);
        if (appliedOffset == default) { return annotation; }
        if (annotation.Kind == ScreenshotAnnotationKind.Pen)
        {
            return TransformPen(annotation, point => point + appliedOffset);
        }
        var start = annotation.Start + appliedOffset;
        var end = annotation.End + appliedOffset;

        return annotation with { Start = start, End = end };
    }

    internal static ScreenshotAnnotation Resize(ScreenshotAnnotation annotation, ScreenshotResizeHandle handle, Point point, int width, int height)
    {
        ValidateDimensions(width, height);
        return Resize(annotation, handle, point, new Rect(0, 0, width, height));
    }

    internal static ScreenshotAnnotation Resize(ScreenshotAnnotation annotation, ScreenshotResizeHandle handle, Point point, Rect limits)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        ValidatePoint(point);
        ValidateLimits(limits);

        if (!Enum.IsDefined(handle) || handle == ScreenshotResizeHandle.Move || annotation.Kind == ScreenshotAnnotationKind.Text)
        {
            throw new ArgumentException("Choose a resize handle on a shape or arrow.", nameof(handle));
        }

        point = new Point(Math.Clamp(point.X, limits.Left, limits.Right), Math.Clamp(point.Y, limits.Top, limits.Bottom));

        if (annotation.Kind is ScreenshotAnnotationKind.Arrow or ScreenshotAnnotationKind.Line)
        {
            var changed = handle switch
            {
                ScreenshotResizeHandle.Start => annotation with { Start = point },
                ScreenshotResizeHandle.End => annotation with { End = point },
                _ => throw new ArgumentException("Lines and arrows resize using their endpoints.", nameof(handle))
            };
            return changed.Start == changed.End ? annotation : changed;
        }

        var bounds = GetBounds(annotation);
        var (originalCorner, opposite) = handle switch
        {
            ScreenshotResizeHandle.TopLeft => (bounds.TopLeft, bounds.BottomRight),
            ScreenshotResizeHandle.TopRight => (bounds.TopRight, bounds.BottomLeft),
            ScreenshotResizeHandle.BottomLeft => (bounds.BottomLeft, bounds.TopRight),
            ScreenshotResizeHandle.BottomRight => (bounds.BottomRight, bounds.TopLeft),
            _ => throw new ArgumentException("Shapes resize using their corners.", nameof(handle))
        };
        if (point == originalCorner || (bounds.Width > 0 && point.X == opposite.X) || (bounds.Height > 0 && point.Y == opposite.Y))
        {
            return annotation;
        }
        if (annotation.Kind == ScreenshotAnnotationKind.Pen)
        {
            var scaleX = bounds.Width == 0 ? 1 : (point.X - opposite.X) / (originalCorner.X - opposite.X);
            var scaleY = bounds.Height == 0 ? 1 : (point.Y - opposite.Y) / (originalCorner.Y - opposite.Y);
            if (scaleX == 1 && scaleY == 1) { return annotation; }
            return TransformPen(annotation, sample => new Point(
                opposite.X + (sample.X - opposite.X) * scaleX,
                opposite.Y + (sample.Y - opposite.Y) * scaleY));
        }
        return annotation with { Start = opposite, End = point };
    }

    private static ScreenshotAnnotation TransformPen(ScreenshotAnnotation annotation, Func<Point, Point> transform)
    {
        var points = annotation.Points.Select(transform).ToImmutableArray();
        return annotation with { Points = points, Start = points[0], End = points[^1] };
    }

    private static void ValidatePoint(Point point)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(point), "Coordinates must be finite.");
        }
    }

    private static void ValidateDimensions(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }

    private static void ValidateLimits(Rect limits)
    {
        if (limits.IsEmpty || !double.IsFinite(limits.Left) || !double.IsFinite(limits.Top)
            || !double.IsFinite(limits.Right) || !double.IsFinite(limits.Bottom)
            || !double.IsFinite(limits.Width) || !double.IsFinite(limits.Height) || limits.Width <= 0 || limits.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "Annotation limits must be finite and nonempty.");
        }
    }
}
