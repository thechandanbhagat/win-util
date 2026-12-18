using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using WinUtil.Models;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace WinUtil.Services;

internal static class ScreenshotStrokeGeometry
{
    private const double MidpointFraction = 0.5;
    private const int SmoothingNeighborsPerSide = 3;
    private const double RadiusToStrokeWidth = 1.5;
    private const double MinimumSmoothingRadius = 6;
    private const double MaximumSmoothingRadius = 12;

    internal static Pen CreatePen(ScreenshotAnnotation annotation)
    {
        var style = annotation.Kind == ScreenshotAnnotationKind.Line ? annotation.LineStyle : ScreenshotLineStyle.Solid;
        var pen = new Pen(new SolidColorBrush(annotation.Color), annotation.StrokeWidth)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            DashCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
            DashStyle = style switch
            {
                ScreenshotLineStyle.Dashed => DashStyles.Dash,
                ScreenshotLineStyle.Dotted => DashStyles.Dot,
                _ => DashStyles.Solid
            }
        };
        pen.Freeze();
        return pen;
    }

    internal static Geometry CreateGeometry(ScreenshotAnnotation annotation)
    {
        var path = new StreamGeometry();
        using (var context = path.Open())
        {
            switch (annotation.Kind)
            {
                case ScreenshotAnnotationKind.Pen:
                    DrawPenPath(context, annotation.Points, annotation.StrokeWidth);
                    break;
                case ScreenshotAnnotationKind.Line:
                    DrawLinePath(context, annotation);
                    break;
                default:
                    throw new ArgumentException("Choose a pen stroke or line.", nameof(annotation));
            }
        }
        path.Freeze();
        return path;
    }

    private static void DrawPenPath(StreamGeometryContext context, ImmutableArray<Point> points, double strokeWidth)
    {
        if (points.IsDefaultOrEmpty) { return; }
        context.BeginFigure(points[0], false, false);
        if (points.Length <= 2)
        {
            context.LineTo(points[^1], true, true);
            return;
        }

        var radius = Math.Clamp(strokeWidth * RadiusToStrokeWidth, MinimumSmoothingRadius, MaximumSmoothingRadius);
        var radiusSquared = radius * radius;
        var current = SmoothSample(points, 1, radiusSquared);
        // Midpoint joins give adjacent curves a shared tangent without overshooting their control points.
        for (var i = 1; i < points.Length - 1; i++)
        {
            var next = SmoothSample(points, i + 1, radiusSquared);
            var end = i == points.Length - 2 ? next : current + (next - current) * MidpointFraction;
            context.QuadraticBezierTo(current, end, true, true);
            current = next;
        }
    }

    private static Point SmoothSample(ImmutableArray<Point> points, int index, double radiusSquared)
    {
        var center = points[index];
        var neighbors = Math.Min(SmoothingNeighborsPerSide, Math.Min(index, points.Length - 1 - index));
        var centerWeight = SmoothingNeighborsPerSide + 1;
        var weightSum = centerWeight;
        var weightedOffset = new Vector();
        for (var distance = 1; distance <= neighbors; distance++)
        {
            var before = points[index - distance] - center;
            var after = points[index + distance] - center;
            if (before.LengthSquared > radiusSquared || after.LengthSquared > radiusSquared) { break; }
            var weight = centerWeight - distance;
            weightedOffset += (before + after) * weight;
            weightSum += weight + weight;
        }
        return center + weightedOffset / weightSum;
    }

    private static void DrawLinePath(StreamGeometryContext context, ScreenshotAnnotation annotation)
    {
        if (annotation.Start == annotation.End) { return; }
        if (annotation.LineStyle == ScreenshotLineStyle.Double)
        {
            var direction = annotation.End - annotation.Start;
            direction.Normalize();
            var offset = new Vector(-direction.Y, direction.X) * annotation.StrokeWidth;
            DrawSegment(context, annotation.Start + offset, annotation.End + offset);
            DrawSegment(context, annotation.Start - offset, annotation.End - offset);
        }
        else
        {
            DrawSegment(context, annotation.Start, annotation.End);
        }
    }

    private static void DrawSegment(StreamGeometryContext context, Point start, Point end)
    {
        context.BeginFigure(start, false, false);
        context.LineTo(end, true, false);
    }
}
