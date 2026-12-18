using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using WinUtil.Models;
using WinUtil.Services;

namespace WinUtil.Tests;

internal static partial class ScreenshotDocumentTests
{
    internal static void PenSamplesAreBoundedImmutableAndUndoable() => RunOnStaThread(() =>
    {
        var document = new ScreenshotDocument(CreateBitmap(FixtureWidth, FixtureHeight));
        var start = new Point(8, 8);
        var raw = new[] { start, new Point(24, 32), start };
        var stroke = CreateAnnotation(ScreenshotAnnotationKind.Pen) with { Points = [..raw] };
        document.Add(stroke);
        var saved = document.State;
        raw[0] = new Point();
        TestAssert.Equal(start, document.Annotations[0].Start);
        TestAssert.Equal(start, document.Annotations[0].End);
        TestAssert.Equal(start, document.Annotations[0].Points[0]);

        document.Replace(0, stroke with { Points = [..stroke.Points] });
        document.Undo();
        TestAssert.False(document.HasAnnotations);
        document.Redo();
        TestAssert.True(document.HasSameContent(saved));

        foreach (var invalid in new[] {
            stroke with { Points = default },
            stroke with { Points = [] },
            stroke with { Points = [start, new Point(double.NaN, 0)] },
            stroke with { Points = [new Point(0, double.PositiveInfinity)] },
            stroke with { Points = Enumerable.Repeat(start, ScreenshotDocument.MaximumPenPoints + 1).ToImmutableArray() },
            stroke with { Kind = ScreenshotAnnotationKind.Rectangle },
            CreateAnnotation(ScreenshotAnnotationKind.Line) with { LineStyle = (ScreenshotLineStyle)int.MaxValue },
            CreateAnnotation(ScreenshotAnnotationKind.Line) with { Start = start, End = start }
        })
        {
            ExpectException<ArgumentException>(() => document.Replace(0, invalid));
            TestAssert.True(document.HasSameContent(saved));
        }

        var outside = new Point(-3, -2);
        document.Replace(0, stroke with { Points = Enumerable.Repeat(outside, ScreenshotDocument.MaximumPenPoints).ToImmutableArray() });
        TestAssert.SequenceEqual(new[] { new Point() }, document.Annotations[0].Points);
        document.Undo();
        TestAssert.True(document.HasSameContent(saved));
    });

    internal static void PenPathsRenderSmoothlyAndPickOnlyVisibleInk() => RunOnStaThread(() =>
    {
        var document = new ScreenshotDocument(CreateBitmap(FixtureWidth, FixtureHeight));
        var start = new Point(8, 8);
        var stroke = CreateAnnotation(ScreenshotAnnotationKind.Pen) with
        {
            Start = start, End = start, Points = [start, new(48, 8), new(48, 40), new(8, 40), start]
        };
        document.Add(stroke);
        TestAssert.Equal(new Rect(8, 8, 40, 32), ScreenshotAnnotationGeometry.GetBounds(stroke));
        TestAssert.True(ScreenshotAnnotationGeometry.HitTest(stroke, start, 0));
        TestAssert.False(ScreenshotAnnotationGeometry.HitTest(stroke, new Point(28, 24), 2));
        TestAssert.Equal(Colors.Red, PixelAt(document.Render(), 8, 8));
        TestAssert.Equal(Colors.White, PixelAt(document.Render(), 28, 24));
        TestAssert.Equal(Colors.White, PixelAt(document.Render(), 48, 8));

        const double baseline = 24;
        const double jitter = 1.5;
        var samples = Enumerable.Range(0, FixtureWidth).Select(x => new Point(x,
            x == 0 || x == FixtureWidth - 1 ? baseline : baseline + (x % 2 == 0 ? jitter : -jitter))).ToImmutableArray();
        var steady = PathGeometry.CreateFromGeometry(ScreenshotStrokeGeometry.CreateGeometry(stroke with { Points = samples }));
        TestAssert.True(steady.Bounds.Top > baseline - jitter / 2 && steady.Bounds.Bottom < baseline + jitter / 2);
        TestAssert.Equal(samples[0], steady.Figures[0].StartPoint);
        steady.GetPointAtFractionLength(1, out var endpoint, out _);
        TestAssert.Equal(samples[^1], endpoint);

        var dot = stroke with { Points = [new(32, 24)], StrokeWidth = 8 };
        document.Replace(0, dot);
        TestAssert.Equal(Colors.Red, PixelAt(document.Render(), 34, 24));
        TestAssert.Equal(Colors.White, PixelAt(document.Render(), 37, 24));
        TestAssert.True(ScreenshotAnnotationGeometry.HitTest(dot, new Point(35, 24), 0));
        TestAssert.False(ScreenshotAnnotationGeometry.HitTest(dot, new Point(37, 24), 0));
        TestAssert.True(ScreenshotAnnotationGeometry.HitTest(dot, new Point(37, 24), 2));
    });

