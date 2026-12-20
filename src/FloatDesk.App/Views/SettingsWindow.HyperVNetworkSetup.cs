using System.Windows;
using System.Windows.Controls;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _vmNetworkSetupRunning;
    internal Func<Guid?, CancellationToken, Task<HyperVNetworkSetupResult>>? NetworkPreparer { get; set; }

    private async Task PrepareHyperVNetworkAsync()
    {
        if (_vmNetworkSetupRunning) return;
        if (_hyperVFeatureOperationRunning) { _vmSwitchStatus.Text = "Hyper-V 组件正在变更，请等待完成后再准备网络。"; return; }
        _vmNetworkSetupRunning = true; _vmSwitchReading = true; ++_vmSwitchReadVersion;
        _vmNetworkActions.IsEnabled = false; _vmSwitch.IsEnabled = false;
        _vmSwitchStatus.Text = "正在自动检查和准备网络；如 Windows 请求管理员授权，请确认。创建期间请勿退出软件。";
        try
        {
            var result = await PrepareNetworkAsync(null);
            if (result.Code == "AdapterChoiceRequired" && result.Candidates is { Count: > 1 } candidates)
            {
                var id = ChooseNetworkAdapter(candidates);
                result = id.HasValue ? await PrepareNetworkAsync(id.Value) : new("Cancelled");
            }
            if (result.Success && result.Switch is { } target)
            {
                var values = _vmSwitch.Items.OfType<HyperVSwitch>().Where(item => item.Name != target.Name).Append(target).ToArray();
                _vmSwitch.ItemsSource = values; _vmSwitch.SelectedItem = target;
                if (_vmSelectedSwitch is not null) { _vmSelectedSwitch.ItemsSource = values; _vmSelectedSwitch.SelectedItem = target; }
            }
            else if (result.Code == "SwitchChoiceRequired" && result.Switches is { } switches)
            {
                _vmSwitch.ItemsSource = switches; _vmSwitch.SelectedItem = null;
                if (_vmSelectedSwitch is not null) { _vmSelectedSwitch.ItemsSource = switches; _vmSelectedSwitch.SelectedItem = null; }
            }
            _vmSwitchStatus.Text = result.Description;
            await _diagnosticLogger.WriteAsync("hyperv.network.prepare.finished", new Dictionary<string, object?>
                { ["errorCode"] = result.Code, ["errorType"] = result.ErrorType, ["hresult"] = result.HResult, ["success"] = result.Success, ["rollbackFailed"] = result.RollbackFailed });
        }
        catch (Exception error)
        {
            _vmSwitchStatus.Text = "网络准备未完成，请检查 Hyper-V 环境、管理员授权和物理网卡，或导出诊断日志。";
            await _diagnosticLogger.WriteExceptionAsync("hyperv.network.prepare.failed", error, "PrepareHyperVNetwork");
        }
        finally
        {
            _vmNetworkSetupRunning = false; _vmSwitchReading = false;
            _vmNetworkActions.IsEnabled = true; _vmSwitch.IsEnabled = true; _vmSwitchRefresh.IsEnabled = true;
        }
    }

    private Task<HyperVNetworkSetupResult> PrepareNetworkAsync(Guid? id) => NetworkPreparer?.Invoke(id, CancellationToken.None)
        ?? HyperVNetworkSetupElevation.PrepareAsync(id, CancellationToken.None);

    private Guid? ChooseNetworkAdapter(IReadOnlyList<HyperVNetworkAdapterOption> candidates)
    {
        var dialog = new Window { Owner = this, Title = "选择共享网卡", Width = 540, Height = 290,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(Description("检测到多个活动物理网卡，无法唯一判断联网网卡。请选择要共享的网络；创建可能短暂影响该网卡的连接。"));
        var combo = new ComboBox { ItemsSource = candidates, DisplayMemberPath = nameof(HyperVNetworkAdapterOption.Name), Margin = new Thickness(0, 16, 0, 16) };
        combo.SetResourceReference(StyleProperty, "SettingsComboBoxStyle"); panel.Children.Add(combo);
        var confirm = Button("创建并使用", (_, _) => dialog.DialogResult = true); confirm.IsEnabled = false;
        combo.SelectionChanged += (_, _) => confirm.IsEnabled = combo.SelectedItem is HyperVNetworkAdapterOption;
        panel.Children.Add(ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false), confirm));
        dialog.Content = panel; GlassWindowFrame.WrapStandardWindow(dialog);
        return dialog.ShowDialog() == true && combo.SelectedItem is HyperVNetworkAdapterOption item ? item.Id : null;
    }
}
