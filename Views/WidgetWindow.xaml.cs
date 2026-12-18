using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinUtil.Models;
using WinUtil.Services;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace WinUtil.Views;

public partial class WidgetWindow : Window
{
    private static readonly TimeSpan AudioUpdateInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AutoHidePollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BatteryUpdateInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ClockUpdateInterval = TimeSpan.FromSeconds(1);
    private static readonly Duration VisibilityFadeDuration = new(TimeSpan.FromMilliseconds(300));
    private const double MinimumVisibleWidgetArea = 48;

    private readonly IAudioDeviceProvider audioDeviceProvider;
    private readonly DispatcherTimer audioTimer;
    private readonly DispatcherTimer autoHideTimer;
    private readonly IBatteryStatusProvider batteryStatusProvider;
    private readonly BatteryAlertPolicy batteryAlertPolicy = new();
    private readonly Action<IReadOnlyList<BatteryDevice>>? notifyLowBatteries;
    private readonly Action? openSettings;
    private readonly DispatcherTimer batteryTimer;
    private readonly CancellationTokenSource batteryUpdateCancellation = new();
    private readonly DispatcherTimer clockTimer;
    private readonly WidgetPositionPersistence positionPersistence;
    private bool canClose;
    private WidgetSettings currentSettings;
    private bool isFaded;
    private bool isBatteryUpdateInProgress;
    private DateTime lastMouseLeaveAt;

    internal WidgetWindow(
        WidgetSettings settings,
        Action<WidgetSettings> saveSettings,
        IBatteryStatusProvider batteryStatusProvider,
        IAudioDeviceProvider audioDeviceProvider,
        Action<IReadOnlyList<BatteryDevice>>? notifyLowBatteries = null,
        Action? openSettings = null)
    {
        InitializeComponent();
        this.openSettings = openSettings;
        SettingsButton.Visibility = openSettings is null ? Visibility.Collapsed : Visibility.Visible;
        this.batteryStatusProvider = batteryStatusProvider;
        this.audioDeviceProvider = audioDeviceProvider;
        this.notifyLowBatteries = notifyLowBatteries;
        currentSettings = settings.Normalize();
        positionPersistence = new WidgetPositionPersistence(() => currentSettings, saveSettings);
        autoHideTimer = new DispatcherTimer { Interval = AutoHidePollInterval };
        autoHideTimer.Tick += HandleAutoHideTick;
        clockTimer = new DispatcherTimer { Interval = ClockUpdateInterval };
        clockTimer.Tick += HandleClockTick;
        batteryTimer = new DispatcherTimer { Interval = BatteryUpdateInterval };
        batteryTimer.Tick += HandleBatteryTimerTick;
        audioTimer = new DispatcherTimer { Interval = AudioUpdateInterval };
        audioTimer.Tick += HandleAudioTimerTick;
        LocationChanged += HandleLocationChanged;
        RestorePosition();
        clockTimer.Start();
        batteryTimer.Start();
        audioTimer.Start();
        ApplySettings(currentSettings);
        _ = UpdateBatteryStatusAsync();
        UpdateAudioStatus();
    }

    internal WidgetSettings CurrentSettings => currentSettings;

    internal void AllowClose()
    {
        positionPersistence.SaveNow();
        canClose = true;
        Close();
    }

    internal void ShowWidget()
    {
        var wasHidden = !IsVisible;
        if (wasHidden)
        {
            Show();
        }

        // Toggling Topmost raises the widget above other windows without taking keyboard focus from the active app.
        Topmost = true;
        Topmost = currentSettings.KeepOnTop;
        FadeIn(fromTransparent: wasHidden);
        StartAutoHideCountdown();
    }

    internal void ApplySettings(WidgetSettings settings)
    {
        currentSettings = settings.Normalize();
        Opacity = currentSettings.Opacity;
        Topmost = currentSettings.KeepOnTop;
        WidgetBackgroundBrush.Opacity = currentSettings.BackgroundOpacity;

        if (!FadesWhenIdle)
        {
            autoHideTimer.Stop();
            if (isFaded)
            {
                FadeIn();
            }
        }
        else if (isFaded)
        {
            Opacity = currentSettings.FadedOpacity;
        }
        else if (!IsMouseOver)
        {
            StartAutoHideCountdown();
        }

        UpdateClock();
    }

    private bool FadesWhenIdle => currentSettings.AutoHideDelaySeconds != WidgetSettings.NeverAutoHideDelaySeconds;

    private void HandleOpenSettings(object sender, RoutedEventArgs e) => openSettings?.Invoke();

