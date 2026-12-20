using System.IO;
using System.Reflection;
using System.Windows;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Windows.DesktopSessions;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBlock = System.Windows.Controls.TextBlock;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;
using Button = System.Windows.Controls.Button;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyHyperVSwitchUiAsync()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "hyperv-switch-evidence");
        Directory.CreateDirectory(output);
        var settings = new MutableProbeSettings(AppSettings.CreateDefault());
        var window = new SettingsWindow(settings, new AppDataPaths(Path.Combine(output, Guid.NewGuid().ToString("N"))), null,
            new NullCredentialStore(), new NullTranslationProviderFactory(), () => []);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var property = typeof(SettingsWindow).GetProperty("SwitchInspector", flags)!;
        typeof(SettingsWindow).GetProperty("InstallationRiskGate", flags)!.SetValue(window, (Func<bool, Task<bool>>)(_ => Task.FromResult(true)));
        typeof(SettingsWindow).GetProperty("RestartConfirmation", flags)!.SetValue(window, (Func<bool>)(() => false));
        typeof(SettingsWindow).GetProperty("HyperVStatusInspector", flags)!.SetValue(window, (Func<Task<HyperVFeatureStatus>>)(() => Task.FromResult(new HyperVFeatureStatus(true, true, true, true, false, null))));
        Task Refresh() => (Task)typeof(SettingsWindow).GetMethod("RefreshVmSwitchesAsync", flags)!.Invoke(window, null)!;
        T Field<T>(string name) => (T)typeof(SettingsWindow).GetField(name, flags)!.GetValue(window)!;
        try
        {
            window.Show(); window.SelectDesktopSessionsPage(); await PumpAsync(150);
            var sections = Descendants(window).OfType<TabControl>().First(control => control.Items.OfType<TabItem>().Any(item => item.Header?.ToString() == "一键安装虚拟机"));
            sections.SelectedItem = sections.Items.OfType<TabItem>().Single(item => item.Header?.ToString() == "一键安装虚拟机");
            window.UpdateLayout();
            foreach (var code in new[] { "ModuleUnavailable", "NoSwitches", "VmmsNotRunning", "QueryFailed" })
            {
                property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => Task.FromResult(new HyperVSwitchInventory(code, []))));
                await Refresh();
                if (Field<ComboBox>("_vmSwitch").SelectedItem is not null || Field<TextBlock>("_vmSwitchStatus").Text != new HyperVSwitchInventory(code, []).Description)
                    throw new InvalidOperationException("Missing switch reason was not displayed locally.");
                if (!Field<TextBlock>("_vmSwitchStatus").IsVisible) throw new InvalidOperationException("Switch reason is hidden from the installation page.");
            }
            var late = new TaskCompletionSource<HyperVSwitchInventory>();
            property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => late.Task));
            var previous = Refresh();
            property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => Task.FromResult(new HyperVSwitchInventory("Ready", [new("Default Switch", "Internal")]))));
            await Refresh(); late.SetResult(new("NoSwitches", [])); await previous;
            if (Field<ComboBox>("_vmSwitch").SelectedItem is not HyperVSwitch { Name: "Default Switch" }) throw new InvalidOperationException("Late result overwrote current switches.");
            var prepareProperty=typeof(SettingsWindow).GetProperty("NetworkPreparer",flags)!;
            var calls=0;
            property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => Task.FromResult(new HyperVSwitchInventory("NoSwitches", []))));
            prepareProperty.SetValue(window,(Func<Guid?,CancellationToken,Task<HyperVNetworkSetupResult>>)((_,_)=>
            {calls++;return Task.FromResult(new HyperVNetworkSetupResult("Created",new("模拟已创建网络","External")));}));
            var create=Descendants(window).OfType<Button>().Single(button=>button.Content?.ToString()=="一键准备环境与网络");
            create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(var index=0;index<50&&calls==0;index++)await PumpAsync(20);
            if(calls!=1||Field<ComboBox>("_vmSwitch").SelectedItem is not HyperVSwitch {Name:"模拟已创建网络"})throw new InvalidOperationException("One-click network preparation did not select its result.");
            var components = 0;
            Field<System.Windows.Controls.TextBox>("_vmCpu").Text = "8";
            typeof(SettingsWindow).GetProperty("HyperVPreparationExecutor", flags)!.SetValue(window, (Func<Task<int>>)(() => { components++; return Task.FromResult(3010); }));
            property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => Task.FromResult(new HyperVSwitchInventory("ModuleUnavailable", []))));
            await (Task)typeof(SettingsWindow).GetMethod("PrepareHyperVInstallationAsync", flags)!.Invoke(window, null)!;
            if (components != 1 || calls != 1 || !Field<TextBlock>("_vmSwitchStatus").Text.Contains("重启", StringComparison.Ordinal))
                throw new InvalidOperationException("Pending restart incorrectly continued to network setup.");
            if (settings.Current.HyperVAutomation.CpuCount != 8) throw new InvalidOperationException("Restart lost the hardware draft.");
            typeof(SettingsWindow).GetProperty("HyperVPreparationExecutor", flags)!.SetValue(window, (Func<Task<int>>)(() => { components++; return Task.FromResult(0); }));
            typeof(SettingsWindow).GetProperty("HyperVStatusInspector", flags)!.SetValue(window, (Func<Task<HyperVFeatureStatus>>)(() => Task.FromResult(new HyperVFeatureStatus(true, true, true, true, false, null))));
            await (Task)typeof(SettingsWindow).GetMethod("PrepareHyperVInstallationAsync", flags)!.Invoke(window, null)!;
            if (components != 2 || calls != 2 || Field<ComboBox>("_vmSwitch").SelectedItem is not HyperVSwitch)
                throw new InvalidOperationException("Missing module did not chain component and network preparation.");
            typeof(SettingsWindow).GetProperty("HyperVPreparationExecutor", flags)!.SetValue(window, (Func<Task<int>>)(() => Task.FromResult(51004)));
            await (Task)typeof(SettingsWindow).GetMethod("PrepareHyperVInstallationAsync", flags)!.Invoke(window, null)!;
            if (calls != 2 || !Field<TextBlock>("_vmSwitchStatus").Text.Contains("51004", StringComparison.Ordinal))
                throw new InvalidOperationException("Failed component installation continued to network setup.");
            var bootRepairs = 0;
            property.SetValue(window, (Func<CancellationToken, Task<HyperVSwitchInventory>>)(_ => Task.FromResult(new HyperVSwitchInventory("Ready", [new("Default Switch", "Internal")]))));
            typeof(SettingsWindow).GetProperty("HyperVStatusInspector", flags)!.SetValue(window, (Func<Task<HyperVFeatureStatus>>)(() => Task.FromResult(new HyperVFeatureStatus(true, false, false, true, false, null))));
            typeof(SettingsWindow).GetProperty("HyperVPreparationExecutor", flags)!.SetValue(window, (Func<Task<int>>)(() => { bootRepairs++; return Task.FromResult(3010); }));
            await (Task)typeof(SettingsWindow).GetMethod("PrepareHyperVInstallationAsync", flags)!.Invoke(window, null)!;
            if (bootRepairs != 1 || calls != 2) throw new InvalidOperationException("Existing switch bypassed the disabled hypervisor boot check.");
            Field<TextBlock>("_vmSwitchStatus").BringIntoView(); window.UpdateLayout(); await PumpAsync(80);
            CaptureProbeWindow(window, Path.Combine(output, "switch-selection.png"));
            Console.WriteLine("hyperv.switchMissingReasons=PASS;noInventedSwitch=PASS;actualSelection=PASS;lateReadIgnored=PASS;singleClickPrepareAndSelect=PASS;systemNetworkChanged=NO");
            Console.WriteLine("hyperv.componentAndNetworkChain=PASS;pendingRestartStopsNetwork=PASS;failedInstallStopsNetwork=PASS;hardwareDraftSaved=PASS;switchCannotBypassBootCheck=PASS;componentInstall=SIMULATED");
        }
        finally { window.Hide(); window.Close(); }
    }
}
