using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Launcher;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;

namespace SettingsWindowProbe;

/// <summary>
/// Measures the wheel opening animation frame by frame. The panel animates inside a transparent
/// layered window, so a stopwatch around the entry call proves nothing: what matters is the gap
/// between composition frames while the fan unfolds. Each cycle records the intervals reported by
/// <see cref="CompositionTarget.Rendering"/>, which is the same clock WPF uses to tick animations.
/// </summary>
internal static partial class Program
{
    private const int MotionCycles = 6;
    private const int MotionSampleMs = 820;

    private static async Task RunWheelMotionProbeAsync()
    {
        var clipMode = Environment.GetEnvironmentVariable("FLOATDESK_PROBE_CLIP") ?? "fan";
        var launchers = CreateProbeLaunchers();
        var icons = new ProbeIconProvider();
        var settings = AppSettings.CreateDefault() with { Launchers = launchers };
        ThemeService.Apply(AppTheme.Dark);
        Console.WriteLine($"motion.renderTier={RenderCapability.Tier >> 16}");
        Console.WriteLine($"motion.clip={clipMode}");

        var samples = new List<FrameSample>();
        var panel = new QuickPanelWindow(icons);
        panel.Apply(settings, false, "probe");
        panel.ShowNear(null!, new PixelRect(420, 320, 56, 56));
        await PumpAsync(1400);
        ApplyClipMode(panel, clipMode);

        for (var cycle = 0; cycle < MotionCycles; cycle++)
        {
            samples.Add(await RecordOpeningAsync(panel, clipMode));
            await PumpAsync(120);
        }
        panel.Close();

        var rows = samples.Where(sample => sample.Gaps.Count > 0).ToArray();
        var allGaps = rows.SelectMany(sample => sample.Gaps).OrderBy(gap => gap).ToArray();
        if (allGaps.Length == 0)
        {
            Console.WriteLine("motion.gaps=NONE");
            return;
        }

        var worst = rows.OrderByDescending(sample => sample.MaxGap).First();
        Console.WriteLine($"motion.wheelRows={worst.Rows}");
        Console.WriteLine($"motion.frames={allGaps.Length} cycles={rows.Length}");
        Console.WriteLine($"motion.medianMs={Percentile(allGaps, 0.5):F1}");
        Console.WriteLine($"motion.p95Ms={Percentile(allGaps, 0.95):F1}");
        Console.WriteLine($"motion.maxMs={allGaps[^1]:F1}");
        Console.WriteLine($"motion.droppedFrames={allGaps.Count(gap => gap > 24)}");
        Console.WriteLine($"motion.jankyCycles={rows.Count(sample => sample.Dropped > 2)}");
        Console.WriteLine($"motion.signature={Signature(allGaps)}");
        Console.WriteLine($"motion.avgCpuMs={rows.Average(sample => sample.CpuMs):F0}");
        Console.WriteLine($"motion.avgLayouts={rows.Average(sample => sample.Layouts):F1}");
        Console.WriteLine($"motion.worstFrameOffsetMs={rows.Average(sample => sample.WorstOffset):F0}");

        var report = new StringBuilder();
        report.AppendLine("# Wheel opening frame intervals (ms)");
        report.AppendLine();
        report.AppendLine("| cycle | frames | median | p95 | max | >24ms | worst at | cpu ms | layouts |");
        report.AppendLine("|---|---|---|---|---|---|---|---|---|");
        for (var index = 0; index < rows.Length; index++)
        {
            var sample = rows[index];
            report.AppendLine(
                $"| {index + 1} | {sample.Gaps.Count} | {Percentile(sample.Gaps, 0.5):F1} | " +
                $"{Percentile(sample.Gaps, 0.95):F1} | {sample.MaxGap:F1} | {sample.Dropped} | " +
                $"{sample.WorstOffset:F0}ms | {sample.CpuMs:F0} | {sample.Layouts} |");
        }
        var path = Path.Combine(WheelEvidenceDirectory, "wheel-motion-frames.md");
        Directory.CreateDirectory(WheelEvidenceDirectory);
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"motion.report={path}");
    }

    private sealed record FrameSample(int Rows, List<double> Gaps, List<double> Offsets, double CpuMs, int Layouts)
    {
        public double MaxGap => Gaps.Count == 0 ? 0 : Gaps.Max();
        public int Dropped => Gaps.Count(gap => gap > 24);
        public double WorstOffset
        {
            get
            {
                if (Gaps.Count == 0) return 0;
                var index = Gaps.IndexOf(MaxGap);
                return index >= 0 && index < Offsets.Count ? Offsets[index] : 0;
            }
        }
    }

    /// <summary>
    /// Replays the opening sequence on an already-visible panel instead of showing and hiding the
    /// window each cycle. Showing a layered window costs a topology change and a first-frame
    /// rasterisation that has nothing to do with the fan, and it swamped the measurement.
    /// </summary>
    private static async Task<FrameSample> RecordOpeningAsync(QuickPanelWindow panel, string clipMode)
    {
        var gaps = new List<double>();
        var offsets = new List<double>();
        var clock = new Stopwatch();
        var last = 0d;
        var rows = 0;
        var layouts = 0;
        var started = 0d;
        void OnFrame(object? sender, EventArgs args)
        {
            if (last > 0)
            {
                gaps.Add(clock.Elapsed.TotalMilliseconds - last);
                offsets.Add(last - started);
            }
            last = clock.Elapsed.TotalMilliseconds;
        }
        void OnLayout(object? sender, EventArgs args) => layouts++;

        clock.Start();
        CompositionTarget.Rendering += OnFrame;
        gaps.Clear();
        last = 0;
        var before = clock.Elapsed.TotalMilliseconds;
        started = before;
        var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
        panel.LayoutUpdated += OnLayout;
        InvokeMotion(panel);
        ApplyClipMode(panel, clipMode);
        while (clock.Elapsed.TotalMilliseconds - before < MotionSampleMs)
            await PumpAsync(16);
        CompositionTarget.Rendering -= OnFrame;
        panel.LayoutUpdated -= OnLayout;
        var cpuUsed = (System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds;
        clock.Stop();
        if (panel.FindName("WheelCanvas") is System.Windows.Controls.Canvas canvas)
            rows = canvas.Children.OfType<System.Windows.Controls.Button>().Count(button => button.Visibility == Visibility.Visible);
        // The frame that straddles the invoke call is the sample start, not a stall.
        if (gaps.Count > 0)
        {
            gaps.RemoveAt(0);
            offsets.RemoveAt(0);
        }
        return new FrameSample(rows, gaps, offsets, cpuUsed, layouts);
    }

    private static void InvokeMotion(QuickPanelWindow panel)
    {
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = panel.GetType();
        type.GetMethod("PrepareEntranceVisuals", Flags)!.Invoke(panel, null);
        type.GetMethod("StartEntranceWheelMotion", Flags)!.Invoke(panel, null);
    }

    /// <summary>
    /// Swaps the drawer clip so the probe can tell a cheap clip apart from an expensive one. The fan
    /// silhouette is an intersect of two geometries; a rounded rectangle keeps the same silhouette
    /// because the rounded corner and the fan edge coincide at this size.
    /// </summary>
    private static void ApplyClipMode(QuickPanelWindow panel, string mode)
    {
        if (panel.FindName("WheelScroller") is not System.Windows.Controls.ScrollViewer scroller)
            return;
        scroller.Clip = mode switch
        {
            "none" => null,
            "rect" => new RectangleGeometry(new Rect(0, 0, 380, 420)),
            "rounded" => new RectangleGeometry(new Rect(0, 0, 380, 420), 18, 18),
            _ => scroller.Clip
        };
        // The drawer fade used to be a viewport-wide opacity mask. Masking the whole scrolling
        // subtree forces an intermediate surface that is rebuilt on every offset change, so the
        // probe can drop it to price that choice separately from the layout work.
        if (string.Equals(
                Environment.GetEnvironmentVariable("FLOATDESK_PROBE_MASK"),
                "off",
                StringComparison.OrdinalIgnoreCase))
        {
            scroller.OpacityMask = null;
        }
    }

    private static double Percentile(IReadOnlyList<double> sorted, double fraction)
    {
        if (sorted.Count == 0)
            return 0;
        var index = (int)Math.Round((sorted.Count - 1) * fraction);
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    private static string Signature(IReadOnlyList<double> gaps)
    {
        var bucket = new int[6];
        foreach (var gap in gaps)
        {
            var slot = gap switch
            {
                < 12 => 0,
                < 18 => 1,
                < 24 => 2,
                < 40 => 3,
                < 80 => 4,
                _ => 5
            };
            bucket[slot]++;
        }
        return string.Join("/", bucket);
    }
}
