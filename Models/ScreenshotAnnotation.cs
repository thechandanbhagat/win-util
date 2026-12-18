using System.Collections.Immutable;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using System.Windows.Media;

namespace WinUtil.Models;

internal enum ScreenshotAnnotationKind
{
    Arrow,
    Rectangle,
    Ellipse,
    Text,
    Blur,
    Pen,
    Line
}

internal enum ScreenshotLineStyle
{
    Solid,
    Dashed,
    Dotted,
    Double
}

internal sealed record ScreenshotAnnotation(
    ScreenshotAnnotationKind Kind,
    Point Start,
    Point End,
    Color Color,
    double StrokeWidth = 4,
    string Text = "",
    double FontSize = 24,
    double BlurRadius = 12)
{
    internal Matrix LocalToSource { get; init; } = Matrix.Identity;
    internal double? TextWidth { get; init; }
    internal ImmutableArray<Point> Points { get; init; } = [];
    internal ScreenshotLineStyle LineStyle { get; init; } = ScreenshotLineStyle.Solid;
}
