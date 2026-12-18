using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinUtil.Models;
using WinUtil.Services;
using WinUtil.Views;

namespace WinUtil.Tests;

internal static partial class ScreenshotEditorWindowTests
{
    private const uint GetWindowIconMessage = 0x007F;
    private const int SmallWindowIcon = 0;
    private const int LargeWindowIcon = 1;
    private const int IconSampleHorizontalDivisor = 2;
    private const int IconSampleVerticalDivisor = 8;
    private static readonly Color ApplicationIconAccent = Color.FromArgb(255, 117, 217, 201);

    internal static void ExecutableEmbedsTheWinUtilIcon()
    {
        var executablePath = Path.ChangeExtension(typeof(App).Assembly.Location, ".exe");
        TestAssert.True(File.Exists(executablePath));
        using var icon = Icon.ExtractAssociatedIcon(executablePath);
        TestAssert.True(icon is not null);
        using var bitmap = icon!.ToBitmap();
        TestAssert.Equal(ApplicationIconAccent.ToArgb(),
            bitmap.GetPixel(bitmap.Width / IconSampleHorizontalDivisor, bitmap.Height / IconSampleVerticalDivisor).ToArgb());
    }

    internal static void EveryWindowSuppliesBrandedNativeIcons() => RunOnStaThread(() =>
    {
        EnsureApplicationResources();
        using var directory = new TemporaryDirectory();
        var owner = new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi));
        try
        {
            new WindowInteropHelper(owner).EnsureHandle();
            var windows = new (Func<Window> Create, string IconKey)[]
            {
                (() => new SettingsWindow(new SettingsStore(directory.PathFor("settings.json")), WidgetSettings.Default,
                    _ => null, _ => { }, () => { }, _ => null), "WinUtilWindowIcon"),
                (() => new ScreenshotEditorWindow(CreateImage(TestImageWidth, TestImageHeight, StandardDpi)), "ScreenshotWindowIcon"),
                (() => new ScreenshotHistoryWindow(new ScreenshotHistoryStore(directory.PathFor("history")), _ => { }), "ScreenshotWindowIcon"),
                (() => new ScreenshotResizeDialog(owner, TestImageWidth, TestImageHeight), "ScreenshotWindowIcon"),
                (() => new ScreenshotCloseDialog(owner), "ScreenshotWindowIcon"),
                (() => new WidgetWindow(WidgetSettings.Default, _ => { }, new ImportBatteryProvider(), new ImportAudioProvider()), "WinUtilWindowIcon"),
                (() => new TaskListerWindow(new System.Windows.Controls.Grid()), "WinUtilWindowIcon"),
                (() => new SpotlightWindow(() => WidgetSettings.Default, _ => { }), "WinUtilWindowIcon")
            };
            foreach (var (create, iconKey) in windows)
            {
                var window = create();
                try
                {
                    TestAssert.Equal(window.FindResource(iconKey), window.Icon);
                    var handle = new WindowInteropHelper(window).EnsureHandle();
                    TestAssert.True(GetWindowIcon(handle, GetWindowIconMessage, SmallWindowIcon, nint.Zero) != nint.Zero);
                    TestAssert.True(GetWindowIcon(handle, GetWindowIconMessage, LargeWindowIcon, nint.Zero) != nint.Zero);
                }
                finally
                {
                    if (window is WidgetWindow widget) { widget.AllowClose(); }
                    else { window.Close(); }
                }
            }
        }
        finally { owner.CloseAfterConfirmation(); }
    });

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint GetWindowIcon(nint window, uint message, nint iconSize, nint parameter);
}
