using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinUtil.Models;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

namespace WinUtil.Views;

public partial class TaskListerWindow : Window
{
    private const double FullSlideMilliseconds = 180;
    private const double PercentScale = 100;
    private const uint KeepZOrder = 0x0004;
    private const uint DoNotActivate = 0x0010;
    private static readonly nint PerMonitorAwareV2 = -4;

    private readonly Func<Point> getCursorPosition;
    private readonly Func<bool> animationsEnabled;
    private DoubleAnimation? slideAnimation;
    private bool isOpen;

    internal TaskListerWindow(UIElement content, Func<Point>? getCursorPosition = null, Func<bool>? animationsEnabled = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        InitializeComponent();
        TaskContent.Content = content;
        this.getCursorPosition = getCursorPosition ?? (() => Forms.Cursor.Position);
        this.animationsEnabled = animationsEnabled ?? (() => SystemParameters.ClientAreaAnimation);
    }

    internal void Toggle(int heightPercent)
    {
        if (isOpen)
        {
            Dismiss();
            return;
        }

        var hiddenFraction = IsVisible && SlidePane.ActualHeight > 0
            ? Math.Clamp(-SlideOffset.Y / SlidePane.ActualHeight, 0, 1)
            : 1;
        ShowOnCursorScreen(heightPercent);
        isOpen = true;
        SlidePane.Visibility = Visibility.Visible;
        Animate(-SlidePane.ActualHeight * hiddenFraction, 0);
        Activate();
        if (TaskContent.Content is TaskListView tasks)
        {
            tasks.FocusNewTask();
        }
    }

    internal static Rectangle CalculateBounds(Rectangle workArea, int heightPercent)
    {
        var percent = Math.Clamp(heightPercent, WidgetSettings.MinimumTaskListerHeightPercent, WidgetSettings.MaximumTaskListerHeightPercent);
        var height = (int)Math.Round(workArea.Height * (percent / PercentScale));
        return new Rectangle(workArea.Left, workArea.Top, workArea.Width, Math.Max(1, height));
    }

    protected override void OnClosed(EventArgs e)
    {
        slideAnimation = null;
        SlideOffset.BeginAnimation(TranslateTransform.YProperty, null);
        base.OnClosed(e);
    }

    private void ShowOnCursorScreen(int heightPercent)
    {
        // A monitor's desktop origin is in physical pixels and cannot be scaled using a different monitor's DPI.
        var previousContext = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        if (previousContext == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        try
        {
            var monitor = Forms.Screen.FromPoint(getCursorPosition());
            var bounds = CalculateBounds(monitor.WorkingArea, heightPercent);
            var handle = new WindowInteropHelper(this).EnsureHandle();
            if (!monitor.Equals(Forms.Screen.FromHandle(handle)))
            {
                // Crossing to a different DPI can make Windows suggest a new size before final placement.
                PositionWindow(handle, bounds);
            }
            if (!IsVisible)
            {
                SlidePane.Visibility = Visibility.Hidden;
                Show();
            }
            PositionWindow(handle, bounds);
            UpdateLayout();
        }
        finally
        {
            if (SetThreadDpiAwarenessContext(previousContext) == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        }
    }

    private static void PositionWindow(nint handle, Rectangle bounds)
    {
        if (!SetWindowPos(handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, KeepZOrder | DoNotActivate))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private void Dismiss()
    {
        if (!isOpen) { return; }
        isOpen = false;
        Animate(SlideOffset.Y, -SlidePane.ActualHeight);
    }

    private void Animate(double from, double to)
    {
        slideAnimation = null;
        SlideOffset.BeginAnimation(TranslateTransform.YProperty, null);
        SlideOffset.Y = to;
        if (!animationsEnabled() || from == to)
        {
            if (!isOpen) { Hide(); }
            return;
        }

        var remainingFraction = Math.Abs(to - from) / SlidePane.ActualHeight;
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(FullSlideMilliseconds * remainingFraction))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        slideAnimation = animation;
        animation.Completed += (_, _) =>
        {
            if (slideAnimation != animation) { return; }
            slideAnimation = null;
            if (!isOpen) { Hide(); }
        };
        SlideOffset.BeginAnimation(TranslateTransform.YProperty, animation);
    }

    private void HandleDismiss(object sender, RoutedEventArgs e) => Dismiss();

    private void HandlePreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Dismiss();
            e.Handled = true;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
