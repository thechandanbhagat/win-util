using System.Collections.Immutable;
using WinUtil.Models;
using WinUtil.Services;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Point = System.Windows.Point;

namespace WinUtil.Views;

public partial class ScreenshotEditorWindow
{
    private const double MinimumPenSampleSpacing = 1;
    private const int PenDecimationStride = 2;
    private readonly ImmutableArray<Point>.Builder penSamples = ImmutableArray.CreateBuilder<Point>();
    private double penSampleSpacing;

    private bool RecordPenSample(Point point, bool includeEndpoint = false)
    {
        var distance = (point - penSamples[^1]).LengthSquared;
        if (distance == 0 || (!includeEndpoint && distance < penSampleSpacing * penSampleSpacing))
        {
            return false;
        }

        if (penSamples.Count >= ScreenshotDocument.MaximumPenPoints)
        {
            // Keep the whole gesture within the document limit, including the portion still being drawn.
            var retained = 0;
            for (var index = 0; index < penSamples.Count; index += PenDecimationStride)
            {
                penSamples[retained++] = penSamples[index];
            }
            penSamples.Count = retained;
            penSampleSpacing *= PenDecimationStride;
        }

        penSamples.Add(point);
        return true;
    }

    private void DrawStrokePreview(Point start, Point end)
    {
        var options = DrawingOptions;
        var stroke = new ScreenshotAnnotation(selectedTool, start, end,
            (Color)ColorConverter.ConvertFromString(options.Color), options.StrokeWidth)
        {
            Points = selectedTool == ScreenshotAnnotationKind.Pen ? penSamples.ToImmutable() : [],
            LineStyle = selectedTool == ScreenshotAnnotationKind.Line ? options.LineStyle : ScreenshotLineStyle.Solid
        };
        var pen = ScreenshotStrokeGeometry.CreatePen(stroke);
        AnnotationCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = ScreenshotStrokeGeometry.CreateGeometry(stroke),
            Stroke = pen.Brush,
            StrokeThickness = pen.Thickness,
            StrokeStartLineCap = pen.StartLineCap,
            StrokeEndLineCap = pen.EndLineCap,
            StrokeDashCap = pen.DashCap,
            StrokeLineJoin = pen.LineJoin,
            StrokeDashArray = pen.DashStyle.Dashes,
            StrokeDashOffset = pen.DashStyle.Offset,
            IsHitTestVisible = false
        });
    }
}
