using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinUtil.Models;
using WinUtil.Services;
using Canvas = System.Windows.Controls.Canvas;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ListBox = System.Windows.Controls.ListBox;
using ListBoxItem = System.Windows.Controls.ListBoxItem;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace WinUtil.Views;

public partial class ScreenshotEditorWindow
{
    private const double SelectionHandleSize = 8;
    private const double SelectionHitTolerance = 6;
    private const double SelectionOutlineWidth = 1;
    private const double MinimumViewScale = 0.01;
    private const double MinimumSelectionDragDistance = 1;
    private const double NudgeDistance = 1;
    private const double LargeNudgeDistance = 10;
    private const double DuplicateOffset = 12;
    private int? selectedAnnotationIndex;
    private ScreenshotEditorOptions? drawingOptionsBeforeSelection;
    private int? editingAnnotationIndex;
    private bool isSelecting;
    private Point? selectionDragStart;
    private ScreenshotAnnotation? selectionDragOriginal;
    private ScreenshotAnnotation? selectionDragPreview;
    private ScreenshotResizeHandle selectionDragHandle;

    internal int? SelectedAnnotationIndex => selectedAnnotationIndex;
    internal ScreenshotEditorOptions DrawingOptions => drawingOptionsBeforeSelection ?? Options;
    internal IReadOnlyList<ScreenshotAnnotation> Annotations => document.Annotations;

    private ScreenshotAnnotation? SelectedAnnotation => selectedAnnotationIndex is int index && index < document.Annotations.Length
        ? document.Annotations[index] : null;

    private bool HasPendingTextChanges => textAnchor is Point anchor
        && (editingAnnotationIndex is int index
            ? CreateTextAnnotation(anchor) != document.Annotations[index]
            : !string.IsNullOrWhiteSpace(AnnotationTextBox.Text));

    internal int? SelectAnnotationAt(Point point)
    {
        ValidateSelectionPoint(point);
        FinishTextEntry(commit: true);
        CancelDrag();
        SelectTool.IsChecked = true;
        SelectAnnotation(FindAnnotationAt(point));
        return selectedAnnotationIndex;
    }

    private int? FindAnnotationAt(Point point)
    {
        if (!new Rect(0, 0, document.Width, document.Height).Contains(point))
        {
            return null;
        }

        var outputTolerance = SelectionHitTolerance / ViewScale;
        for (var index = document.Annotations.Length - 1; index >= 0; index--)
        {
            var annotation = document.Annotations[index];
            var transform = document.GetAnnotationToOutput(annotation);
            var inverse = transform;
            inverse.Invert();
            var tolerance = outputTolerance / MinimumAxisScale(transform);
            if (ScreenshotAnnotationGeometry.HitTest(annotation, inverse.Transform(point), tolerance))
            {
                return index;
            }
        }

        return null;
    }

    private void SelectAnnotation(int? index)
    {
        if (index is null)
        {
            ClearSelectedAnnotation();
        }
        else
        {
            if (!isSelecting || document.Annotations[index.Value].Kind == ScreenshotAnnotationKind.Line)
            {
                drawingOptionsBeforeSelection ??= Options;
            }

            selectedAnnotationIndex = index;
            LoadSelectedOptions();
        }

        UpdateToolOptions();
        DrawSelection();
    }

    private void ClearSelectedAnnotation()
    {
        selectedAnnotationIndex = null;
        if (drawingOptionsBeforeSelection is { } drawingOptions)
        {
            drawingOptionsBeforeSelection = null;
            SetEditorOptions(drawingOptions);
        }
    }

    internal bool BeginSelectionDrag(Point point)
    {
        ValidateSelectionPoint(point);
        FinishTextEntry(commit: true);
        CancelDrag();
        var handle = HitTestSelectionHandle(point);

        if (handle is null)
        {
            SelectAnnotationAt(point);
            handle = ScreenshotResizeHandle.Move;
        }

        return StartSelectionDrag(point, handle.Value);
    }

    private bool StartSelectionDrag(Point point, ScreenshotResizeHandle handle)
    {
        if (SelectedAnnotation is not { } annotation)
        {
            return false;
        }

        selectionDragStart = point;
        selectionDragOriginal = annotation;
        selectionDragPreview = annotation;
        selectionDragHandle = handle;
        return true;
    }

