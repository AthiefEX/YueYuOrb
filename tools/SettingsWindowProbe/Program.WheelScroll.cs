using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;

namespace SettingsWindowProbe;

/// <summary>
/// Measures the drawer while the user scrolls it. The complaint being chased is "scrolling the wheel
/// stutters and trails behind the wheel of the mouse", so the probe records two different things:
/// frame intervals during a burst of wheel notches, and how long the drawer needs after the last
/// notch before it comes to rest on its target offset. Frame cost says whether the frames are cheap;
/// the settle time says whether the motion still reads as lag.
/// </summary>
internal static partial class Program
{
    private const int ScrollCycles = 6;
    private static readonly int ScrollNotches = ProbeInt("FLOATDESK_PROBE_NOTCHES", 10);
    private const int ScrollNotchIntervalMs = 32;

    private static async Task RunWheelScrollProbeAsync()
    {
        var clipMode = Environment.GetEnvironmentVariable("FLOATDESK_PROBE_CLIP") ?? "fan";
        var launchers = CreateScrollProbeLaunchers();
        var icons = new ProbeIconProvider();
        var settings = AppSettings.CreateDefault() with { Launchers = launchers };
        ThemeService.Apply(AppTheme.Dark);
        Console.WriteLine($"scroll.renderTier={RenderCapability.Tier >> 16}");
        Console.WriteLine($"scroll.clip={clipMode}");
        Console.WriteLine($"scroll.rows={settings.WheelActions.Count + launchers.Length}");

        var samples = new List<ScrollSample>();
        var panel = new QuickPanelWindow(icons);
        panel.Apply(settings, false, "probe");
        panel.ShowNear(null!, new PixelRect(420, 320, 56, 56));
        await PumpAsync(1200);
        ApplyClipMode(panel, clipMode);

        var scroller = (ScrollViewer)panel.FindName("WheelScroller");
        // Second isolation knob: freeze the per-row arc update so the run prices the ScrollViewer
        // alone. With the guard latched the scroll path skips every Canvas.SetLeft it would do per
        // frame, which is the layout work the probe is trying to attribute.
        if (string.Equals(
                Environment.GetEnvironmentVariable("FLOATDESK_PROBE_ARC"),
                "off",
                StringComparison.OrdinalIgnoreCase))
        {
            typeof(QuickPanelWindow)
                .GetField(
                    "_updatingWheelLayout",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .SetValue(panel, true);
        }
        // Third knob: drop or move the raster cache. A cached row is a separate surface the
        // compositor has to blend every frame, which is not obviously cheaper than re-rasterising a
        // row inside a layered window that WPF draws in software anyway. Caching the whole canvas
        // instead turns a scroll frame into one blit of one surface.
        var cacheMode = Environment.GetEnvironmentVariable("FLOATDESK_PROBE_CACHE");
        if (string.Equals(cacheMode, "off", StringComparison.OrdinalIgnoreCase) &&
            panel.FindName("WheelCanvas") is Canvas wheelCanvas)
        {
            foreach (var button in wheelCanvas.Children.OfType<System.Windows.Controls.Button>())
                button.CacheMode = null;
        }
        else if (string.Equals(cacheMode, "canvas", StringComparison.OrdinalIgnoreCase) &&
                 panel.FindName("WheelCanvas") is Canvas cachedCanvas)
        {
            cachedCanvas.CacheMode = new BitmapCache();
        }
        // Fourth knob: the fan layer carries a scale transform for the opening. Even at scale 1 a
        // render transform can make WPF keep the subtree as its own composited surface, which the
        // drawer then pays for on every scroll frame.
        if (string.Equals(
                Environment.GetEnvironmentVariable("FLOATDESK_PROBE_LAYER"),
                "flat",
                StringComparison.OrdinalIgnoreCase) &&
            panel.FindName("WheelFanLayer") is FrameworkElement fanLayer)
        {
            fanLayer.RenderTransform = null;
        }
        if (string.Equals(
                Environment.GetEnvironmentVariable("FLOATDESK_PROBE_CLIPBOUNDS"),
                "off",
                StringComparison.OrdinalIgnoreCase))
        {
            scroller.ClipToBounds = false;
        }
        Console.WriteLine($"scroll.extent={scroller.ExtentHeight:F0}");
        Console.WriteLine($"scroll.viewport={scroller.ViewportHeight:F0}");
        Console.WriteLine($"scroll.scrollable={scroller.ScrollableHeight:F0}");
        for (var cycle = 0; cycle < ScrollCycles; cycle++)
        {
            samples.Add(await RecordScrollAsync(panel, scroller));
            await PumpAsync(220);
        }
        panel.Close();

        var rows = samples.Where(sample => sample.Gaps.Count > 0).ToArray();
        var allGaps = rows.SelectMany(sample => sample.Gaps).OrderBy(gap => gap).ToArray();
        if (allGaps.Length == 0)
        {
            Console.WriteLine("scroll.gaps=NONE");
            return;
        }

        Console.WriteLine($"scroll.frames={allGaps.Length} cycles={rows.Length}");
        Console.WriteLine($"scroll.medianMs={Percentile(allGaps, 0.5):F1}");
        Console.WriteLine($"scroll.p95Ms={Percentile(allGaps, 0.95):F1}");
        Console.WriteLine($"scroll.maxMs={allGaps[^1]:F1}");
        Console.WriteLine($"scroll.droppedFrames={allGaps.Count(gap => gap > 24)}");
        Console.WriteLine($"scroll.jankyCycles={rows.Count(sample => sample.Dropped > 2)}");
        Console.WriteLine($"scroll.signature={Signature(allGaps)}");
        Console.WriteLine($"scroll.settleMs={rows.Average(sample => sample.SettleMs):F0}");
        Console.WriteLine($"scroll.worstSettleMs={rows.Max(sample => sample.SettleMs):F0}");
        Console.WriteLine($"scroll.avgCpuMs={rows.Average(sample => sample.CpuMs):F0}");
        Console.WriteLine($"scroll.avgLayouts={rows.Average(sample => sample.Layouts):F1}");
        Console.WriteLine($"scroll.travel={rows.Average(sample => sample.Travel):F0}");

        var report = new StringBuilder();
        report.AppendLine("# Wheel drawer scroll frame intervals (ms)");
        report.AppendLine();
        report.AppendLine("| cycle | frames | median | p95 | max | >24ms | travel | settle | cpu ms | layouts |");
        report.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        for (var index = 0; index < rows.Length; index++)
        {
            var sample = rows[index];
            report.AppendLine(
                $"| {index + 1} | {sample.Gaps.Count} | {Percentile(sample.Gaps, 0.5):F1} | " +
                $"{Percentile(sample.Gaps, 0.95):F1} | {sample.MaxGap:F1} | {sample.Dropped} | " +
                $"{sample.Travel:F0} | {sample.SettleMs:F0}ms | {sample.CpuMs:F0} | {sample.Layouts} |");
        }
        Directory.CreateDirectory(WheelEvidenceDirectory);
        var path = Path.Combine(WheelEvidenceDirectory, "wheel-scroll-frames.md");
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"scroll.report={path}");
    }