    protected override void OnClosing(CancelEventArgs e)
    {
        CancelOutputVolumeAdjustment();
        if (!canClose)
        {
            positionPersistence.SaveNow();
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        LocationChanged -= HandleLocationChanged;
        positionPersistence.Dispose();
        autoHideTimer.Stop();
        autoHideTimer.Tick -= HandleAutoHideTick;
        batteryTimer.Stop();
        batteryTimer.Tick -= HandleBatteryTimerTick;
        batteryUpdateCancellation.Cancel();
        batteryUpdateCancellation.Dispose();
        audioTimer.Stop();
        audioTimer.Tick -= HandleAudioTimerTick;
        clockTimer.Stop();
        clockTimer.Tick -= HandleClockTick;
        CloseAudioControls();
        base.OnClosed(e);
    }

    private void HandleClockTick(object? sender, EventArgs e)
    {
        UpdateClock();
    }

    private async void HandleBatteryTimerTick(object? sender, EventArgs e)
    {
        await UpdateBatteryStatusAsync();
    }

    private void HandleAudioTimerTick(object? sender, EventArgs e)
    {
        UpdateAudioStatus();
    }

    private void HandleLocationChanged(object? sender, EventArgs e)
    {
        if (double.IsNaN(Left) || double.IsNaN(Top))
        {
            return;
        }

        currentSettings = currentSettings with { Left = Left, Top = Top };
        positionPersistence.ScheduleSave();
    }

    private void HandleAutoHideTick(object? sender, EventArgs e)
    {
        var elapsed = DateTime.UtcNow - lastMouseLeaveAt;

        if (elapsed >= TimeSpan.FromSeconds(currentSettings.AutoHideDelaySeconds))
        {
            autoHideTimer.Stop();
            FadeOut();
        }
    }

    private void HandleDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && CanDragFrom(e.OriginalSource as DependencyObject))
        {
            DragMove();
        }
    }

    internal static bool CanDragFrom(DependencyObject? source)
    {
        if (source is null)
        {
            return false;
        }

        while (source is not null)
        {
            if (source is ButtonBase or TextBoxBase or Selector or RangeBase)
            {
                return false;
            }

            source = source is FrameworkContentElement content ? content.Parent : VisualTreeHelper.GetParent(source);
        }

        return true;
    }

    private void HandleMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        autoHideTimer.Stop();

        if (isFaded)
        {
            FadeIn();
        }
    }

    private void HandleMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        StartAutoHideCountdown();
    }

    internal void FadeIn(bool fromTransparent = false)
    {
        if (fromTransparent)
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
        }

        isFaded = false;
        BeginAnimation(OpacityProperty, CreateOpacityAnimation(currentSettings.Opacity));
    }

    internal void FadeOut()
    {
        if (IsMouseOver)
        {
            return;
        }

        isFaded = true;
        BeginAnimation(OpacityProperty, CreateOpacityAnimation(currentSettings.FadedOpacity));
    }

    private static DoubleAnimation CreateOpacityAnimation(double targetOpacity) => new()
    {
        Duration = VisibilityFadeDuration,
        To = targetOpacity
    };

    private void StartAutoHideCountdown()
    {
        if (!FadesWhenIdle)
        {
            return;
        }

        lastMouseLeaveAt = DateTime.UtcNow;
        autoHideTimer.Start();
    }

    private void RestorePosition()
    {
        if (currentSettings.Left is not double savedLeft || currentSettings.Top is not double savedTop)
        {
            return;
        }

        WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        Left = Math.Clamp(savedLeft, MinimumLeft, MaximumLeft);
        Top = Math.Clamp(savedTop, MinimumTop, MaximumTop);
    }

    private double MinimumLeft => SystemParameters.VirtualScreenLeft - Width + MinimumVisibleWidgetArea;

    private double MaximumLeft => SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - MinimumVisibleWidgetArea;

    private double MinimumTop => SystemParameters.VirtualScreenTop - Height + MinimumVisibleWidgetArea;

    private double MaximumTop => SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - MinimumVisibleWidgetArea;

    private void UpdateClock()
    {
        var now = DateTime.Now;
        TimeText.Text = WidgetClockFormatter.FormatTime(now, currentSettings, CultureInfo.CurrentCulture);
        DateText.Text = WidgetClockFormatter.FormatDate(now, currentSettings.DateFormat, CultureInfo.CurrentCulture);
    }

    internal async Task UpdateBatteryStatusAsync()
    {
        if (isBatteryUpdateInProgress || batteryUpdateCancellation.IsCancellationRequested)
        {
            return;
        }

        isBatteryUpdateInProgress = true;

        try
        {
            var snapshot = await batteryStatusProvider.GetSnapshotAsync(batteryUpdateCancellation.Token);
            if (batteryUpdateCancellation.IsCancellationRequested)
            {
                return;
            }

            BatteryDevicesItemsControl.ItemsSource = snapshot.Devices;
            BatteryDevicesItemsControl.Visibility = snapshot.HasDevices ? Visibility.Visible : Visibility.Collapsed;
            BatteryEmptyText.Visibility = snapshot.HasDevices ? Visibility.Collapsed : Visibility.Visible;
            BatteryStatusText.Text = snapshot.ErrorMessage is null ? "LIVE" : "UNAVAILABLE";
            BatteryStatusText.ToolTip = snapshot.ErrorMessage;
            var lowBatteries = batteryAlertPolicy.Evaluate(snapshot, currentSettings.BatteryAlerts);
            if (lowBatteries.Count > 0)
            {
                notifyLowBatteries?.Invoke(lowBatteries);
            }
        }
        catch (OperationCanceledException) when (batteryUpdateCancellation.IsCancellationRequested)
        {
        }
        finally
        {
            isBatteryUpdateInProgress = false;
        }
    }

}
