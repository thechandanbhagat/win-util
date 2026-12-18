using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinUtil.Models;
using WinUtil.Services;
using Brushes = System.Windows.Media.Brushes;
using Canvas = System.Windows.Controls.Canvas;
using Clipboard = System.Windows.Clipboard;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using ComboBox = System.Windows.Controls.ComboBox;
using Border = System.Windows.Controls.Border;
using Cursors = System.Windows.Input.Cursors;
using Ellipse = System.Windows.Shapes.Ellipse;
using ListBox = System.Windows.Controls.ListBox;
using ListBoxItem = System.Windows.Controls.ListBoxItem;
using Path = System.IO.Path;
using Point = System.Windows.Point;
using RadioButton = System.Windows.Controls.RadioButton;
using Rectangle = System.Windows.Shapes.Rectangle;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Shape = System.Windows.Shapes.Shape;
using ScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace WinUtil.Views;

public partial class ScreenshotEditorWindow : Window
{
    private const int ClipboardAttempts = 5;
    private const int ClipboardRetryDelayMilliseconds = 80;
    private const double MinimumDragDistance = 1;
    private const double ArrowHeadStrokeMultiplier = 4;
    private const double MinimumArrowHeadLength = 12;
    private const double ArrowHeadLengthRatio = 0.5;
    private const double ArrowHeadWidthRatio = 0.5;
    private const double PreviewOpacity = 0.8;
    private const double LastPixelOffset = 1;
    private const double TextEditorMaximumWidth = 360;
    private const double TextEditorMaximumHeight = 240;
    private const double TextEditorInset = 4;
    private const double ColorSwatchSize = 14;
    private const double BlurPreviewScale = 8;
    private const double ReadableOnDarkThreshold = 0.55;
    private const double RedBrightnessWeight = 0.299;
    private const double GreenBrightnessWeight = 0.587;
    private const double BlueBrightnessWeight = 0.114;
    private const string DefaultInstruction = "Drag to draw an arrow. Click an annotation to adjust it.";

    private readonly ScreenshotDocument document;
    private ScreenshotAnnotationKind selectedTool = ScreenshotAnnotationKind.Arrow;
    private Point? dragStart;
    private bool drawingDragStarted;
    private Point? textAnchor;
    private bool isInitializing = true;
    private bool isCopying;
    private bool isClosed;

    internal ScreenshotEditorWindow(
        BitmapSource image,
        ScreenshotEditorOptions? options = null,
        Func<ScreenshotCloseChoice>? promptClose = null,
        Func<string?>? selectSavePath = null,
        Action<BitmapSource>? copyImage = null,
        Action<BitmapSource>? openImageEditor = null,
        Func<string?>? selectOpenPath = null,
        Func<BitmapSource?>? readClipboardImage = null,
        Action? showHistory = null)
    {
        document = new ScreenshotDocument(image);
        exportedState = document.State;
        this.promptClose = promptClose ?? PromptClose;
        this.selectSavePath = selectSavePath ?? SelectSavePath;
        this.copyImage = copyImage ?? Clipboard.SetImage;
        InitialOptions = (options ?? new ScreenshotEditorOptions()).Normalize();
        Options = InitialOptions;
        InitializeComponent();
        this.showHistory = showHistory;
        HistoryButton.IsEnabled = showHistory is not null;
        InitializeImageImport(openImageEditor, selectOpenPath, readClipboardImage);
        AnnotationTextBox.MaxLength = ScreenshotDocument.MaximumTextLength;
        AnnotationTextBox.Margin = new Thickness(-TextViewCaretInset, 0, -TextViewCaretInset, 0);
        PopulateOptions();
        ImageSurface.Width = document.Width;
        ImageSurface.Height = document.Height;
        AnnotationCanvas.Width = document.Width;
        AnnotationCanvas.Height = document.Height;
        ImageDetailsText.Text = $"{document.Width:N0} × {document.Height:N0} px";
        isInitializing = false;
        RefreshImage();
        SetStatus(DefaultInstruction);
        DrawingToolButtons.Single(button => (string)button.Tag == Options.Tool.ToString()).IsChecked = true;
        Closed += (_, _) => isClosed = true;
        AnnotationTextBox.TextChanged += (_, _) => UpdateUnsavedTitle();
        ImageViewbox.SizeChanged += (_, _) => DrawSelection();
    }