    internal void PreviewSelectionDrag(Point point)
    {
        ValidateSelectionPoint(point);

        if (selectionDragStart is not Point start || selectionDragOriginal is not { } original || selectedAnnotationIndex is not int index)
        {
            return;
        }

        var offset = point - start;
        var inverse = document.GetAnnotationToOutput(original);
        inverse.Invert();
        var localOffset = inverse.Transform(point) - inverse.Transform(start);
        var limits = document.GetAnnotationLocalBounds(original);

        var belowThreshold = isSelecting ? offset.Length * ViewScale < MinimumSelectionDragDistance : !IsDrawingDrag(start, point);
        if (belowThreshold)
        {
            selectionDragPreview = original;
        }
        else if (selectionDragHandle == ScreenshotResizeHandle.Move)
        {
            selectionDragPreview = ScreenshotAnnotationGeometry.Move(original, localOffset, limits);
        }
        else
        {
            var originalHandle = GetSelectionHandles(original).Single(handle => handle.Handle == selectionDragHandle).Position;
            selectionDragPreview = ScreenshotAnnotationGeometry.Resize(original, selectionDragHandle, inverse.Transform(originalHandle + offset), limits);
        }
        ScreenshotImage.Source = document.RenderReplacing(index, selectionDragPreview);
        DrawSelection(selectionDragPreview);
    }

    internal void CompleteSelectionDrag(Point point)
    {
        PreviewSelectionDrag(point);
        var preview = selectionDragPreview;
        var index = selectedAnnotationIndex;
        CancelDrag();

        if (index is int selectedIndex && preview is not null)
        {
            document.Replace(selectedIndex, preview);
            RefreshImage();
        }
    }

    internal void CancelSelectionDrag() => CancelDrag();

    internal void DeleteSelectedAnnotation()
    {
        FinishTextEntry(commit: false);
        CancelDrag();

        if (selectedAnnotationIndex is not int index)
        {
            return;
        }

        document.Remove(index);
        ClearSelectedAnnotation();
        UpdateToolOptions();
        RefreshImage();
        SetStatus("Annotation deleted. Ctrl+Z to undo.");
    }

    internal bool HandleSelectionKey(Key key, ModifierKeys modifiers)
    {
        if (SelectedAnnotation is null || editingAnnotationIndex is not null)
        {
            return false;
        }

        if (key == Key.D && modifiers == ModifierKeys.Control)
        {
            return DuplicateSelectedAnnotation();
        }

        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false;
        }

        var distance = modifiers == ModifierKeys.Shift ? LargeNudgeDistance : NudgeDistance;
        Vector? offset = key switch
        {
            Key.Left => new Vector(-distance, 0),
            Key.Right => new Vector(distance, 0),
            Key.Up => new Vector(0, -distance),
            Key.Down => new Vector(0, distance),
            _ => null
        };

        if (offset is not Vector nudge)
        {
            return false;
        }

