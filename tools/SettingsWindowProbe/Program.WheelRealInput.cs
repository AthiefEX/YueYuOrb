using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;

namespace SettingsWindowProbe;

/// <summary>
/// Drives the panel with the real cursor and the real wheel instead of raising routed events inside the
/// process. The synthetic probe cannot see this bug at all: a WPF window created with
/// <c>AllowsTransparency</c> is a per-pixel-alpha layered window, and Windows hit tests it by the alpha
/// of the composited pixel. Where nothing is painted the pixel is fully transparent, the window is not
/// there as far as the OS is concerned, and the click or the wheel goes to whatever is behind it. So
/// every sample records the rendered alpha, the window the OS reports under the cursor, the WPF element
/// under the cursor, and whether the drawer actually moved or the row actually launched.
/// </summary>
internal static partial class Program
{
    private static string WheelRealInputDirectory =>
        Environment.GetEnvironmentVariable("FLOATDESK_PROBE_OUT") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.CurrentDirectory, "artifacts", "wheel-real-input");

    private const uint MouseEventWheel = 0x0800;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;

    private static async Task RunWheelRealInputProbeAsync()
    {
        Directory.CreateDirectory(WheelRealInputDirectory);
        var report = new StringBuilder();
        report.AppendLine("# Wheel real-input reach");
        report.AppendLine();
        await ProbeRealWheelAsync(report);
        var path = Path.Combine(WheelRealInputDirectory, "wheel-real-input.md");
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"realInput.report={path}");
    }

    private static async Task ProbeRealWheelAsync(StringBuilder report)
    {
        ThemeService.Apply(AppTheme.Dark);
        var launchers = CreateScrollProbeLaunchers();
        var settings = AppSettings.CreateDefault() with
        {
            Launchers = launchers,
            General = new GeneralSettings(false, AppTheme.Dark)
        };
        var launches = new List<string>();
        var captures = new List<string>();
        var panel = new QuickPanelWindow(new ProbeIconProvider());
        panel.LaunchRequested += item => launches.Add(item.Name);
        panel.CaptureRequested += mode => captures.Add(mode.ToString());
        panel.Apply(settings, false, "probe");
        panel.Topmost = true;
        panel.ShowNear(null!, new PixelRect(420, 320, 56, 56));
        await PumpAsync(1000);
        ForceWheelVisible(panel);
        await PumpAsync(300);
        panel.UpdateLayout();

        var handle = new WindowInteropHelper(panel).Handle;
        var scroller = (ScrollViewer)panel.FindName("WheelScroller");
        var band = (FrameworkElement)panel.FindName("WheelInputBand");
        var drawerLeft = Canvas.GetLeft(scroller);
        var drawerTop = Canvas.GetTop(scroller);
        var inset = GetGlowInset();
        var scale = panel.PointToScreen(new Point(1, 0)).X - panel.PointToScreen(new Point(0, 0)).X;
        GetWindowRect(handle, out var rect);
        var origin = panel.PointToScreen(new Point(0, 0));
        report.AppendLine(
            $"GetWindowRect=({rect.Left},{rect.Top})-({rect.Right},{rect.Bottom}) " +
            $"PointToScreen(0,0)=({origin.X:F0},{origin.Y:F0}) " +
            $"Left/Top=({panel.Left:F0},{panel.Top:F0}) Actual={panel.ActualWidth:F0}x{panel.ActualHeight:F0}");
        report.AppendLine(
            $"panel hwnd=0x{handle:X} visible={IsWindowVisible(handle)} dpiScale={scale:F2}, " +
            $"drawer x={drawerLeft:F0} y={drawerTop:F0} w={scroller.Width:F0} h={scroller.Height:F0} " +
            $"scrollable={scroller.ScrollableHeight:F0}, band w={band.Width:F0} h={band.Height:F0}");
        report.AppendLine();

        GetCursorPos(out var original);
        try
        {
            report.AppendLine("## Real wheel notches");
            report.AppendLine();
            report.AppendLine(
                "| sample | alpha | screen pixel | window under cursor | WPF hit | drawer moved |");
            report.AppendLine("|---|---|---|---|---|---|");

            var samples = new List<(string Label, double X, double Y)>();
            foreach (var x in new[] { 2d, 6d, 12d, 20d, 28d, 44d, 56d, 70d, 90d })
                samples.Add(($"left of rows x={x:F0}", x, drawerTop + 197));
            samples.Add(("gap above row 1", 200, drawerTop + 14));
            samples.Add(("gap between row 1 and 2", 200, drawerTop + 52));
            samples.Add(("gap between row 3 and 4", 200, drawerTop + 162));
            samples.Add(("icon disc row 2", 22 + 92 + 25, drawerTop + 55 + 24));
            samples.Add(("icon/pill seam row 2", 22 + 92 + 48, drawerTop + 55 + 24));
            samples.Add(("capsule row 2", 22 + 92 + 50 + 70, drawerTop + 55 + 24));
            samples.Add(("right of capsules", 340, drawerTop + 240));
            samples.Add(("right edge of drawer", 396, drawerTop + 240));
            samples.Add(("below drawer", 200, drawerTop + scroller.Height + 14));

            foreach (var (label, x, y) in samples)
            {
                ResetDrawer(panel, scroller);
                await PumpAsync(120);
                var screen = ScreenPoint(panel, x, y);
                SetCursorPos((int)screen.X, (int)screen.Y);
                await PumpAsync(90);
                var under = WindowFromPoint((int)screen.X, (int)screen.Y);
                var wpfHit = panel.InputHitTest(new Point(x + inset, y + inset));
                var alpha = RenderedAlpha(panel, x + inset, y + inset);
                var pixel = ScreenPixel(panel, x + inset, y + inset);
                SendWheel(-120);
                await PumpAsync(340);
                var moved = scroller.VerticalOffset > 1;
                report.AppendLine(
                    $"| {label} | {alpha} | {pixel} | {DescribeWindow(under, handle)} | " +
                    $"{DescribeHit(wpfHit)} | {(moved ? $"yes ({scroller.VerticalOffset:F0})" : "NO")} |");
            }
            report.AppendLine();

            report.AppendLine("## Real left click on a row");
            report.AppendLine();
            report.AppendLine(
                "| sample | alpha | screen pixel | window under cursor | WPF hit | fired |");
            report.AppendLine("|---|---|---|---|---|---|");
            var row = WheelRowButtons(panel).First();
            var rowTop = drawerTop + Canvas.GetTop(row) - scroller.VerticalOffset;
            // The rows ride an arc, so their painted position is the slot plus the arc transform.
            var rowArc = ((TransformGroup)row.RenderTransform)
                .Children
                .OfType<TranslateTransform>()
                .Last()
                .X;
            foreach (var (label, localX) in new (string, double)[]
                     {
                         ("icon disc centre", 25),
                         ("icon/pill seam", 48),
                         ("capsule centre", 120),
                         ("row right edge", 192)
                     })
            {
                var x = 22 + 92 + rowArc + localX;
                var y = rowTop + 24;
                var screen = ScreenPoint(panel, x, y);
                SetCursorPos((int)screen.X, (int)screen.Y);
                await PumpAsync(90);
                var under = WindowFromPoint((int)screen.X, (int)screen.Y);
                var wpfHit = panel.InputHitTest(new Point(x + inset, y + inset));
                var alpha = RenderedAlpha(panel, x + inset, y + inset);
                var pixel = ScreenPixel(panel, x + inset, y + inset);
                var before = launches.Count + captures.Count;
                MouseEvent(MouseEventLeftDown, 0, 0, 0, 0);
                await PumpAsync(60);
                MouseEvent(MouseEventLeftUp, 0, 0, 0, 0);
                await PumpAsync(320);
                report.AppendLine(
                    $"| {label} | {alpha} | {pixel} | {DescribeWindow(under, handle)} | " +
                    $"{DescribeHit(wpfHit)} | " +
                    $"{(launches.Count + captures.Count > before ? "yes" : "NO")} |");
            }
            report.AppendLine();
            report.AppendLine($"launches={string.Join(",", launches)} captures={string.Join(",", captures)}");
            report.AppendLine();

            // Delivery and handling are two different failures. Raising Click directly on a row tells
            // them apart: if this fires, the buttons are wired and only the OS never delivered a click.
            var launcher = WheelRowButtons(panel)
                .FirstOrDefault(candidate => candidate.Tag is LauncherItem) ?? row;
            var direct = launches.Count + captures.Count;
            launcher.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync(120);
            report.AppendLine(
                $"direct Click on '{launcher.Name}': " +
                $"{(launches.Count + captures.Count > direct ? "fired" : "NO handler")}");
            report.AppendLine();
            if (IsWindowVisible(handle))
            {
                var composited = new[] { 2d, 56d, 200d, 396d }
                    .Count(x => WindowFromPoint(
                        (int)ScreenPoint(panel, x, drawerTop + 197).X,
                        (int)ScreenPoint(panel, x, drawerTop + 197).Y) == handle);
                report.AppendLine(
                    $"samples where the OS reports the panel under the cursor: {composited}/4 " +
                    "(0 means this shell does not composite the probe's window, so native clicks and " +
                    "native hit tests cannot be observed here; the alpha and hit-test columns still are).");
                report.AppendLine();
            }

            report.AppendLine("## Panel pixels that the OS does not see");
            report.AppendLine();
            var (opaque, transparent) = CountBandAlpha(panel, scroller, inset);
            report.AppendLine(
                $"drawer band pixels: hit-testable alpha={opaque}, see-through alpha=0 -> {transparent}");
            report.AppendLine();
        }
        finally
        {
            SetCursorPos((int)original.X, (int)original.Y);
            panel.Close();
        }
    }

    /// <summary>
    /// The alpha that the layered window publishes for a panel-local point. Rendering the same visual
    /// tree into a Pbgra32 bitmap gives exactly the per-pixel alpha the compositor uploads, which is what
    /// the OS uses to decide whether the window is under the cursor at all.
    /// </summary>
    private static int RenderedAlpha(QuickPanelWindow panel, double x, double y)
    {
        var scale = panel.PointToScreen(new Point(1, 0)).X - panel.PointToScreen(new Point(0, 0)).X;
        var width = Math.Max(1, (int)Math.Round(panel.ActualWidth * scale));
        var height = Math.Max(1, (int)Math.Round(panel.ActualHeight * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var px = (int)Math.Round(x * scale);
        var py = (int)Math.Round(y * scale);
        if (px < 0 || py < 0 || px >= width || py >= height)
            return -1;
        var stride = width * 4;
        var buffer = new byte[stride * height];
        bitmap.CopyPixels(buffer, stride, 0);
        return buffer[(py * stride) + (px * 4) + 3];
    }

    private static (int Opaque, int Transparent) CountBandAlpha(
        QuickPanelWindow panel,
        ScrollViewer scroller,
        double inset)
    {
        var left = Canvas.GetLeft(scroller) + inset;
        var top = Canvas.GetTop(scroller) + inset;
        var opaque = 0;
        var transparent = 0;
        var scale = panel.PointToScreen(new Point(1, 0)).X - panel.PointToScreen(new Point(0, 0)).X;
        var width = Math.Max(1, (int)Math.Round(panel.ActualWidth * scale));
        var height = Math.Max(1, (int)Math.Round(panel.ActualHeight * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var stride = width * 4;
        var buffer = new byte[stride * height];
        bitmap.CopyPixels(buffer, stride, 0);
        for (var y = 0; y < (int)scroller.Height; y += 3)
        {
            for (var x = 0; x < (int)scroller.Width; x += 3)
            {
                var px = (int)Math.Round((left + x) * scale);
                var py = (int)Math.Round((top + y) * scale);
                if (px < 0 || py < 0 || px >= width || py >= height)
                    continue;
                if (buffer[(py * stride) + (px * 4) + 3] == 0)
                    transparent++;
                else
                    opaque++;
            }
        }
        return (opaque, transparent);
    }

    /// <summary>The colour the monitor really shows at a panel-local point, which settles whether the
    /// panel is where its own coordinates claim it is.</summary>
    private static string ScreenPixel(QuickPanelWindow panel, double x, double y)
    {
        var origin = panel.PointToScreen(new Point(x, y));
        using var bitmap = new System.Drawing.Bitmap(1, 1);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen((int)origin.X, (int)origin.Y, 0, 0, bitmap.Size);
        var color = bitmap.GetPixel(0, 0);
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private static Point ScreenPoint(QuickPanelWindow panel, double x, double y) =>
        panel.PointToScreen(new Point(x + GetGlowInset(), y + GetGlowInset()));

    private static string DescribeWindow(nint window, nint panel) =>
        window == panel ? "the panel" : DescribeWindowDetail(window, panel);

    private static string DescribeWindowDetail(nint window, nint panel)
    {
        if (window == 0)
            return "desktop (0)";
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        GetWindowThreadProcessId(window, out var process);
        return $"0x{window:X} '{name}' pid={process}" +
               (window == panel ? " (the panel)" : " (not the panel)");
    }

    private static string DescribeHit(object? hit) => hit switch
    {
        null => "null (desktop)",
        Button button => $"Button '{button.Name}'",
        ScrollViewer => "ScrollViewer",
        System.Windows.Controls.Border border => $"Border '{border.Name}'",
        _ => hit.GetType().Name
    };

    private static void SendWheel(int delta) =>
        MouseEvent(MouseEventWheel, 0, 0, delta, 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", EntryPoint = "SetCursorPos")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", EntryPoint = "GetCursorPos")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", EntryPoint = "WindowFromPoint")]
    private static extern nint WindowFromPoint(int x, int y);

    [DllImport("user32.dll", EntryPoint = "mouse_event")]
    private static extern void MouseEvent(uint flags, int dx, int dy, int data, nint extraInfo);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
    private static extern bool IsWindowVisible(nint window);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowRect")]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);
}
