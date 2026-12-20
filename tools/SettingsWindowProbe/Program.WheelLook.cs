using System.IO;
using System.Windows;
using System.Windows.Controls;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;
using System.Windows.Media;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using FloatDesk.App.Launcher;

namespace SettingsWindowProbe;

/// <summary>
/// Captures the wheel under every appearance the settings can produce, so the fan mode, the drawer
/// height, the capsule size and the per-theme colours are reviewed as pixels rather than as settings
/// values. Each shot is also composited over a wallpaper, because the panel is translucent glass.
/// </summary>
internal static partial class Program
{
    private static string WheelLookDirectory =>
        Environment.GetEnvironmentVariable("FLOATDESK_PROBE_OUT") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.CurrentDirectory, "artifacts", "wheel-look-1.4.45");

    private static async Task RunWheelLookProbeAsync()
    {
        Directory.CreateDirectory(WheelLookDirectory);
        var launchers = CreateLookLaunchers();
        var icons = new ProbeIconProvider();

        await CaptureLookAsync("dark-default", AppTheme.Dark, new WheelSettings(), launchers, icons);
        await CaptureLookAsync("light-default", AppTheme.Light, new WheelSettings(), launchers, icons);
        await CaptureLookAsync(
            "dark-fan",
            AppTheme.Dark,
            new WheelSettings { UnfoldStyle = WheelUnfoldStyle.Fan },
            launchers,
            icons,
            unfoldFrames: [70, 140, 230]);
        await CaptureLookAsync(
            "light-fan",
            AppTheme.Light,
            new WheelSettings { UnfoldStyle = WheelUnfoldStyle.Fan },
            launchers,
            icons,
            unfoldFrames: [90, 200]);
        await CaptureLookAsync(
            "dark-no-labels",
            AppTheme.Dark,
            new WheelSettings { ShowLabels = false },
            launchers,
            icons);
        await CaptureLookAsync(
            "light-no-labels",
            AppTheme.Light,
            new WheelSettings { ShowLabels = false },
            launchers,
            icons);
        await CaptureLookAsync(
            "dark-custom-pill",
            AppTheme.Dark,
            new WheelSettings
            {
                LabelColorDark = "#FF5A6E",
                LabelOpacityDark = 42,
                LabelSizePercent = 125,
                LabelTextColorDark = "#FFF3F6"
            },
            launchers,
            icons);
        await CaptureLookAsync(
            "light-custom-pill",
            AppTheme.Light,
            new WheelSettings
            {
                LabelColorLight = "#8E6BFF",
                LabelOpacityLight = 46,
                LabelSizePercent = 118,
                LabelTextColorLight = "#FFFFFF"
            },
            launchers,
            icons);
        await CaptureLookAsync(
            "dark-rows-4",
            AppTheme.Dark,
            new WheelSettings { VisibleRows = 4 },
            launchers,
            icons);
        await CaptureLookAsync(
            "dark-rows-8",
            AppTheme.Dark,
            new WheelSettings { VisibleRows = 8 },
            launchers,
            icons);
        await CaptureLookAsync(
            "dark-gap-80",
            AppTheme.Dark,
            new WheelSettings { OrbGap = 80 },
            launchers,
            icons);
        // The slider's floor: the closest the fan can now sit to the sphere.
        await CaptureLookAsync(
            "dark-gap-min",
            AppTheme.Dark,
            new WheelSettings { OrbGap = WheelSettings.MinimumOrbGap },
            launchers,
            icons);
        // The band and the arc have to mirror when the panel opens to the left of the sphere.
        var work = FloatDesk.Windows.Windows.DisplayTopology.GetMonitors().FirstOrDefault()?.WorkArea;
        if (work is { Width: > 900 } area)
        {
            await CaptureLookAsync(
                "dark-opens-left",
                AppTheme.Dark,
                new WheelSettings(),
                launchers,
                icons,
                orb: new PixelRect(area.Right - 96, area.Top + 260, 56, 56));
        }
        await CaptureWheelSettingsCardAsync();
        Console.WriteLine($"look.dir={WheelLookDirectory}");
    }

    /// <summary>
    /// Captures the new wheel appearance card on the merged "orb and wheel" page, so the controls
    /// can be checked against the rest of the page instead of being read from XAML.
    /// </summary>
    private static async Task CaptureWheelSettingsCardAsync()
    {
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
        {
            ThemeService.Apply(theme);
            var settings = AppSettings.CreateDefault() with
            {
                General = new GeneralSettings(false, theme)
            };
            var window = new SettingsWindow(
                new FixedSettingsCoordinator(settings),
                new AppDataPaths(),
                currentAppPath: null,
                new NullCredentialStore(),
                new NullTranslationProviderFactory(),
                () => []);
            window.Show();
            await PumpAsync(400);
            var tabs = (TabControl?)typeof(SettingsWindow)
                .GetField(
                    "SettingsTabControl",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(window)
                ?? throw new InvalidOperationException("The settings window has no tab host.");
            var merged = tabs.Items.OfType<TabItem>().First(candidate =>
                System.Windows.Automation.AutomationProperties.GetName(candidate) == "悬浮球与轮盘");
            tabs.SelectedItem = merged;
            await PumpAsync(400);
            var categories = Descendants(window)
                .OfType<TabControl>()
                .First(candidate => !ReferenceEquals(candidate, tabs));
            categories.SelectedItem = categories.Items.OfType<TabItem>().First(candidate =>
                string.Equals(candidate.Header?.ToString(), "轮盘", StringComparison.Ordinal));
            await PumpAsync(400);
            if (window.FindName("WheelAppearanceCard") is not FrameworkElement card)
                throw new InvalidOperationException("The wheel appearance card never rendered.");
            card.BringIntoView();
            await PumpAsync(400);
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(WheelLookDirectory, $"settings-wheel-appearance-{theme}.png"));
            var pageScroller = Ancestor<ScrollViewer>(card);
            if (pageScroller is not null)
            {
                pageScroller.ScrollToVerticalOffset(pageScroller.VerticalOffset + 430);
                await PumpAsync(350);
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(WheelLookDirectory, $"settings-wheel-pill-{theme}.png"));
            }

            // The orb page used to bring its own scroll host into the category; it now lives directly
            // in the category's host, so both the top and a scrolled frame are captured to prove the
            // page still lays out and moves.
            categories.SelectedItem = categories.Items.OfType<TabItem>().First(candidate =>
                candidate.Header?.ToString()?.Contains("悬浮球", StringComparison.Ordinal) == true);
            await PumpAsync(400);
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(WheelLookDirectory, $"settings-orb-{theme}.png"));
            if (Descendants(window).OfType<ScrollViewer>()
                    .Where(host => host.ScrollableHeight > 1)
                    .OrderByDescending(host => host.ScrollableHeight)
                    .FirstOrDefault() is { } orbPage)
            {
                orbPage.ScrollToVerticalOffset(orbPage.ScrollableHeight);
                await PumpAsync(350);
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(WheelLookDirectory, $"settings-orb-scrolled-{theme}.png"));
            }
            window.Close();
            Console.WriteLine($"look.settings.{theme}=PASS");
        }
    }

    private static async Task CaptureLookAsync(
        string name,
        AppTheme theme,
        WheelSettings wheel,
        LauncherItem[] launchers,
        ProbeIconProvider icons,
        int[]? unfoldFrames = null,
        PixelRect? orb = null)
    {
        ThemeService.Apply(theme);
        var settings = AppSettings.CreateDefault() with
        {
            // The pill colours are picked per theme from the settings, so the probe has to state the
            // theme it is rendering instead of inheriting "follow the system" from the defaults.
            General = new GeneralSettings(false, theme),
            Launchers = launchers,
            Wheel = wheel
        };
        var panel = new QuickPanelWindow(icons);
        panel.Apply(settings, false, "probe");
        panel.ShowNear(null!, orb ?? new PixelRect(420, 320, 56, 56));
        await PumpAsync(500);
        ForceWheelVisible(panel);
        await PumpAsync(200);
        panel.UpdateLayout();
        var shot = Path.Combine(WheelLookDirectory, $"{name}.png");
        CaptureProbeWindow(panel, shot);
        CompositeOverWallpaper(shot, theme == AppTheme.Dark, Path.Combine(WheelLookDirectory, $"{name}-wallpaper.png"));

        if (panel.FindName("WheelScroller") is ScrollViewer scroller && scroller.ScrollableHeight > 0)
        {
            scroller.ScrollToVerticalOffset(scroller.ScrollableHeight / 2);
            await PumpAsync(220);
            panel.UpdateLayout();
            ForceWheelVisible(panel);
            var scrolled = Path.Combine(WheelLookDirectory, $"{name}-scrolled.png");
            CaptureProbeWindow(panel, scrolled);
            CompositeOverWallpaper(
                scrolled,
                theme == AppTheme.Dark,
                Path.Combine(WheelLookDirectory, $"{name}-scrolled-wallpaper.png"));
            scroller.ScrollToTop();
            await PumpAsync(80);
        }

        if (unfoldFrames is { Length: > 0 })
            await CaptureLookUnfoldAsync(panel, name, theme, unfoldFrames);
        panel.Close();
        Console.WriteLine($"look.{name}=PASS");
    }

    private static async Task CaptureLookUnfoldAsync(
        QuickPanelWindow panel,
        string name,
        AppTheme theme,
        int[] frames)
    {
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = panel.GetType();
        type.GetMethod("ClearWheelUnfold", Flags)!.Invoke(panel, null);
        type.GetMethod("PrepareEntranceVisuals", Flags)!.Invoke(panel, null);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        type.GetMethod("StartEntranceWheelMotion", Flags)!.Invoke(panel, null);
        foreach (var target in frames)
        {
            var wait = target - clock.Elapsed.TotalMilliseconds;
            if (wait > 0)
                await Task.Delay((int)wait);
            panel.UpdateLayout();
            var shot = Path.Combine(WheelLookDirectory, $"{name}-{target}ms.png");
            CaptureProbeWindow(panel, shot);
            CompositeOverWallpaper(
                shot,
                theme == AppTheme.Dark,
                Path.Combine(WheelLookDirectory, $"{name}-{target}ms-wallpaper.png"));
        }
        await PumpAsync(500);
        panel.UpdateLayout();
        ForceWheelVisible(panel);
        await PumpAsync(120);
        var settled = Path.Combine(WheelLookDirectory, $"{name}-settled.png");
        CaptureProbeWindow(panel, settled);
        CompositeOverWallpaper(
            settled,
            theme == AppTheme.Dark,
            Path.Combine(WheelLookDirectory, $"{name}-settled-wallpaper.png"));
    }

    private static LauncherItem[] CreateLookLaunchers()
    {
        var names = new[]
        {
            "分流浏览器", "命令行工具", "设计稿", "笔记库", "串流客户端",
            "素材管理", "终端面板", "调试控制台", "任务计划", "录屏工具",
            "翻译工具", "剪贴板"
        };
        return names.Select((name, index) => new LauncherItem(
            Guid.NewGuid(),
            name,
            LauncherKind.Exe,
            $@"C:\Probe\look{index}.exe",
            [],
            null,
            index,
            true)).ToArray();
    }
}
