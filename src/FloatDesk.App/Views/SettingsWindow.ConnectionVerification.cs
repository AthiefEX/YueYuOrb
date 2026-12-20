using System.Windows;
using System.Windows.Controls;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _connectionVerificationBusy;
    private async Task VerifyDesktopConnectionAsync()
    {
        if (_connectionVerificationBusy || _repairBusy) return;
        if (_desktopSessionActions?.IsRuntimeAvailable != true)
        { _compatibilityStatus.Text = "分身运行时尚不可用，请先检查所需组件和配置。"; return; }
        var profiles = _settings.Current.DesktopSessions.Environments.Where(profile =>
            DesktopSessionModePolicy.IsEnabled(_settings.Current.DesktopSessions, profile.Backend)).ToArray();
        if (profiles.Length == 0) { _compatibilityStatus.Text = "请先保存并启用一个本地分身或虚拟机环境，再验证实际连接。"; return; }
        var dialog = new Window { Owner = this, Title = "验证分身实际连接", Width = 540, Height = 360,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var body = new DockPanel { Margin = new Thickness(22) };
        var description = Description("选择已保存的分身。验证会真实启动或显示该环境，并执行其已启用的自启应用和自动任务；不会创建额外测试环境。检查环境组件与验证实际连接分别记录。");
        DockPanel.SetDock(description, Dock.Top); body.Children.Add(description);
        var list = new ListBox { ItemsSource = profiles, SelectedIndex = 0, DisplayMemberPath = nameof(EnvironmentProfile.Name),
            Style = (Style)dialog.FindResource("ToolWindowListBoxStyle"), Margin = new Thickness(0, 10, 0, 10) };
        var buttons = ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false), Button("启动并验证", (_, _) => dialog.DialogResult = true));
        DockPanel.SetDock(buttons, Dock.Bottom); body.Children.Add(buttons); body.Children.Add(list);
        dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
        if (dialog.ShowDialog() != true || list.SelectedItem is not EnvironmentProfile selected) return;
        _connectionVerificationBusy = true;
        try
        {
            _compatibilityStatus.Text = "正在验证真实分身启动与连接，请等待…";
            var result = await _desktopSessionActions.StartEnvironmentAsync(selected.Id, CancellationToken.None);
            _compatibilityStatus.Text = result.Success ? "实际连接已返回成功。" + result.Message : "实际连接未通过。" + result.Message;
            if (!result.Success && FunctionFailureCatalog.Find(result.ErrorCode) is { } guidance)
                _compatibilityStatus.Text += FunctionFailureCatalog.Describe(guidance);
        }
        catch (Exception error)
        { _compatibilityStatus.Text = "实际连接验证未完成，请导出诊断包。"; await _diagnosticLogger.WriteExceptionAsync("environment.connection.failed", error, "ConnectionVerification"); }
        finally { _connectionVerificationBusy = false; }
    }
}
