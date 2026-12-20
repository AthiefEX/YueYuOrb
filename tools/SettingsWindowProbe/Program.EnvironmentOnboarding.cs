using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Diagnostics;
using FloatDesk.Infrastructure.Diagnostics;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using CheckBox = System.Windows.Controls.CheckBox;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyEnvironmentOnboardingAsync()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "environment-onboarding-evidence");
        var paths = new AppDataPaths(Path.Combine(output, "isolated-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(paths.Root);
        var facts = new WindowsEnvironmentFacts(true, false, true, true, true, true, true, 0, true, true, true);
        var settings = new MutableProbeSettings(AppSettings.CreateDefault());
        var window = new SettingsWindow(settings, paths, null, new NullCredentialStore(), new NullTranslationProviderFactory(), () => []);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var calls = new List<string>();
        var checks = 0;
        typeof(SettingsWindow).GetProperty("EnvironmentInspector", flags)!.SetValue(window,
            (Func<Task<WindowsEnvironmentFacts>>)(() => { checks++; return Task.FromResult(facts); }));
        typeof(SettingsWindow).GetProperty("EnvironmentRepairExecutor", flags)!.SetValue(window,
            (Func<string, Task<int>>)(action => { calls.Add(action); facts = facts with { WebViewAvailable = true }; return Task.FromResult(0); }));
        try
        {
            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
            {
                ThemeService.Apply(theme);
                var issues = EnvironmentRepairPlan.ForScope(facts with { WebViewAvailable = false }, EnvironmentFeatureScope.General);
                var type = typeof(SettingsWindow).Assembly.GetType("FloatDesk.App.Views.EnvironmentNoticeWindow")!;
                var notice = (Window)Activator.CreateInstance(type, issues, true)!;
                Exception? clickFailure = null;
                notice.Loaded += async (_, _) =>
                {
                    try
                    {
                        await PumpAsync(150);
                        if (!Descendants(notice).OfType<TextBlock>().Any(item => item.Text.Contains("WebView2", StringComparison.Ordinal))) throw new InvalidOperationException("Missing dependency explanation.");
                        CaptureProbeWindow(notice, Path.Combine(output, "environment-notice-" + theme + ".png"));
                        var button = Descendants(notice).OfType<Button>().Single(item => AutomationProperties.GetName(item) == "一键修复");
                        if (!button.IsEnabled) throw new InvalidOperationException("Repair action unexpectedly disabled.");
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception error) { clickFailure = error; notice.Close(); }
                };
                notice.ShowDialog();
                if (clickFailure is not null) throw clickFailure;
                if (type.GetProperty("Choice")!.GetValue(notice)?.ToString() != "Repair") throw new InvalidOperationException("Repair choice was not returned.");
            }
            window.Show(); window.SelectEnvironmentRepairPage(inspect: false);
            await window.RepairRequiredEnvironmentAsync(EnvironmentFeatureScope.Browser);
            if (calls.Count != 1 || calls[0] != "install-webview" || checks < 2) throw new InvalidOperationException("One-click repair did not inspect, execute once and recheck.");
            await PumpAsync(80);
            var manual = Descendants(window).OfType<Button>().Single(item => AutomationProperties.GetName(item) == "重新检查环境");
            var previousChecks = checks;
            manual.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await PumpAsync(80);
            if (checks <= previousChecks || calls.Count != 1) throw new InvalidOperationException("Manual check unexpectedly changed environment.");
            var repairAdmin = Descendants(window).OfType<CheckBox>().Single(item => item.Content?.ToString() == "默认以管理员权限启动（下次生效）");
            var generalAdmin = (CheckBox)window.FindName("RunAsAdministratorGeneralCheckBox");
            repairAdmin.IsChecked = true; repairAdmin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await PumpAsync(80);
            if (!settings.Current.General.RunAsAdministrator || generalAdmin.IsChecked != true) throw new InvalidOperationException("Administrator preferences did not synchronize.");
            generalAdmin.IsChecked = false; generalAdmin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await PumpAsync(80);
            if (settings.Current.General.RunAsAdministrator || repairAdmin.IsChecked != false) throw new InvalidOperationException("General administrator toggle did not synchronize back.");
            var state = new EnvironmentFirstRunState(paths.Root); await state.AcknowledgeAsync(CancellationToken.None);
            if (new EnvironmentFirstRunState(paths.Root).NeedsCheck) throw new InvalidOperationException("First-run acknowledgement was not retained.");
            facts = facts with { WebViewAvailable = false };
            typeof(SettingsWindow).GetProperty("EnvironmentRepairExecutor", flags)!.SetValue(window,
                (Func<string, Task<int>>)(_ => throw new System.ComponentModel.Win32Exception(1223)));
            await window.RepairRequiredEnvironmentAsync(EnvironmentFeatureScope.Browser);
            var status = (TextBlock)typeof(SettingsWindow).GetField("_repairStatus", flags)!.GetValue(window)!;
            if (!status.Text.Contains("取消", StringComparison.Ordinal)) throw new InvalidOperationException("Cancelled elevation was not reported.");
            CaptureProbeWindow(window, Path.Combine(output, "environment-repair-page.png"));
            var confirm = typeof(SettingsWindow).GetProperty("RestartConfirmation", flags)!;
            var executeRestart = typeof(SettingsWindow).GetProperty("RestartExecutor", flags)!;
            var offerRestart = typeof(SettingsWindow).GetMethod("OfferEnvironmentRestartAsync", flags)!;
            var requested = 0;
            executeRestart.SetValue(window, (Action)(() => requested++));
            confirm.SetValue(window, (Func<bool>)(() => false));
            await (Task)offerRestart.Invoke(window, null)!;
            if (requested != 0) throw new InvalidOperationException("Later choice unexpectedly restarted.");
            confirm.SetValue(window, (Func<bool>)(() => true));
            await (Task)offerRestart.Invoke(window, null)!;
            if (requested != 1) throw new InvalidOperationException("Confirmed restart did not use the executor.");
            confirm.SetValue(window, null);
            var capturedRestart = false;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            timer.Tick += (_, _) =>
            {
                var dialog = System.Windows.Application.Current.Windows.OfType<Window>().FirstOrDefault(item => item.Title == "环境准备需要重启");
                if (dialog is null) return;
                timer.Stop();
                CaptureProbeWindow(dialog, Path.Combine(output, "restart-confirmation.png"));
                capturedRestart = true;
                dialog.DialogResult = false;
            };
            timer.Start();
            try { await (Task)offerRestart.Invoke(window, null)!; }
            finally { timer.Stop(); }
            if (!capturedRestart || requested != 1) throw new InvalidOperationException("Restart dialog was not shown safely.");
            Console.WriteLine("environment.realGlassRestartDialog=PASS;laterDoesNotRestart=PASS;explicitConfirmationExecutor=PASS;realRestart=NO");
            Console.WriteLine("environment.noticeDarkLight=PASS;oneClickRepair=PASS;postRepairRecheck=PASS;manualCheckReadOnly=PASS;firstAcknowledgement=PASS;cancelStopsRepair=PASS;administratorSwitchesSync=PASS;realSystemChanged=NO");
        }
        finally { window.Hide(); window.Close(); }
    }
}
