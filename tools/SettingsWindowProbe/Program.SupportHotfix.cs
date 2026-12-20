using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Brightness;
using FloatDesk.App.Coordination;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Core.Contracts;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.DesktopSessions;
using Application = System.Windows.Application;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;
using Point = System.Windows.Point;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifySupportHotfixAsync()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "support-hotfix-evidence");
        Directory.CreateDirectory(output);
        var paths = new AppDataPaths(Path.Combine(output, "isolated-" + Guid.NewGuid().ToString("N")));
        ThemeService.Apply(AppTheme.Dark);
        using var logger = new FileLogger(paths.Logs);
        var settings = new SettingsWindow(new FixedSettingsCoordinator(AppSettings.CreateDefault()), paths, null, new NullCredentialStore(), new NullTranslationProviderFactory(), () => [], diagnosticLogger: logger);
        var orb = new Window { Width = 40, Height = 40 };
        var panel = new QuickPanelWindow();
        using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
        Console.WriteLine("support.constructed");
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var coordinator = new WindowCoordinator(new() { [ToolWindow.Settings] = () => settings }, orb, panel);
            var changes = 0;
            var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Window.TopmostProperty, typeof(Window));
            EventHandler changed = (_, _) => changes++;
            descriptor.AddValueChanged(settings, changed);
            settings.Left = 30; settings.Top = 30;
            var tabs = (TabControl)typeof(SettingsWindow).GetField("SettingsTabControl", Flags)!.GetValue(settings)!;
            var about = tabs.Items.OfType<TabItem>().Single(item => System.Windows.Automation.AutomationProperties.GetName(item) == "关于");
            tabs.SelectedItem = about;
            if (about.Content is TabControl categories) categories.SelectedIndex = categories.Items.Count - 1;
            coordinator.ShowTool(ToolWindow.Settings);
            await PumpAsync(350);
            CaptureProbeWindow(settings, Path.Combine(output, "about-diagnostics.png"));
            var point = settings.PointToScreen(new Point(settings.ActualWidth / 2, settings.ActualHeight - 100));
            var normal = ReadSupportPixel(point);
            Console.WriteLine("support.settingsShown");
            night.SetDimmingPercent(55); night.SetEnabled(true); await PumpAsync(300);
            Console.WriteLine("support.nightEnabled");
            var dimmed = ReadSupportPixel(point);
            if (dimmed >= normal * .8) throw new InvalidOperationException("Real settings pixels did not dim.");
            for (var index = 0; index < 10; index++)
            {
                settings.Hide(); coordinator.ShowTool(ToolWindow.Settings); await PumpAsync(120);
                AssertSupportBelowMasks(settings);
            }
            if (changes != 0) throw new InvalidOperationException("Showing settings toggled Topmost.");
            descriptor.RemoveValueChanged(settings, changed);
            Console.WriteLine("support.reopened");
            settings.Hide();
            typeof(QuickPanelWindow).GetField("_autoHideOnDeactivate", Flags)!.SetValue(panel, false);
            panel.Apply(AppSettings.CreateDefault(), false, "probe");
            panel.ShowNear(null!, new FloatDesk.Core.Geometry.PixelRect(480, 300, 56, 56));
            await PumpAsync(300); ForceWheelVisible(panel); night.RaiseControls(); await PumpAsync(150);
            AssertSupportBelowMasks(panel);
            Console.WriteLine("support.wheelBelowMask");
            night.SetEnabled(false);
            await logger.WriteExceptionAsync("probe.window.failed", new System.ComponentModel.Win32Exception(5), "ShowSettings");
            await new IncidentArchive(Path.Combine(paths.Root, "incidents")).RecordAsync(
                "SettingsProbeFailure", "window.open", "Unknown", null, CancellationToken.None);
            var zip = Path.Combine(output, "diagnostics.zip");
            await (Task)typeof(SettingsWindow).GetMethod("ExportDiagnosticBundleAsync", Flags)!.Invoke(settings, [zip])!;
            using (var archive = ZipFile.OpenRead(zip))
            {
                if (archive.GetEntry("诊断日志/events.jsonl") is null || archive.GetEntry("故障档案/问题摘要.md") is null)
                    throw new InvalidOperationException("Unified diagnostic export missing events or incident evidence.");
            }
            Console.WriteLine(FormattableString.Invariant($"support.realSettingsPixelBrightness={normal}->{dimmed};topmostFlips={changes};repeatOpen=10;settingsAndWheelBelowMask=PASS;aboutExport=PASS"));
        }
        finally { night.SetEnabled(false); settings.Hide(); settings.Close(); panel.Close(); orb.Close(); }

        var folder = Path.Combine(output, "orphan-" + Guid.NewGuid().ToString("N"));
        var journal = Path.Combine(folder, "journal"); Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "probe.txt"), "owned-probe");
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.ArgumentList.Add("--share-orphan-child"); start.ArgumentList.Add(folder); start.ArgumentList.Add(journal);
        string? alias = null;
        try
        {
            using var child = Process.Start(start)!;
            alias = (await child.StandardOutput.ReadToEndAsync()).Trim();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            if (child.ExitCode != 0 || !File.Exists(Path.Combine(alias, "probe.txt"))) throw new InvalidOperationException("Disposable child did not leave an owned alias.");
            if (HyperVSharedDriveLease.RecoverOrphans(journal) != 1 || Directory.Exists(alias)) throw new InvalidOperationException("Dead child alias was not recovered.");
            if (!File.Exists(Path.Combine(folder, "probe.txt"))) throw new InvalidOperationException("Recovery deleted source content.");
            Console.WriteLine("support.realDeadChildAliasRecovery=PASS;sourcePreserved=PASS");
        }
        finally { HyperVSharedDriveLease.RecoverOrphans(journal); }
    }

    private static void AssertSupportBelowMasks(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var masks = Application.Current.Windows.Cast<Window>().Where(item => item.GetType().Name == "NightDimWindow" && item.IsVisible).ToArray();
        if (masks.Length == 0) throw new InvalidOperationException("Missing night mask.");
        foreach (var mask in masks)
            for (var above = BrowserProbeGetWindow(new WindowInteropHelper(mask).Handle, 3); above != 0; above = BrowserProbeGetWindow(above, 3))
                if (above == handle) throw new InvalidOperationException("Ordinary window escaped night mask.");
    }
    private static int ReadSupportPixel(Point point)
    {
        using var bitmap = new System.Drawing.Bitmap(1, 1);
        using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        graphics.CopyFromScreen((int)point.X, (int)point.Y, 0, 0, new System.Drawing.Size(1, 1));
        var color = bitmap.GetPixel(0, 0); return color.R + color.G + color.B;
    }
}