        NudgeSelectedAnnotation(nudge);
        return true;
    }

    internal void NudgeSelectedAnnotation(Vector outputOffset)
    {
        if (selectedAnnotationIndex is not int index || SelectedAnnotation is not { } annotation)
        {
            return;
        }

        CancelDrag();
        var moved = MoveInOutputSpace(annotation, outputOffset);
        if (moved == annotation)
        {
            return;
        }

        document.Replace(index, moved);
        RefreshImage();
    }

    internal bool DuplicateSelectedAnnotation()
    {
        if (SelectedAnnotation is not { } annotation)
        {
            return false;
        }

        FinishTextEntry(commit: true);
        CancelDrag();
        document.Add(MoveInOutputSpace(annotation, new Vector(DuplicateOffset, DuplicateOffset)));
        selectedAnnotationIndex = document.Annotations.Length - 1;
        RefreshImage();
        SetStatus("Annotation duplicated. Ctrl+Z to undo.");
        return true;
    }

    private ScreenshotAnnotation MoveInOutputSpace(ScreenshotAnnotation annotation, Vector outputOffset)
    {
        var inverse = document.GetAnnotationToOutput(annotation);
        inverse.Invert();
        return ScreenshotAnnotationGeometry.Move(annotation, inverse.Transform(outputOffset), document.GetAnnotationLocalBounds(annotation));
    }

    internal void BeginSelectedTextEdit()
    {
        FinishTextEntry(commit: true);

        if (selectedAnnotationIndex is not int index || SelectedAnnotation is not { Kind: ScreenshotAnnotationKind.Text } annotation)
        {
            return;
        }

        editingAnnotationIndex = index;
        ScreenshotImage.Source = document.RenderWithout(index);
        DrawSelection();
        OpenTextEntry(annotation.Start, annotation.Text, annotation.TextWidth);
        AnnotationTextBox.SelectAll();
    }

    private ScreenshotAnnotation CreateTextAnnotation(Point anchor)
    {
        var annotation = editingAnnotationIndex is int index ? document.Annotations[index] : new ScreenshotAnnotation(
            ScreenshotAnnotationKind.Text, anchor, anchor, (Color)ColorConverter.ConvertFromString(Options.Color))
            { LocalToSource = document.OutputToSource };
        return annotation with
        {
            Start = anchor, End = annotation.End + (anchor - annotation.Start), TextWidth = textDraftWidth,
            Color = (Color)ColorConverter.ConvertFromString(Options.Color), StrokeWidth = Options.StrokeWidth,
            Text = AnnotationTextBox.Text, FontSize = Options.FontSize, BlurRadius = Options.BlurRadius
        };
    }

    private void ApplySelectedOptions()
    {
        if (SelectedAnnotation is not { } annotation || selectedAnnotationIndex is not int index || editingAnnotationIndex is not null)
        {
            UpdateUnsavedTitle();
            return;
        }

        var updated = annotation.Kind switch
        {
            ScreenshotAnnotationKind.Blur => annotation with { BlurRadius = Options.BlurRadius },
            ScreenshotAnnotationKind.Text => annotation with { Color = (Color)ColorConverter.ConvertFromString(Options.Color), FontSize = Options.FontSize },
            ScreenshotAnnotationKind.Line => annotation with
            {
                Color = (Color)ColorConverter.ConvertFromString(Options.Color),
                StrokeWidth = Options.StrokeWidth,
                LineStyle = Options.LineStyle
            },
            _ => annotation with { Color = (Color)ColorConverter.ConvertFromString(Options.Color), StrokeWidth = Options.StrokeWidth }
        };
        document.Replace(index, updated);
        RefreshImage();
    }

    private void LoadSelectedOptions()
    {
        if (SelectedAnnotation is not { } annotation)
        {
            return;
        }

        SetEditorOptions(DrawingOptions with
        {
            Color = annotation.Color.ToString(),
            StrokeWidth = annotation.StrokeWidth,
            FontSize = annotation.FontSize,
            LineStyle = annotation.Kind == ScreenshotAnnotationKind.Line ? annotation.LineStyle : DrawingOptions.LineStyle,
            BlurRadius = annotation.BlurRadius
        });
    }

    private void SetEditorOptions(ScreenshotEditorOptions options)
    {
        var wasInitializing = isInitializing;
        isInitializing = true;
        try
        {
            Options = options;
            SelectColorOption(Options.Color);
            SelectNumericOption(StrokePicker, Options.StrokeWidth);
            SelectNumericOption(FontSizePicker, Options.FontSize);
            SelectNumericOption(BlurPicker, Options.BlurRadius);
            LineStylePicker.SelectedValue = Options.LineStyle;
            UpdateTextEntryStyle();
        }
        finally
        {
            isInitializing = wasInitializing;
        }
    }

    private void SelectNumericOption(ListBox picker, double value)
    {
        if (!picker.Items.Cast<ListBoxItem>().Any(item => Equals(item.Tag, value)))
        {
            picker.Items.Add(CreateNumericOption(picker, value));
        }

        picker.SelectedValue = value;
    }

    private void UpdateToolOptions()
    {
        var selection = SelectedAnnotation;
        var kind = isCropping || isSelecting ? selection?.Kind : selection?.Kind ?? selectedTool;
        ColorOptionPanel.Visibility = kind is null or ScreenshotAnnotationKind.Blur ? Visibility.Collapsed : Visibility.Visible;
        StrokeOptionPanel.Visibility = kind is null or ScreenshotAnnotationKind.Text or ScreenshotAnnotationKind.Blur ? Visibility.Collapsed : Visibility.Visible;
        FontSizeOptionPanel.Visibility = kind == ScreenshotAnnotationKind.Text ? Visibility.Visible : Visibility.Collapsed;
        BlurOptionPanel.Visibility = kind == ScreenshotAnnotationKind.Blur ? Visibility.Visible : Visibility.Collapsed;
        LineStyleOptionPanel.Visibility = kind == ScreenshotAnnotationKind.Line ? Visibility.Visible : Visibility.Collapsed;
        SelectionCommandsPanel.Visibility = isSelecting || selection is not null ? Visibility.Visible : Visibility.Collapsed;
        CropCommandsPanel.Visibility = isCropping ? Visibility.Visible : Visibility.Collapsed;
        DeleteAnnotationButton.IsEnabled = SelectedAnnotation is not null;
        EditTextButton.Visibility = selection?.Kind == ScreenshotAnnotationKind.Text ? Visibility.Visible : Visibility.Collapsed;
        ActiveToolText.Text = (isCropping, isSelecting, selection) switch
        {
            (true, _, _) => "Crop",
            (_, true, _) => "Select",
            (_, _, { } mark) => $"Edit {mark.Kind.ToString().ToLowerInvariant()}",
            _ => selectedTool == ScreenshotAnnotationKind.Blur ? "Blur area" : selectedTool.ToString()
        };
    }

    private void HandleDeleteAnnotation(object sender, RoutedEventArgs e) => DeleteSelectedAnnotation();
    private void HandleEditSelectedText(object sender, RoutedEventArgs e) => BeginSelectedTextEdit();

    private double ViewScale
    {
        get
        {
            if (!IsLoaded)
            {
                return 1;
            }

            var transform = AnnotationCanvas.TransformToAncestor(ImageViewport);
            return Math.Max(MinimumViewScale, (transform.Transform(new Point(1, 0)) - transform.Transform(new Point())).Length);
        }
    }

    private IEnumerable<(ScreenshotResizeHandle Handle, Point Position)> GetSelectionHandles(ScreenshotAnnotation annotation)
    {
        var transform = document.GetAnnotationToOutput(annotation);
        return GetLocalSelectionHandles(annotation).Select(handle => (handle.Handle, transform.Transform(handle.Position)));
    }

    private static IEnumerable<(ScreenshotResizeHandle Handle, Point Position)> GetLocalSelectionHandles(ScreenshotAnnotation annotation)
    {
        if (annotation.Kind == ScreenshotAnnotationKind.Text)
        {
            yield break;
        }

        if (annotation.Kind is ScreenshotAnnotationKind.Arrow or ScreenshotAnnotationKind.Line)
        {
            yield return (ScreenshotResizeHandle.Start, annotation.Start);
            yield return (ScreenshotResizeHandle.End, annotation.End);
            yield break;
        }

        var bounds = ScreenshotAnnotationGeometry.GetBounds(annotation);
        if (annotation.Kind == ScreenshotAnnotationKind.Pen && bounds.Width == 0 && bounds.Height == 0)
        {
            yield break;
        }
        yield return (ScreenshotResizeHandle.TopLeft, bounds.TopLeft);
        yield return (ScreenshotResizeHandle.TopRight, bounds.TopRight);
        yield return (ScreenshotResizeHandle.BottomLeft, bounds.BottomLeft);
        yield return (ScreenshotResizeHandle.BottomRight, bounds.BottomRight);
    }

    private ScreenshotResizeHandle? HitTestSelectionHandle(Point point)
    {
        if (SelectedAnnotation is not { } annotation)
        {
            return null;
        }

        var tolerance = SelectionHitTolerance / ViewScale;

        foreach (var (handle, position) in GetSelectionHandles(annotation))
        {
            if (Math.Abs(point.X - position.X) <= tolerance && Math.Abs(point.Y - position.Y) <= tolerance)
            {
                return handle;
            }
        }

        return null;
    }

    private void DrawSelection(ScreenshotAnnotation? preview = null)
    {
        if (isCropping)
        {
            DrawCropSelection();
            return;
        }

        AnnotationCanvas.Children.Clear();

        if (editingAnnotationIndex is not null || (preview ?? SelectedAnnotation) is not { } annotation)
        {
            return;
        }

        var scale = ViewScale;
        var bounds = new MatrixTransform(document.GetAnnotationToOutput(annotation)).TransformBounds(ScreenshotAnnotationGeometry.GetBounds(annotation));
        var brush = (System.Windows.Media.Brush)FindResource("AccentBrush");
        var outline = new Rectangle
        {
            Width = Math.Max(bounds.Width, SelectionOutlineWidth / scale),
            Height = Math.Max(bounds.Height, SelectionOutlineWidth / scale),
            Stroke = brush,
            StrokeThickness = SelectionOutlineWidth / scale,
            StrokeDashArray = new DoubleCollection { 4, 4 },
            IsHitTestVisible = false
        };
        Canvas.SetLeft(outline, bounds.Left);
        Canvas.SetTop(outline, bounds.Top);
        AnnotationCanvas.Children.Add(outline);
        var handleSize = SelectionHandleSize / scale;

        foreach (var (_, position) in GetSelectionHandles(annotation))
        {
            var handle = new Rectangle
            {
                Width = handleSize,
                Height = handleSize,
                Fill = (System.Windows.Media.Brush)FindResource("SurfaceBrush"),
                Stroke = brush,
                StrokeThickness = SelectionOutlineWidth / scale,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(handle, position.X - handleSize / 2);
            Canvas.SetTop(handle, position.Y - handleSize / 2);
            AnnotationCanvas.Children.Add(handle);
        }
    }

    private static void ValidateSelectionPoint(Point point)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(point), "Selection coordinates must be finite.");
        }
    }

    private static double MinimumAxisScale(Matrix transform) => Math.Min(
        new Vector(transform.M11, transform.M12).Length, new Vector(transform.M21, transform.M22).Length);
}