    private sealed record ScrollSample(
        List<double> Gaps,
        double SettleMs,
        double Travel,
        double CpuMs,
        int Layouts)
    {
        public double MaxGap => Gaps.Count == 0 ? 0 : Gaps.Max();
        public int Dropped => Gaps.Count(gap => gap > 24);
    }

    /// <summary>
    /// Sends <see cref="ScrollNotches"/> notches on a fixed cadence, the way a fast wheel spins, and
    /// then waits for the drawer to settle. Notches go through the same private entry point the
    /// window's own PreviewMouseWheel handler uses, so this measures the shipping path.
    /// </summary>
    private static async Task<ScrollSample> RecordScrollAsync(
        QuickPanelWindow panel,
        ScrollViewer scroller)
    {
        if (string.Equals(
                Environment.GetEnvironmentVariable("FLOATDESK_PROBE_GLIDE"),
                "transform",
                StringComparison.OrdinalIgnoreCase))
        {
            return await RecordTransformGlideAsync(panel);
        }
        var gaps = new List<double>();
        var clock = new Stopwatch();
        var last = 0d;
        var layouts = 0;
        var settleStart = 0d;
        var settleMs = 0d;
        var startOffset = scroller.VerticalOffset;
        var travel = 0d;
        var target = 0d;
        void OnFrame(object? sender, EventArgs args)
        {
            if (last > 0)
                gaps.Add(clock.Elapsed.TotalMilliseconds - last);
            last = clock.Elapsed.TotalMilliseconds;
            var travelled = Math.Abs(scroller.VerticalOffset - startOffset);
            if (travelled > travel)
                travel = travelled;
            if (settleStart > 0 &&
                settleMs <= 0 &&
                Math.Abs(scroller.VerticalOffset - target) <= 1)
            {
                settleMs = clock.Elapsed.TotalMilliseconds - settleStart;
            }
        }
        void OnLayout(object? sender, EventArgs args) => layouts++;

        ResetSmoothScroll(panel, scroller);
        await PumpAsync(90);

        clock.Start();
        CompositionTarget.Rendering += OnFrame;
        panel.LayoutUpdated += OnLayout;
        gaps.Clear();
        last = 0;
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        for (var notch = 0; notch < ScrollNotches; notch++)
        {
            InvokeScroll(panel, -120);
            target = Math.Min(scroller.ScrollableHeight, target + 120);
            await PumpAsync(ScrollNotchIntervalMs);
        }
        settleStart = clock.Elapsed.TotalMilliseconds;
        while (settleMs <= 0 && clock.Elapsed.TotalMilliseconds - settleStart < 700)
            await PumpAsync(16);
        CompositionTarget.Rendering -= OnFrame;
        panel.LayoutUpdated -= OnLayout;
        var cpuUsed = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds;
        clock.Stop();
        if (gaps.Count > 0)
            gaps.RemoveAt(0);
        if (settleMs <= 0)
            settleMs = 700;
        return new ScrollSample(gaps, settleMs, travel, cpuUsed, layouts);
    }

