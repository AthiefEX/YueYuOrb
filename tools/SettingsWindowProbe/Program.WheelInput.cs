using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;

namespace SettingsWindowProbe;

/// <summary>
/// Answers two questions with numbers instead of opinions:
/// <list type="number">
/// <item>Which points of the open wheel actually accept a mouse wheel? The panel is a layered window
/// that answers WM_NCHITTEST with HTTRANSPARENT for its empty areas, so a band that looks like part of
/// the wheel can still belong to the desktop. The probe walks the band, records what the input hit test
/// returns there, and then raises a real routed wheel event at each point to see whether the drawer
/// moves.</item>
/// <item>Can the settings page be scrolled? The merged "orb and wheel" page nests scroll hosts, and a
/// page that is taller than the window must still scroll from anywhere inside it.</item>
/// </list>
/// </summary>
internal static partial class Program
{
    private static string WheelInputDirectory =>
        Environment.GetEnvironmentVariable("FLOATDESK_PROBE_OUT") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.CurrentDirectory, "artifacts", "wheel-input-1.4.46");

    private const int WheelNotchDelta = -120;

    private static async Task RunWheelInputProbeAsync()
    {
        Directory.CreateDirectory(WheelInputDirectory);
        var report = new StringBuilder();
        report.AppendLine("# Wheel band input reach");
        report.AppendLine();
        await ProbeWheelBandAsync(report);
        await ProbeSettingsScrollAsync(report);
        var path = Path.Combine(WheelInputDirectory, "wheel-input.md");
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"input.report={path}");
    }

    /// <summary>
    /// Walks a horizontal line across the open drawer and raises one wheel notch at every sample.
    /// A sample that scrolls means the user can scroll the wheel there; a sample that does not is a
    /// dead spot that reads as a bug, because it still looks like part of the wheel.
    /// </summary>
    private static async Task ProbeWheelBandAsync(StringBuilder report)
    {
        ThemeService.Apply(AppTheme.Dark);
        var launchers = CreateScrollProbeLaunchers();
        var settings = AppSettings.CreateDefault() with { Launchers = launchers };
        var panel = new QuickPanelWindow(new ProbeIconProvider());
        panel.Apply(settings, false, "probe");
        panel.ShowNear(null!, new PixelRect(420, 320, 56, 56));
        await PumpAsync(900);
        ForceWheelVisible(panel);
        await PumpAsync(200);
        panel.UpdateLayout();

        var scroller = (ScrollViewer)panel.FindName("WheelScroller");
        var band = (FrameworkElement)panel.FindName("WheelInputBand");
        var left = Canvas.GetLeft(scroller);
        var top = Canvas.GetTop(scroller);
        var inset = GetGlowInset();
        var middleY = top + (scroller.Height / 2);
        report.AppendLine("## Wheel panel");
        report.AppendLine();
        report.AppendLine(
            $"drawer: x={left:F0}, y={top:F0}, w={scroller.Width:F0}, h={scroller.Height:F0}, " +
            $"scrollable={scroller.ScrollableHeight:F0}");
        report.AppendLine();

        // Absolute samples across the whole band: the panel's edge, the sphere's centre and rim, the
        // strip between the ball and the icons, the rows and the glass past the capsules.
        double[] samples = [2, 12, 28, 44, 56, 70, 90, 120, 160, 220, 280, 340, 400];
        await SweepBandAsync(panel, scroller, band, samples, middleY, inset, enabled: false, report);
        await SweepBandAsync(panel, scroller, band, samples, middleY, inset, enabled: true, report);

        // One sample just under the drawer's top edge and one on a row's capsule, so the sweep above
        // is not read as the only thing that was checked.
        foreach (var offsetY in new[] { 6d, 24d })
        {
            ResetDrawer(panel, scroller);
            var scrolled = await RaiseWheelAsync(
                panel,
                new Point(left + 200 + inset, top + offsetY + inset));
            report.AppendLine($"| y-offset {offsetY:F0} from drawer top | " +
                              $"{(scrolled ? "scrolls" : "NO")} |");
        }
        report.AppendLine();
        report.AppendLine("rows (canvas slot, arc, fold, tilt):");
        report.AppendLine();
        report.AppendLine("| row | left | top | arc x | fold x | fold y | tilt |");
        report.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var row in WheelRowButtons(panel).Take(10))
        {
            var motion = (System.Windows.Media.TransformGroup)row.RenderTransform;
            var rotate = (System.Windows.Media.RotateTransform)motion.Children[0];
            var fold = (System.Windows.Media.TranslateTransform)motion.Children[1];
            var arc = (System.Windows.Media.TranslateTransform)motion.Children[2];
            report.AppendLine(
                $"| {row.Name} | {Canvas.GetLeft(row):F1} | {Canvas.GetTop(row):F1} | " +
                $"{arc.X:F1} | {fold.X:F1} | {fold.Y:F1} | {rotate.Angle:F1} |");
        }
        report.AppendLine();
        ResetDrawer(panel, scroller);
        panel.UpdateLayout();
        // The rendered pixels, not the layout values: a cached row plus its render transform can still
        // land somewhere else than the slot says, and the screenshots are what the user judges.
        report.AppendLine("rendered icon columns (drawer at offset 0):");
        report.AppendLine();
        var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)panel.ActualWidth,
            (int)panel.ActualHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        shot.Render(panel);
        var stride = shot.PixelWidth * 4;
        var pixels = new byte[stride * shot.PixelHeight];
        shot.CopyPixels(pixels, stride, 0);
        bool Coloured(int x, int y)
        {
            var index = (y * stride) + (x * 4);
            var blue = pixels[index];
            var green = pixels[index + 1];
            var red = pixels[index + 2];
            var max = Math.Max(red, Math.Max(green, blue));
            var min = Math.Min(red, Math.Min(green, blue));
            return max - min > 45 && max > 95;
        }
        report.AppendLine("| row | top | first coloured x | last coloured x |");
        report.AppendLine("|---|---|---|---|");
        foreach (var row in WheelRowButtons(panel).Take(8))
        {
            var rowTop = Canvas.GetTop(row) - scroller.VerticalOffset + Canvas.GetTop(scroller) + inset;
            var from = (int)Math.Max(0, Canvas.GetLeft(scroller) + inset - 10);
            var to = (int)Math.Min(shot.PixelWidth, Canvas.GetLeft(scroller) + inset + 390);
            var first = -1;
            var last = -1;
            for (var x = from; x < to; x++)
            {
                var coloured = false;
                for (var y = (int)Math.Max(0, rowTop + 4); y < Math.Min(shot.PixelHeight, rowTop + 44); y++)
                {
                    if (!Coloured(x, y))
                        continue;
                    coloured = true;
                    break;
                }
                if (!coloured)
                    continue;
                if (first < 0)
                    first = x;
                last = x;
            }
            report.AppendLine($"| {row.Name} | {rowTop:F0} | {first} | {last} |");
        }
        report.AppendLine();
        panel.Close();
    }

    private static IEnumerable<Button> WheelRowButtons(QuickPanelWindow panel)
    {
        var canvas = (Canvas)panel.FindName("WheelCanvas");
        return canvas.Children.OfType<Button>().Where(button => button.Visibility == Visibility.Visible);
    }

    private static async Task SweepBandAsync(
        QuickPanelWindow panel,
        ScrollViewer scroller,
        FrameworkElement band,
        double[] samples,
        double middleY,
        double inset,
        bool enabled,
        StringBuilder report)
    {
        // Collapsing the band reproduces the 1.4.45 surface exactly: the drawer rect only, no strip.
        band.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        panel.UpdateLayout();
        report.AppendLine(enabled
            ? "with the input band:"
            : "without the input band (1.4.45):");
        report.AppendLine();
        report.AppendLine("| x (dip) | hit element | wheel scrolled |");
        report.AppendLine("|---|---|---|");
        var dead = new List<double>();
        foreach (var x in samples)
        {
            ResetDrawer(panel, scroller);
            var point = new Point(x + inset, middleY + inset);
            var hit = panel.InputHitTest(point);
            var scrolled = await RaiseWheelAsync(panel, point);
            if (!scrolled)
                dead.Add(x);
            report.AppendLine($"| {x} | {Describe(hit)} | {(scrolled ? "yes" : "NO")} |");
        }
        report.AppendLine();
        report.AppendLine(
            dead.Count == 0
                ? "deadSamples=0"
                : $"deadSamples={dead.Count} at x={string.Join(",", dead.Select(value => value.ToString("F0")))}");
        report.AppendLine();
        band.Visibility = Visibility.Visible;
    }

    private static double GetGlowInset() =>
        (double)typeof(QuickPanelWindow)
            .GetField(
                "GlowInset",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null)!;

    private static void ResetDrawer(QuickPanelWindow panel, ScrollViewer scroller)
    {
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        panel.GetType().GetMethod("ResetSmoothWheelScroll", Flags)!.Invoke(panel, null);
        scroller.ScrollToVerticalOffset(0);
        panel.UpdateLayout();
    }

    /// <summary>
    /// Raises a routed wheel event at a window point the way the input system does: the preview
    /// (tunnelling) route first, then the bubbling route with the same arguments. Only raising the
    /// bubbling event would skip every <c>PreviewMouseWheel</c> handler and measure the wrong thing.
    /// Returns whether the drawer ended up scrolled.
    /// </summary>
    private static async Task<bool> RaiseWheelAsync(QuickPanelWindow panel, Point windowPoint)
    {
        var target = panel.InputHitTest(windowPoint) as UIElement ?? panel;
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, WheelNotchDelta)
        {
            RoutedEvent = UIElement.PreviewMouseWheelEvent
        };
        target.RaiseEvent(args);
        args.RoutedEvent = UIElement.MouseWheelEvent;
        target.RaiseEvent(args);
        await PumpAsync(320);
        var scroller = (ScrollViewer)panel.FindName("WheelScroller");
        return scroller.VerticalOffset > 1;
    }

    /// <summary>Preview route, then bubbling route, with one set of arguments — as the input system does.</summary>
    private static void RaiseWheelAt(UIElement target)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, WheelNotchDelta)
        {
            RoutedEvent = UIElement.PreviewMouseWheelEvent
        };
        target.RaiseEvent(args);
        args.RoutedEvent = UIElement.MouseWheelEvent;
        target.RaiseEvent(args);
    }

    private static string Describe(object? hit) =>        hit switch
        {
            null => "null (desktop)",
            Button button => $"Button '{button.Name}'",
            ScrollViewer => "ScrollViewer",
            _ => hit.GetType().Name
        };

    /// <summary>
    /// Opens the merged orb page and tries to scroll it from the places a user would point at: the
    /// card body, a slider, a toggle and the page background.
    /// </summary>
    private static async Task ProbeSettingsScrollAsync(StringBuilder report)
    {
        ThemeService.Apply(AppTheme.Dark);
        var settings = AppSettings.CreateDefault() with
        {
            General = new GeneralSettings(false, AppTheme.Dark)
        };
        var window = new SettingsWindow(
            new FixedSettingsCoordinator(settings),
            new AppDataPaths(),
            currentAppPath: null,
            new NullCredentialStore(),
            new NullTranslationProviderFactory(),
            () => []);
        window.Show();
        await PumpAsync(500);

        var tabs = (TabControl?)typeof(SettingsWindow)
            .GetField(
                "SettingsTabControl",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(window)
            ?? throw new InvalidOperationException("The settings window has no tab host.");
        var merged = tabs.Items.OfType<TabItem>().First(candidate =>
            System.Windows.Automation.AutomationProperties.GetName(candidate) == "悬浮球与轮盘");
        tabs.SelectedItem = merged;
        await PumpAsync(500);
        var categories = Descendants(window)
            .OfType<TabControl>()
            .First(candidate => !ReferenceEquals(candidate, tabs));
        categories.SelectedItem = categories.Items.OfType<TabItem>().First(candidate =>
            candidate.Header?.ToString()?.Contains("悬浮球", StringComparison.Ordinal) == true);
        await PumpAsync(500);
        window.UpdateLayout();

        report.AppendLine("## Settings page scrolling");
        report.AppendLine();
        var scrollers = Descendants(window).OfType<ScrollViewer>().ToArray();
        report.AppendLine($"scrollHosts={scrollers.Length}");
        foreach (var host in scrollers)
            report.AppendLine(
                $"  host extent={host.ExtentHeight:F0} viewport={host.ViewportHeight:F0} " +
                $"scrollable={host.ScrollableHeight:F0}");

        var scrollable = scrollers
            .Where(host => host.ScrollableHeight > 1)
            .OrderByDescending(host => host.ScrollableHeight)
            .ToArray();
        if (scrollable.Length == 0)
        {
            report.AppendLine("page is not scrollable at this window height");
            window.Close();
            return;
        }

        var page = scrollable[0];
        report.AppendLine();
        report.AppendLine($"page: scrollable={page.ScrollableHeight:F0}");
        report.AppendLine();
        report.AppendLine("| point | hit element | offset before | offset after | scrolled |");
        report.AppendLine("|---|---|---|---|---|");

        var origin = page.PointToScreen(new Point(0, 0));
        var samples = new (string Label, Point Point)[]
        {
            ("card body", new Point(420, origin.Y + 150 - window.Top)),
            ("page background", new Point(window.ActualWidth - 60, origin.Y + 200 - window.Top))
        };
        foreach (var (label, point) in samples)
        {
            page.ScrollToVerticalOffset(0);
            await PumpAsync(180);
            var before = page.VerticalOffset;
            var hit = window.InputHitTest(point) as UIElement ?? (UIElement)window;
            RaiseWheelAt(hit);
            await PumpAsync(320);
            window.UpdateLayout();
            report.AppendLine(
                $"| {label} @ {point.X:F0},{point.Y:F0} | {Describe(hit)} | {before:F0} | " +
                $"{page.VerticalOffset:F0} | {(page.VerticalOffset > before + 1 ? "yes" : "NO")} |");
        }
        report.AppendLine();
        window.Close();
    }
}