    internal ScreenshotEditorOptions Options { get; private set; }

    private RadioButton[] DrawingToolButtons => [ArrowTool, PenTool, LineTool, RectangleTool, EllipseTool, TextTool, BlurTool];

    private readonly Action? showHistory;

    internal event Action<BitmapSource>? ImageExported;

    private void HandleShowHistory(object sender, RoutedEventArgs e) => showHistory?.Invoke();

    internal ScreenshotEditorOptions InitialOptions { get; }

    internal BitmapSource RenderedImage => (BitmapSource)ScreenshotImage.Source;

    internal void SavePng(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FinishTextEntry(commit: true);
        CancelDrag();
        var snapshot = document.State;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(RenderedImage));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        File.WriteAllBytes(filePath, stream.ToArray());
        MarkExported(snapshot);
        ImageExported?.Invoke(RenderedImage);
    }

    internal void CommitAnnotation(Point start, Point end) => CommitAnnotation(start, end, []);

    private void CommitAnnotation(Point start, Point end, ImmutableArray<Point> penPoints)
    {
        var first = selectedTool == ScreenshotAnnotationKind.Text
            ? new Point(Math.Clamp(start.X, 0, document.Width - LastPixelOffset), Math.Clamp(start.Y, 0, document.Height - LastPixelOffset))
            : ClampPoint(start);
        var last = ClampPoint(end);

        if (selectedTool == ScreenshotAnnotationKind.Text && string.IsNullOrWhiteSpace(AnnotationTextBox.Text))
        {
            SetStatus("Enter text on the screenshot, then press Ctrl+Enter to place it.", isError: true);
            AnnotationTextBox.Focus();
            return;
        }

        if (selectedTool == ScreenshotAnnotationKind.Pen && penPoints.IsEmpty)
        {
            penPoints = first == last ? [first] : [first, last];
        }

        if (selectedTool is not (ScreenshotAnnotationKind.Text or ScreenshotAnnotationKind.Pen) &&
            (last - first).Length < MinimumDragDistance)
        {
            return;
        }

        if (selectedTool is ScreenshotAnnotationKind.Rectangle or ScreenshotAnnotationKind.Ellipse or ScreenshotAnnotationKind.Blur
            && (Math.Abs(last.X - first.X) < MinimumDragDistance || Math.Abs(last.Y - first.Y) < MinimumDragDistance))
        {
            return;
        }

        document.Add(new ScreenshotAnnotation(
            selectedTool,
            first,
            last,
            (Color)ColorConverter.ConvertFromString(Options.Color),
            Options.StrokeWidth,
            AnnotationTextBox.Text,
            Options.FontSize,
            Options.BlurRadius)
        {
            LocalToSource = document.OutputToSource,
            Points = penPoints,
            LineStyle = selectedTool == ScreenshotAnnotationKind.Line ? Options.LineStyle : ScreenshotLineStyle.Solid,
            TextWidth = selectedTool == ScreenshotAnnotationKind.Text ? textDraftWidth ?? InitialTextWidth(first) : null
        });
        RefreshImage();
        SetStatus(selectedTool == ScreenshotAnnotationKind.Blur
            ? "Area blurred. Copy or save to export the edited image."
            : "Annotation added. Ctrl+Z to undo.");
    }

    internal void BeginTextEntry(Point point)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(point), "Text coordinates must be finite.");
        }

        TextTool.IsChecked = true;
        FinishTextEntry(commit: true);
        editingAnnotationIndex = null;
        var anchor = new Point(
            Math.Clamp(point.X, 0, document.Width - LastPixelOffset),
            Math.Clamp(point.Y, 0, document.Height - LastPixelOffset));
        OpenTextEntry(anchor, string.Empty, InitialTextWidth(anchor));
    }

    private void OpenTextEntry(Point anchor, string text, double? width)
    {
        textAnchor = anchor;
        textDraftWidth = width;
        AnnotationTextBox.Text = text;
        UpdateTextDraftLayout();
        UpdateTextEntryStyle();
        TextInputPanel.Visibility = Visibility.Visible;
        AnnotationTextBox.Focus();
        SetStatus("Drag the move handle to position text or the width handle to wrap it. Ctrl+Enter to place, Esc to cancel.");
    }

    internal void FinishTextEntry(bool commit)
    {
        if (textAnchor is not Point anchor)
        {
            return;
        }

        textAnchor = null;
        TextInputPanel.Visibility = Visibility.Collapsed;

        if (editingAnnotationIndex is int index)
        {
            if (commit)
            {
                if (string.IsNullOrWhiteSpace(AnnotationTextBox.Text))
                {
                    document.Remove(index);
                    ClearSelectedAnnotation();
                    UpdateToolOptions();
                }
                else
                {
                    document.Replace(index, CreateTextAnnotation(anchor));
                }
            }

            editingAnnotationIndex = null;
            RefreshImage();
        }
        else if (commit && !string.IsNullOrWhiteSpace(AnnotationTextBox.Text))
        {
            CommitAnnotation(anchor, anchor);
        }

        textDraftWidth = null;
        AnnotationTextBox.Text = string.Empty;
        UpdateUnsavedTitle();
    }

    private void UpdateTextEntryStyle()
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Options.Color));
        AnnotationTextBox.Foreground = brush;
        AnnotationTextBox.CaretBrush = brush;
        AnnotationTextBox.FontSize = Options.FontSize;
        var brightness = (brush.Color.R * RedBrightnessWeight + brush.Color.G * GreenBrightnessWeight + brush.Color.B * BlueBrightnessWeight) / byte.MaxValue;
        TextInputPanel.Background = brightness >= ReadableOnDarkThreshold
            ? (System.Windows.Media.Brush)FindResource("SurfaceBrush")
            : Brushes.White;
    }

    private void PopulateOptions()
    {
        foreach (var (name, color) in new[]
        {
            ("Red", ScreenshotEditorOptions.DefaultColor),
            ("Blue", "#FF52A8FF"),
            ("Yellow", "#FFFFD952"),
            ("Green", "#FF71E5A0"),
            ("White", "#FFFFFFFF"),
            ("Black", "#FF111827")
        })
        {
            ColorPicker.Items.Add(CreateColorOption(name, color));
        }

        SelectColorOption(Options.Color);

        PopulateNumericOptions(StrokePicker, [2, 4, 6, 8, 12, 24, 48, 100], Options.StrokeWidth);
        PopulateNumericOptions(FontSizePicker, [8, 16, 24, 32, 48, 64, 100, 200], Options.FontSize);
        PopulateNumericOptions(BlurPicker, [4, 8, 12, 20, 32, 48, 64], Options.BlurRadius);

        foreach (var style in Enum.GetValues<ScreenshotLineStyle>())
        {
            var label = $"{style} line";
            var item = new ListBoxItem { Content = style.ToString(), Tag = style, ToolTip = label };
            System.Windows.Automation.AutomationProperties.SetName(item, label);
            LineStylePicker.Items.Add(item);
        }

        LineStylePicker.SelectedValue = Options.LineStyle;
    }

    private void SelectColorOption(string color)
    {
        if (!ColorPicker.Items.Cast<ListBoxItem>().Any(item => Equals(item.Tag, color)))
        {
            ColorPicker.Items.Add(CreateColorOption("Custom", color));
        }

        ColorPicker.SelectedValue = color;
    }

    private static ListBoxItem CreateColorOption(string name, string color)
    {
        var swatch = new Border
        {
            Width = ColorSwatchSize,
            Height = ColorSwatchSize,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2)
        };
        var label = name == "Custom" ? $"Custom colour {color}" : name;
        var item = new ListBoxItem { Content = swatch, Tag = color, ToolTip = label };
        System.Windows.Automation.AutomationProperties.SetName(item, label);
        return item;
    }

    private ListBoxItem CreateNumericOption(ListBox picker, double value)
    {
        var pixels = $"{value:0.##}";
        var label = $"{System.Windows.Automation.AutomationProperties.GetName(picker)}: {pixels}";
        var item = new ListBoxItem { Content = pixels, Tag = value, ToolTip = label };
        if (picker == BlurPicker)
        {
            item.Content = new { Label = pixels, SampleRadius = value / BlurPreviewScale };
            item.ContentTemplate = (DataTemplate)FindResource("BlurStrengthPreview");
        }

        System.Windows.Automation.AutomationProperties.SetName(item, label);
        return item;
    }

    private void PopulateNumericOptions(ListBox picker, IEnumerable<double> values, double selected)
    {
        foreach (var value in values.Append(selected).Distinct().Order())
        {
            picker.Items.Add(CreateNumericOption(picker, value));
        }

        picker.SelectedValue = selected;
    }

    private void HandleOptionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (isInitializing)
        {
            return;
        }

        if (ColorPicker.SelectedValue is not string color || StrokePicker.SelectedValue is not double strokeWidth ||
            LineStylePicker.SelectedValue is not ScreenshotLineStyle lineStyle ||
            FontSizePicker.SelectedValue is not double fontSize || BlurPicker.SelectedValue is not double blurRadius)
        {
            SetEditorOptions(Options);
            return;
        }

        Options = (Options with
        {
            Color = color,
            StrokeWidth = strokeWidth,
            LineStyle = lineStyle,
            FontSize = fontSize,
            BlurRadius = blurRadius
        }).Normalize();
        UpdateTextEntryStyle();
        ApplySelectedOptions();
    }

    private void HandleToolChecked(object sender, RoutedEventArgs e)
    {
        if (isInitializing || sender is not RadioButton { Tag: string toolName })
        {
            return;
        }

        FinishTextEntry(commit: true);
        CancelDrag();
        CancelCropSelection();
        isCropping = toolName == "Crop";
        isSelecting = toolName == "Select";
        ClearSelectedAnnotation();

        if (isCropping)
        {
            UpdateToolOptions();
            AnnotationCanvas.Cursor = Cursors.Cross;
            SetStatus("Drag to select a crop area, then choose Apply crop. Escape cancels.");
            AnnotationCanvas.Focus();
            return;
        }

        if (isSelecting)
        {
            UpdateToolOptions();
            DrawSelection();
            AnnotationCanvas.Cursor = Cursors.Arrow;
            SetStatus("Select an annotation to move, resize or delete it. Arrow keys nudge, Ctrl+D duplicates. Double-click text to edit.");
            AnnotationCanvas.Focus();
            return;
        }

        selectedTool = Enum.Parse<ScreenshotAnnotationKind>(toolName);
        Options = Options with { Tool = selectedTool };
        UpdateToolOptions();
        DrawSelection();
        AnnotationCanvas.Cursor = selectedTool == ScreenshotAnnotationKind.Text ? Cursors.IBeam : Cursors.Cross;
        SetStatus(selectedTool switch
        {
            ScreenshotAnnotationKind.Pen => "Drag to draw a smooth freehand stroke.",
            ScreenshotAnnotationKind.Line => "Choose a line style, then drag between two points. Hold Shift for 45° steps.",
            ScreenshotAnnotationKind.Text => "Click the screenshot to type text. Ctrl+Enter to place it.",
            ScreenshotAnnotationKind.Blur => "Drag over the area to blur. The change is applied to copied and saved images.",
            ScreenshotAnnotationKind.Rectangle => "Drag on the screenshot to add a rectangle. Hold Shift for a square.",
            ScreenshotAnnotationKind.Ellipse => "Drag on the screenshot to add an ellipse. Hold Shift for a circle.",
            _ => DefaultInstruction
        });

        AnnotationCanvas.Focus();
    }

    private void HandleCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        AnnotationCanvas.Focus();
        if (BeginCanvasGesture(e.GetPosition(AnnotationCanvas), e.ClickCount))
        {
            AnnotationCanvas.CaptureMouse();
        }

        e.Handled = true;
    }

    internal bool BeginCanvasGesture(Point point, int clickCount = 1)
    {
        ValidateSelectionPoint(point);
        FinishTextEntry(commit: true);
        if (isCropping)
        {
            BeginCropSelection(point);
            return true;
        }

        if (isSelecting)
        {
            if (clickCount == 2)
            {
                SelectAnnotationAt(point);
                BeginSelectedTextEdit();
                return false;
            }

            return BeginSelectionDrag(point);
        }

        if (selectedTool == ScreenshotAnnotationKind.Text)
        {
            BeginTextEntry(point);
            return false;
        }

        if (SelectedAnnotation is { } selected)
        {
            if (HitTestSelectionHandle(point) is { } handle)
            {
                return StartSelectionDrag(point, handle);
            }

            if (FindAnnotationAt(point) == selectedAnnotationIndex)
            {
                if (clickCount == 2 && selected.Kind == ScreenshotAnnotationKind.Text)
                {
                    BeginSelectedTextEdit();
                    return false;
                }

                return StartSelectionDrag(point, ScreenshotResizeHandle.Move);
            }
        }

        dragStart = ClampPoint(point);
        drawingDragStarted = false;
        if (selectedTool == ScreenshotAnnotationKind.Pen)
        {
            penSamples.Clear();
            penSamples.Add(dragStart.Value);
            penSampleSpacing = MinimumPenSampleSpacing / ViewScale;
            drawingDragStarted = FindAnnotationAt(dragStart.Value) is null;
            if (drawingDragStarted) { DrawPreview(dragStart.Value, dragStart.Value); }
        }
        return true;
    }

    private bool IsDrawingDrag(Point start, Point end) =>
        Math.Abs(end.X - start.X) * ViewScale >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(end.Y - start.Y) * ViewScale >= SystemParameters.MinimumVerticalDragDistance;

    private void HandleTextEntryKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            FinishTextEntry(commit: false);
            SetStatus("Text cancelled. Click the screenshot to type again.");
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FinishTextEntry(commit: true);
        }
        else
        {
            return;
        }

        AnnotationCanvas.Focus();
        e.Handled = true;
    }

    private void HandleWorkspaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (textAnchor is null || TextInputPanel.IsMouseOver || TextGripBar.IsMouseOver)
        {
            return;
        }

        FinishTextEntry(commit: true);
        AnnotationCanvas.Focus();
        e.Handled = true;
    }

    private void HandleZoomChanged(object sender, RoutedEventArgs e)
    {
        if (isInitializing || sender is not RadioButton { Tag: string zoom })
        {
            return;
        }

        CancelDrag();
        var actualSize = zoom == "Actual";
        ImageViewbox.Stretch = actualSize ? Stretch.None : Stretch.Uniform;
        ImageScrollViewer.HorizontalScrollBarVisibility = actualSize ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ImageScrollViewer.VerticalScrollBarVisibility = actualSize ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ImageScrollViewer.ScrollToHome();
    }

    private void HandleCanvasMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (cropDragStart is not null)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                PreviewCropSelection(e.GetPosition(AnnotationCanvas));
            }
            else
            {
                CancelCropSelection();
            }

            return;
        }

        if (selectionDragStart is not null)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                PreviewSelectionDrag(e.GetPosition(AnnotationCanvas));
            }
            else
            {
                CancelDrag();
            }

            return;
        }

        if (dragStart is null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CancelDrag();
            return;
        }

        PreviewCanvasGesture(e.GetPosition(AnnotationCanvas), IsConstrainKeyDown);
    }

    private static bool IsConstrainKeyDown => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    private Point ConstrainedDragEnd(Point start, Point point, bool constrain) => constrain
        ? ClampPoint(ScreenshotAnnotationGeometry.ConstrainDragEnd(selectedTool, start, ClampPoint(point)))
        : ClampPoint(point);

    internal void PreviewCanvasGesture(Point point, bool constrain = false)
    {
        ValidateSelectionPoint(point);
        if (dragStart is not Point start) { return; }

        point = ConstrainedDragEnd(start, point, constrain);
        drawingDragStarted |= IsDrawingDrag(start, point);
        if (selectedTool == ScreenshotAnnotationKind.Pen && !RecordPenSample(point)) { return; }
        if (drawingDragStarted)
        {
            DrawPreview(start, point);
        }
    }

    private void HandleCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        CompleteCanvasGesture(e.GetPosition(AnnotationCanvas), IsConstrainKeyDown);
        e.Handled = true;
    }

    internal void CompleteCanvasGesture(Point point, bool constrain = false)
    {
        ValidateSelectionPoint(point);
        if (cropDragStart is not null)
        {
            CompleteCropSelection(point);
            return;
        }

        if (selectionDragStart is not null)
        {
            CompleteSelectionDrag(point);
            return;
        }

        if (dragStart is not Point start)
        {
            return;
        }

        var end = ConstrainedDragEnd(start, point, constrain);
        var isDrag = drawingDragStarted || IsDrawingDrag(start, end);
        ImmutableArray<Point> penPoints = [];
        if (isDrag && selectedTool == ScreenshotAnnotationKind.Pen)
        {
            RecordPenSample(end, includeEndpoint: true);
            penPoints = penSamples.ToImmutable();
        }
        CancelDrag();
        if (!isDrag)
        {
            SelectAnnotation(FindAnnotationAt(start));
            SetStatus(SelectedAnnotation is null ? "Drag to draw. Click an annotation to adjust it." :
                "Drag the selection to move it, or drag elsewhere to draw.");
            return;
        }

        if (SelectedAnnotation is not null)
        {
            SelectAnnotation(null);
        }

        CommitAnnotation(start, end, penPoints);
    }

    private void HandleLostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (cropDragStart is not null)
        {
            CancelCropSelection();
        }

        CancelDrag();
        DrawCropSelection();
    }

    private void CancelDrag()
    {
        var hadSelectionPreview = selectionDragStart is not null;
        selectionDragStart = null;
        selectionDragOriginal = null;
        selectionDragPreview = null;
        dragStart = null;
        penSamples.Clear();
        drawingDragStarted = false;
        AnnotationCanvas.Children.Clear();

        if (hadSelectionPreview)
        {
            ScreenshotImage.Source = document.Render();
        }

        if (AnnotationCanvas.IsMouseCaptured)
        {
            AnnotationCanvas.ReleaseMouseCapture();
        }

        DrawSelection();
    }

    private void DrawPreview(Point start, Point end)
    {
        AnnotationCanvas.Children.Clear();
        if (selectedTool is ScreenshotAnnotationKind.Pen or ScreenshotAnnotationKind.Line)
        {
            DrawStrokePreview(start, end);
            return;
        }
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(DrawingOptions.Color));
        Shape preview;

        if (selectedTool == ScreenshotAnnotationKind.Arrow)
        {
            var direction = end - start;

            if (direction.Length < MinimumDragDistance)
            {
                return;
            }

            var headLength = Math.Min(Math.Max(DrawingOptions.StrokeWidth * ArrowHeadStrokeMultiplier, MinimumArrowHeadLength), direction.Length * ArrowHeadLengthRatio);
            direction.Normalize();
            var headBase = end - direction * headLength;
            var perpendicular = new Vector(-direction.Y, direction.X) * headLength * ArrowHeadWidthRatio;
            var geometry = new StreamGeometry();

            using (var context = geometry.Open())
            {
                context.BeginFigure(start, false, false);
                context.LineTo(end, true, false);
                context.BeginFigure(headBase + perpendicular, false, false);
                context.LineTo(end, true, false);
                context.LineTo(headBase - perpendicular, true, false);
            }

            preview = new System.Windows.Shapes.Path { Data = geometry };
        }
        else
        {
            preview = selectedTool == ScreenshotAnnotationKind.Ellipse ? new Ellipse() : new Rectangle();
            preview.Width = Math.Abs(end.X - start.X);
            preview.Height = Math.Abs(end.Y - start.Y);
            Canvas.SetLeft(preview, Math.Min(start.X, end.X));
            Canvas.SetTop(preview, Math.Min(start.Y, end.Y));

            if (selectedTool == ScreenshotAnnotationKind.Blur)
            {
                preview.Fill = (System.Windows.Media.Brush)FindResource("AccentMutedBrush");
                preview.StrokeDashArray = new DoubleCollection { 4, 4 };
                brush = (SolidColorBrush)FindResource("AccentBrush");
            }
        }

        preview.Stroke = brush;
        preview.StrokeThickness = DrawingOptions.StrokeWidth;
        preview.Opacity = PreviewOpacity;
        preview.IsHitTestVisible = false;
        AnnotationCanvas.Children.Add(preview);
    }

    private Point ClampPoint(Point point) => new(
        Math.Clamp(point.X, 0, document.Width),
        Math.Clamp(point.Y, 0, document.Height));

    private void RefreshImage()
    {
        ImageSurface.Width = document.Width;
        ImageSurface.Height = document.Height;
        AnnotationCanvas.Width = document.Width;
        AnnotationCanvas.Height = document.Height;
        ImageDetailsText.Text = $"{document.Width:N0} × {document.Height:N0} px";
        ScreenshotImage.Source = document.Render();
        UndoButton.IsEnabled = document.CanUndo;
        RedoButton.IsEnabled = document.CanRedo;
        DrawSelection();
        UpdateUnsavedTitle();
    }

    private void HandleUndo(object sender, RoutedEventArgs e)
    {
        FinishTextEntry(commit: true);
        CancelDrag();
        CancelCropSelection();
        document.Undo();
        ClearSelectedAnnotation();
        UpdateToolOptions();
        RefreshImage();
        SetStatus("Change undone.");
    }

    private void HandleRedo(object sender, RoutedEventArgs e)
    {
        FinishTextEntry(commit: true);
        CancelDrag();
        CancelCropSelection();
        document.Redo();
        ClearSelectedAnnotation();
        UpdateToolOptions();
        RefreshImage();
        SetStatus("Change restored.");
    }

    private async void HandleCopy(object sender, RoutedEventArgs e) => await CopyImageAsync();

    private async void HandleCopyAndClose(object sender, RoutedEventArgs e) => await CopyImageAsync(closeAfterCopy: true);

    internal async Task CopyImageAsync(bool closeAfterCopy = false)
    {
        if (isCopying)
        {
            return;
        }

        FinishTextEntry(commit: true);
        CancelDrag();
        isCopying = true;
        CopyButton.IsEnabled = false;
        CopyAndCloseButton.IsEnabled = false;

        try
        {
            var image = RenderedImage;
            var snapshot = document.State;
            var initialCrop = cropSelection;

            for (var attempt = 0; attempt < ClipboardAttempts; attempt++)
            {
                if (isClosed)
                {
                    return;
                }

                try
                {
                    copyImage(image);
                }
                catch (ExternalException exception)
                {
                    if (attempt == ClipboardAttempts - 1)
                    {
                        SetStatus($"Could not copy the image. Try again after closing other clipboard tools. {exception.Message}", isError: true);
                        return;
                    }

                    await Task.Delay(ClipboardRetryDelayMilliseconds);
                    continue;
                }

                MarkExported(snapshot);
                ImageExported?.Invoke(image);
                SetStatus("Edited image copied to the clipboard.");

                if (closeAfterCopy && !isClosed)
                {
                    if (document.HasSameContent(snapshot) && !HasPendingTextChanges
                        && dragStart is null && selectionDragStart is null && cropDragStart is null && cropSelection == initialCrop)
                    {
                        Close();
                    }
                    else
                    {
                        SetStatus("Image copied. The editor stayed open because you have newer edits.");
                    }
                }

                return;
            }
        }
        finally
        {
            isCopying = false;
            CopyButton.IsEnabled = true;
            CopyAndCloseButton.IsEnabled = true;
        }
    }

    private void HandleSave(object sender, RoutedEventArgs e) => TrySaveImage();

    private async void HandlePreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (HandleImageImportKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && isCropping)
        {
            CancelCropMode();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && isCropping && Keyboard.FocusedElement is not TextBoxBase)
        {
            ApplyCropSelection();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && textAnchor is not null)
        {
            FinishTextEntry(commit: false);
            AnnotationCanvas.Focus();
            SetStatus("Text cancelled. Click the screenshot to type again.");
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && (dragStart is not null || selectionDragStart is not null))
        {
            CancelDrag();
            e.Handled = true;
            return;
        }

        if (AnnotationCanvas.IsKeyboardFocused && HandleSelectionKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase and not ComboBox)
        {
            if (SelectedAnnotation is not null && e.Key == Key.Delete)
            {
                DeleteSelectedAnnotation();
                e.Handled = true;
                return;
            }

            if (SelectedAnnotation?.Kind == ScreenshotAnnotationKind.Text && e.Key == Key.Enter)
            {
                BeginSelectedTextEdit();
                e.Handled = true;
                return;
            }

            if (SelectedAnnotation is not null && e.Key == Key.Escape)
            {
                SelectAnnotation(null);
                e.Handled = true;
                return;
            }

            var tool = e.Key switch
            {
                Key.V => SelectTool,
                Key.A => ArrowTool,
                Key.P => PenTool,
                Key.L => LineTool,
                Key.R => RectangleTool,
                Key.E => EllipseTool,
                Key.T => TextTool,
                Key.B => BlurTool,
                Key.C => CropTool,
                _ => null
            };

            if (tool is not null)
            {
                tool.IsChecked = true;
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            await CopyImageAsync(closeAfterCopy: true);
            return;
        }

        if (Keyboard.FocusedElement is not TextBoxBase && HandleRedoKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBoxBase && e.Key != Key.S)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Z when document.CanUndo:
                HandleUndo(this, e);
                break;
            case Key.C:
                e.Handled = true;
                await CopyImageAsync();
                break;
            case Key.S:
                HandleSave(this, e);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    internal bool HandleRedoKey(Key key, ModifierKeys modifiers)
    {
        var isRedoShortcut = key == Key.Y && modifiers == ModifierKeys.Control
            || key == Key.Z && modifiers == (ModifierKeys.Control | ModifierKeys.Shift);

        if (!isRedoShortcut || !document.CanRedo)
        {
            return false;
        }

        HandleRedo(this, new RoutedEventArgs());
        return true;
    }

    internal bool HandleImageImportKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers != ModifierKeys.Control)
        {
            return false;
        }

        if (key == Key.O)
        {
            OpenImage();
            return true;
        }

        if (key == Key.V && Keyboard.FocusedElement is not TextBoxBase)
        {
            PasteImage();
            return true;
        }

        return false;
    }

    private void SetStatus(string text, bool isError = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "ErrorBrush" : "TextSecondaryBrush");
    }
}