    /// <summary>
    /// Counter-experiment: glide the drawer with a render transform instead of scrolling the
    /// ScrollViewer. Same number of animation frames and the same pixels move, but no arrange pass
    /// runs per frame, so the difference in missed frames is the price of scrolling by layout.
    /// </summary>
    private static async Task<ScrollSample> RecordTransformGlideAsync(QuickPanelWindow panel)
    {
        var canvas = (Canvas)panel.FindName("WheelCanvas");
        var translate = new TranslateTransform();
        canvas.RenderTransform = translate;
        var gaps = new List<double>();
        var offsets = new List<double>();
        var clock = new Stopwatch();
        var last = 0d;
        var layouts = 0;
        void OnFrame(object? sender, EventArgs args)
        {
            if (last > 0)
                gaps.Add(clock.Elapsed.TotalMilliseconds - last);
            last = clock.Elapsed.TotalMilliseconds;
            offsets.Add(-translate.Y);
        }
        void OnLayout(object? sender, EventArgs args) => layouts++;

        panel.LayoutUpdated += OnLayout;
        await PumpAsync(90);
        clock.Start();
        CompositionTarget.Rendering += OnFrame;
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        for (var notch = 0; notch < ScrollNotches; notch++)
        {
            var end = -Math.Min(400, 40 * (notch + 1));
            translate.BeginAnimation(
                TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(
                    translate.Y,
                    end,
                    TimeSpan.FromMilliseconds(120))
                {
                    FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd
                });
            await PumpAsync(ScrollNotchIntervalMs);
        }
        await PumpAsync(200);
        CompositionTarget.Rendering -= OnFrame;
        panel.LayoutUpdated -= OnLayout;
        var cpuUsed = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds;
        clock.Stop();
        if (gaps.Count > 0)
            gaps.RemoveAt(0);
        canvas.RenderTransform = Transform.Identity;
        return new ScrollSample(gaps, 40, offsets.Count > 0 ? offsets.Max() : 0, cpuUsed, layouts);
    }

    private static void InvokeScroll(QuickPanelWindow panel, int delta)    {
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        panel.GetType().GetMethod("BeginSmoothWheelScroll", Flags)!.Invoke(panel, [delta]);
    }

    private static void ResetSmoothScroll(QuickPanelWindow panel, ScrollViewer scroller)
    {
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        panel.GetType().GetMethod("ResetSmoothWheelScroll", Flags)!.Invoke(panel, null);
        scroller.ScrollToVerticalOffset(0);
    }

    private static LauncherItem[] CreateScrollProbeLaunchers()
    {
        var names = new[]
        {
            "分流浏览器", "命令行工具", "设计稿", "笔记库", "串流客户端",
            "素材管理", "终端面板", "调试控制台", "任务计划", "录屏工具"
        };
        var count = ProbeInt("FLOATDESK_PROBE_LAUNCHERS", names.Length);
        return names.Take(Math.Clamp(count, 0, names.Length)).Select((name, index) => new LauncherItem(
            Guid.NewGuid(),
            name,
            LauncherKind.Exe,
            $@"C:\Probe\scroll{index}.exe",
            [],
            null,
            index,
            true)).ToArray();
    }

    private static int ProbeInt(string name, int fallback) =>
        int.TryParse(
            Environment.GetEnvironmentVariable(name),
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value)
            ? value
            : fallback;
}
