using System.Windows;
using System.IO;
using ProgressBar = System.Windows.Controls.ProgressBar;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyCompatibilityUiAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuCompatibilityUi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var logger = new FileLogger(Path.Combine(root, "logs"));
        var settings = new FixedSettingsCoordinator(AppSettings.CreateDefault() with
        {
            DesktopSessions = new DesktopSessionSettings(true, [], [])
            {
                HyperV = new BackendModeSettings(true, null), LocalChild = new BackendModeSettings(false, null)
            }
        });
        var service = new CompatibilityService(root, settings, logger);
        typeof(CompatibilityService).GetProperty("Inspector", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(service, (Func<CancellationToken, Task<CompatibilityReport>>)(_ => Task.FromResult(CompatibilityPolicy.Evaluate(new CompatibilityFacts { IsElevated = false, FeatureEnabled = null }))));
        var window = new SettingsWindow(settings, new AppDataPaths(root), null, new NullCredentialStore(), new NullTranslationProviderFactory(), () => [], compatibilityService: service);
        try
        {
            window.Show(); window.SelectCompatibilityPage();
            var tabs = (System.Windows.Controls.TabControl)typeof(SettingsWindow).GetField("SettingsTabControl",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            var diagnosticsTab = tabs.Items.OfType<TabItem>().Single(item =>
                System.Windows.Automation.AutomationProperties.GetName(item) == "诊断与修复");
            var descriptionTab = tabs.Items.OfType<TabItem>().Single(item =>
                System.Windows.Automation.AutomationProperties.GetName(item) == "关于");
            var diagnosticCategories = (System.Windows.Controls.TabControl)typeof(SettingsWindow).GetField("_diagnosticCategories",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            if (!ReferenceEquals(tabs.SelectedItem, diagnosticsTab) ||
                diagnosticsTab.Content is not DockPanel || diagnosticCategories.Items.Count != 3 ||
                descriptionTab.Content is not ScrollViewer { Content: StackPanel descriptionSections } || descriptionSections.Children.Count < 2)
                throw new InvalidOperationException($"Unified diagnostics navigation incomplete: selected={ReferenceEquals(tabs.SelectedItem, diagnosticsTab)}, diagnosticCategories={diagnosticCategories.Items.Count}, about={((descriptionTab.Content as ScrollViewer)?.Content as StackPanel)?.Children.Count}.");
            window.SelectEnvironmentRepairPage(false);
            if (!ReferenceEquals(tabs.SelectedItem, diagnosticsTab))
                throw new InvalidOperationException("Environment repair no longer opens the unified diagnostics page.");
            var report = await window.CheckCompatibilityAsync();
            if (report?.InstallationBlocked != true || report.Findings.All(f => f.Severity != CompatibilitySeverity.Unknown))
                throw new InvalidOperationException("Unknown state was incorrectly accepted.");
            typeof(CompatibilityService).GetProperty("Inspector", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(service, (Func<CancellationToken, Task<CompatibilityReport>>)(_ => Task.FromResult(
                    CompatibilityPolicy.Evaluate(new CompatibilityFacts
                    {
                        SupportedWindows = true, Edition = "Professional", IsElevated = true, FeatureEnabled = true,
                        ManagementAvailable = true, HypervisorPresent = true, VmmsInstalled = true, VmmsState = "Running",
                        FirmwareVirtualization = true, EventQuerySucceeded = true, DriverQuerySucceeded = true,
                        DeviceProblems = [new("DISPLAY", 10, "probe-device-hash")]
                    }))));
            var warningReport = await window.CheckCompatibilityAsync();
            if (warningReport?.RequiresAcknowledgement != true) throw new InvalidOperationException("Expected device warning missing.");
            var riskMethod = typeof(SettingsWindow).GetMethod("SetAllCompatibilityRisks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var riskStore = (CompatibilityRiskDecisionStore)typeof(SettingsWindow).GetField("_riskDecisions",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            riskMethod.Invoke(window, [CompatibilityRiskDecision.Skipped]);
            if (riskStore.For(warningReport) != CompatibilityRiskDecision.Skipped || riskStore.AllowsInstallation(warningReport))
                throw new InvalidOperationException("Skip incorrectly authorized installation.");
            riskMethod.Invoke(window, [CompatibilityRiskDecision.Confirmed]);
            if (!riskStore.AllowsInstallation(warningReport)) throw new InvalidOperationException("Confirm did not authorize this scan.");
            typeof(CompatibilityService).GetProperty("Inspector", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(service, (Func<CancellationToken, Task<CompatibilityReport>>)(_ => Task.FromResult(
                    CompatibilityPolicy.Evaluate(new CompatibilityFacts { SupportedWindows = true, IsElevated = true,
                        FeatureEnabled = true, ManagementAvailable = true, RecentBugchecks = 1 }))));
            var instanceFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(SettingsWindow).GetProperty("EnvironmentInspector", instanceFlags)!.SetValue(window,
                (Func<Task<WindowsEnvironmentFacts>>)(() => Task.FromResult(new WindowsEnvironmentFacts(
                    true, false, true, true, true, true, true, 0, true, true, true))));
            var mutations = 0;
            typeof(SettingsWindow).GetProperty("EnvironmentRepairExecutor", instanceFlags)!.SetValue(window,
                (Func<string, Task<int>>)(_ => { mutations++; return Task.FromResult(0); }));
            await (Task)typeof(SettingsWindow).GetMethod("RunUnifiedRepairAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, null)!;
            if (mutations != 0) throw new InvalidOperationException("Unified repair modified the host despite recent crash evidence.");
            typeof(CompatibilityService).GetProperty("Inspector", instanceFlags)!.SetValue(service,
                (Func<CancellationToken, Task<CompatibilityReport>>)(_ => Task.FromResult(
                    CompatibilityPolicy.Evaluate(new CompatibilityFacts
                    {
                        SupportedWindows = true, Edition = "Professional", IsElevated = false,
                        FeatureEnabled = true, ManagementAvailable = true,
                        HypervisorPresent = true, VmmsInstalled = true, VmmsState = "Running",
                        FirmwareVirtualization = true, EventQuerySucceeded = true, DriverQuerySucceeded = true
                    }))));
            await (Task)typeof(SettingsWindow).GetMethod("RunUnifiedRepairAsync", instanceFlags)!.Invoke(window, null)!;
            if (mutations == 0) throw new InvalidOperationException("Unified repair did not invoke the independently repairable environment action.");
            var attempted = new List<string>();
            typeof(CompatibilityService).GetProperty("Inspector", instanceFlags)!.SetValue(service,
                (Func<CancellationToken, Task<CompatibilityReport>>)(_ => Task.FromResult(
                    CompatibilityPolicy.Evaluate(new CompatibilityFacts
                    {
                        SupportedWindows = true, Edition = "Professional", IsElevated = true,
                        FeatureEnabled = false, ManagementAvailable = true, HypervisorPresent = true,
                        VmmsInstalled = true, VmmsState = "Running", FirmwareVirtualization = true,
                        EventQuerySucceeded = true, DriverQuerySucceeded = true
                    }))));
            typeof(SettingsWindow).GetProperty("EnvironmentRepairExecutor", instanceFlags)!.SetValue(window,
                (Func<string, Task<int>>)(action => { attempted.Add(action); return Task.FromResult(action == "enable-hyperv" ? 5 : 0); }));
            await (Task)typeof(SettingsWindow).GetMethod("RunUnifiedRepairAsync", instanceFlags)!.Invoke(window, null)!;
            if (attempted.Count(action => action == "enable-hyperv") != 1 || !attempted.Contains("install-webview"))
                throw new InvalidOperationException("Failed Hyper-V repair blocked the unrelated WebView environment repair.");
            var card = new StackPanel { Margin = new Thickness(30) };
            foreach (var value in new[] { 0d, 50d, 100d })
                card.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = value, Height = 10, Width = 300, Margin = new Thickness(0, 10, 0, 10) });
            card.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 300, Height = 10 });
            var progressWindow = new Window { Width = 380, Height = 240, Content = card, ShowInTaskbar = false };
            progressWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
            progressWindow.Show(); progressWindow.UpdateLayout();
            await Task.Delay(120);
            foreach (ProgressBar bar in card.Children)
            {
                bar.ApplyTemplate(); bar.UpdateLayout();
                var indicator = (FrameworkElement)bar.Template.FindName("PART_Indicator", bar);
                if (!bar.IsIndeterminate && Math.Abs(indicator.ActualWidth - 298 * bar.Value / 100) > 2)
                    throw new InvalidOperationException("Progress fill does not match measured value.");
            }
            var directory = Path.Combine(Environment.CurrentDirectory, "artifacts", "compatibility-evidence"); Directory.CreateDirectory(directory);
            var bitmap = new RenderTargetBitmap(380, 240, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(progressWindow);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(directory, "progress-pipe.png"))) encoder.Save(file);
            progressWindow.Close();
            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                ThemeService.Apply(theme);
                var sample = new FloatDesk.Windows.DesktopSessions.HyperVVmDeletionPlan(Guid.NewGuid(), "测试虚拟机（仅视觉预览）", @"D:\月语测试\VM-one",
                    [new(@"D:\月语测试\VM-one\system.vhdx", 8L * 1024 * 1024 * 1024, 1, "Disk")],
                    [new(@"D:\月语测试\VM-one\Windows.iso", "安装镜像，保留"), new(@"E:\共享模板\base.vhdx", "被其他虚拟机引用，保留")], new string('a',64));
                var deletion = (Window)typeof(SettingsWindow).GetMethod("CreateVmDeletionDialog", instanceFlags)!.Invoke(window, [sample, false])!;
                deletion.Show(); deletion.UpdateLayout();
                await Task.Delay(80);
                var previewBitmap = new RenderTargetBitmap((int)deletion.ActualWidth, (int)deletion.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                previewBitmap.Render(deletion);
                var previewEncoder = new PngBitmapEncoder(); previewEncoder.Frames.Add(BitmapFrame.Create(previewBitmap));
                using (var output = File.Create(Path.Combine(directory, "vm-delete-" + theme + ".png"))) previewEncoder.Save(output);
                deletion.Close();
            }
            Console.WriteLine("compatibility.unknownBlocksInstallation=PASS; riskConfirmAndSkip=PASS; progress.real0_50_100AndIndeterminate=PASS; unifiedNavigation=PASS; crashBlocksSystemMutation=PASS; failedActionContinuesIndependentRepair=PASS");
        }
        finally { window.Hide(); }
    }
}