    internal static void LinesRenderAndPickEachStyle() => RunOnStaThread(() =>
    {
        var document = new ScreenshotDocument(CreateBitmap(FixtureWidth, FixtureHeight));
        var line = CreateAnnotation(ScreenshotAnnotationKind.Line) with { Start = new Point(4, 24), End = new Point(60, 24), StrokeWidth = 2 };
        document.Add(line);
        var profiles = new HashSet<string>();
        foreach (var style in Enum.GetValues<ScreenshotLineStyle>())
        {
            var styled = line with { LineStyle = style };
            document.Replace(0, styled);
            var image = document.Render();
            var profile = string.Concat(Enumerable.Range(6, 52).Select(x => PixelAt(image, x, 24).G < 128 ? '#' : '.'));
            TestAssert.True(profiles.Add(profile));
            if (style == ScreenshotLineStyle.Double)
            {
                TestAssert.True(profile.All(pixel => pixel == '.'));
                TestAssert.Equal(Colors.Red, PixelAt(image, 32, 22));
                TestAssert.Equal(Colors.Red, PixelAt(image, 32, 26));
                TestAssert.True(ScreenshotAnnotationGeometry.HitTest(styled, new Point(32, 22), 0));
                TestAssert.False(ScreenshotAnnotationGeometry.HitTest(styled, new Point(32, 24), 0));
                TestAssert.True(ScreenshotAnnotationGeometry.HitTest(styled, new Point(32, 24), 2));
            }
            else
            {
                TestAssert.True(profile.Contains('#'));
                TestAssert.Equal(style != ScreenshotLineStyle.Solid, profile.Contains('.'));
            }
        }
        var vertical = line with { End = new Point(4, 44) };
        document.Replace(0, vertical);
        TestAssert.True(ScreenshotAnnotationGeometry.HitTest(vertical, new Point(4, 32), 0));
    });

    internal static void PenAndLineEditsFollowTransforms() => RunOnStaThread(() =>
    {
        var document = new ScreenshotDocument(CreateBitmap(FixtureWidth, FixtureHeight));
        var stroke = CreateAnnotation(ScreenshotAnnotationKind.Pen) with { Points = [new(8, 8), new(16, 8), new(32, 24), new(8, 8)] };
        document.Add(stroke);
        var moved = ScreenshotAnnotationGeometry.Move(document.Annotations[0], new Vector(-20, 4), FixtureWidth, FixtureHeight);
        TestAssert.SequenceEqual(new Point[] { new(0, 12), new(8, 12), new(24, 28), new(0, 12) }, moved.Points);
        var resized = ScreenshotAnnotationGeometry.Resize(moved, ScreenshotResizeHandle.BottomRight, new Point(48, 44), FixtureWidth, FixtureHeight);
        TestAssert.SequenceEqual(new Point[] { new(0, 12), new(16, 12), new(48, 44), new(0, 12) }, resized.Points);
        document.Replace(0, resized);
        document.RotateClockwise();
        var transformed = document.GetAnnotationToOutput(resized).Transform(resized.Start);
        TestAssert.Equal(new Point(36, 0), transformed);
        TestAssert.Equal(Colors.Red, PixelAt(document.Render(), 35, 0));

        var horizontal = stroke with { Points = [new(8, 8), new(32, 8)] };
        var stretched = ScreenshotAnnotationGeometry.Resize(horizontal, ScreenshotResizeHandle.BottomRight, new Point(48, 8), FixtureWidth, FixtureHeight);
        TestAssert.SequenceEqual(new Point[] { new(8, 8), new(48, 8) }, stretched.Points);

        var line = CreateAnnotation(ScreenshotAnnotationKind.Line) with { LocalToSource = document.OutputToSource, LineStyle = ScreenshotLineStyle.Double };
        var changed = ScreenshotAnnotationGeometry.Resize(line, ScreenshotResizeHandle.End, new Point(8, 40), document.GetAnnotationLocalBounds(line));
        document.Add(changed);
        TestAssert.Equal(ScreenshotLineStyle.Double, document.Annotations[1].LineStyle);
        TestAssert.Equal(Colors.Red, PixelAt(document.Render(), 4, 24));
        TestAssert.Equal(Colors.Red, PixelAt(document.Render(), 12, 24));
        var complete = document.State;
        var pixels = ReadPixels(document.Render());
        document.Crop(new Int32Rect(0, 0, 24, 32));
        document.Resize(12, 16);
        document.Undo();
        document.Undo();
        TestAssert.True(document.HasSameContent(complete));
        TestAssert.SequenceEqual(pixels, ReadPixels(document.Render()));
    });
}
