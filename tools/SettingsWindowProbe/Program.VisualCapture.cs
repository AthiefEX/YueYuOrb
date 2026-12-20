using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Wpf = System.Windows.Controls;

namespace SettingsWindowProbe;

internal static partial class Program
{
    // Renders the real settings window in all three themes so a visual change can be reviewed
    // without launching the whole app. Nothing here mutates user data: the profile, the SQLite
    // store and the wallpaper all live in a throwaway artifacts folder.
    private static void CaptureSettingsVisual()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "settings-visual");
        Directory.CreateDirectory(output);
        var paths = new AppDataPaths(Path.Combine(output, "profile-" + Guid.NewGuid().ToString("N")));
        paths.EnsureCreated();
        using var store = new AssistantStore(Path.Combine(paths.Root, "assistant", "assistant.db"));
        var settings = AppSettings.CreateDefault();
        var window = new SettingsWindow(
            new FixedSettingsCoordinator(settings),
            paths,
            currentAppPath: null,
            new NullCredentialStore(),
            new NullTranslationProviderFactory(),
            () => [],
            assistantStore: store,
            assistantCredentials: new AssistantProbeCredentials())
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = 0
        };
        try
        {
            window.Show();
            PumpDispatcher();
            VerifySettingsSearchAndCaption(window);
            try { window.SelectAssistantPage(); } catch (InvalidOperationException) { /* assistant tab is optional here */ }
            PumpDispatcher();

            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                ThemeService.Apply(theme);
                PumpDispatcher();
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(output, $"settings-{theme}.png"));
            }

            var tabs = (System.Windows.Controls.TabControl)window.FindName("SettingsTabControl")!;
            tabs.SelectedIndex = tabs.Items.Count - 1;
            PumpDispatcher();
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(output, "settings-about-first.png"));
            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                ThemeService.Apply(theme);
                tabs.SelectedIndex = 0;
                PumpDispatcher();
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(output, $"settings-general-{theme}.png"));
            }

            try { window.SelectAssistantPage(); } catch (InvalidOperationException) { /* assistant tab is optional here */ }
            ThemeService.Apply(AppTheme.Dark);
            for (var index = 0; index < tabs.Items.Count; index++)
            {
                tabs.SelectedIndex = index;
                PumpDispatcher();
                if (tabs.SelectedItem is System.Windows.Controls.TabItem)
                    foreach (var scroller in Descendants(window).OfType<System.Windows.Controls.ScrollViewer>())
                        scroller.ScrollToVerticalOffset(0);
                PumpDispatcher();
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(output, $"settings-tab-{index:00}.png"));
            }
            var wallpaper = Path.Combine(paths.Assets, "background.png");
            Directory.CreateDirectory(paths.Assets);
            WriteProbeWallpaper(wallpaper, bright: false);
            var custom = settings with { General = settings.General with { Theme = AppTheme.Dark }, CustomBackground = new CustomBackgroundSettings { Enabled = true, Opacity = 1 } };
            ThemeService.Apply(custom.General.Theme);
            ThemeService.ApplyCustomBackground(custom, paths.Assets);
            PumpDispatcher();
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(output, "settings-custom-image.png"));

            // A bright wallpaper is the adversarial case: light text over a light photo.
            WriteProbeWallpaper(wallpaper, bright: true);
            ThemeService.ApplyCustomBackground(custom, paths.Assets);
            PumpDispatcher();
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(output, "settings-custom-image-bright.png"));

            Console.WriteLine($"settings.visual.capture=PASS ({(Directory.GetFiles(output, "*.png").Length)} frames)");
        }
        finally
        {
            window.Hide();
        }
    }

    private static void VerifySettingsSearchAndCaption(SettingsWindow window)
    {
        var tabs = (Wpf.TabControl)window.FindName("SettingsTabControl");
        var status = (Wpf.TextBlock)window.FindName("SaveStatusText");
        if (status.Text == "有未保存的修改")
            throw new InvalidOperationException("Settings already reports changes when first opened.");

        var search = (Wpf.TextBox)window.FindName("SettingsSearchBox");
        search.Text = "黑夜模式降暗程度";
        var results = (Wpf.ListBox)window.FindName("SettingsSearchResults");
        if (results.Items.Count == 0)
            throw new InvalidOperationException("Search missed the night dimming setting.");
        search.RaiseEvent(new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(search), 0, Key.Enter)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        });
        if (tabs.SelectedItem is not Wpf.TabItem selected || AutomationProperties.GetName(selected) != "亮度")
            throw new InvalidOperationException("Search did not navigate to the brightness page.");

        var maximize = (Wpf.Button)window.FindName("MaximizeSettingsButton");
        var center = maximize.PointToScreen(new Point(maximize.ActualWidth / 2, maximize.ActualHeight / 2));
        var point = ((int)center.Y << 16) | ((int)center.X & 0xFFFF);
        var hit = SendSettingsMessage(new WindowInteropHelper(window).Handle, 0x0084, 0, point);
        if (hit != 9)
            throw new InvalidOperationException($"The settings maximize button did not report HTMAXBUTTON: {hit}.");
        Console.WriteLine("settings.searchNavigate=PASS; caption.nativeHitTest=HTMAXBUTTON; initialSaveStatus=clean");
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendSettingsMessage(nint window, uint message, nint wParam, nint lParam);

    private static void PumpDispatcher()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    // A synthetic dusk ridge line: dark enough to stand in for a real photo without shipping one.
    private static void WriteProbeWallpaper(string path, bool bright)
    {
        const int width = 1600, height = 1000;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var sky = bright
                ? new LinearGradientBrush(Color.FromRgb(0xE8, 0xF3, 0xFF), Color.FromRgb(0xF9, 0xD9, 0xB4), new Point(0.5, 0), new Point(0.5, 1))
                : new LinearGradientBrush(Color.FromRgb(0x0B, 0x22, 0x3C), Color.FromRgb(0x2E, 0x6E, 0xA6), new Point(0.5, 0), new Point(0.5, 1));
            context.DrawRectangle(sky, null, new Rect(0, 0, width, height));
            var glow = bright
                ? new RadialGradientBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF))
                : new RadialGradientBrush(Color.FromArgb(0xB0, 0x7F, 0xC4, 0xFF), Color.FromArgb(0x00, 0x7F, 0xC4, 0xFF));
            context.DrawEllipse(glow, null, new Point(width * 0.72, height * 0.28), 380, 380);
            var far = bright ? Color.FromRgb(0xB9, 0xD3, 0xEE) : Color.FromRgb(0x10, 0x2E, 0x4C);
            var near = bright ? Color.FromRgb(0x8F, 0xB2, 0xD6) : Color.FromRgb(0x0A, 0x20, 0x38);
            context.DrawGeometry(new SolidColorBrush(far), null, Ridge(width, height, 0.58, [0.10, 0.34, 0.55, 0.78, 1.02]));
            context.DrawGeometry(new SolidColorBrush(near), null, Ridge(width, height, 0.74, [0.02, 0.26, 0.48, 0.7, 0.94]));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static StreamGeometry Ridge(int width, int height, double baseline, double[] peaks)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(0, height), true, true);
            for (var index = 0; index < peaks.Length; index++)
            {
                var x = width * peaks[index];
                var y = height * (index % 2 == 0 ? baseline - 0.16 : baseline);
                context.LineTo(new Point(x, y), true, false);
            }
            context.LineTo(new Point(width, height), true, false);
        }
        geometry.Freeze();
        return geometry;
    }
}
