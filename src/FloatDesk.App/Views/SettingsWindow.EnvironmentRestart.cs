using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    internal Func<bool>? RestartConfirmation { get; set; }
    internal Action? RestartExecutor { get; set; }
    private bool _restartNoticeOpen;

    private async Task OfferEnvironmentRestartAsync()
    {
        if (_restartNoticeOpen || (!IsVisible && RestartConfirmation is null)) return;
        _restartNoticeOpen = true;
        try
        {
            await _diagnosticLogger.WriteAsync("environment.restart.required");
            var accepted = RestartConfirmation?.Invoke() ?? ConfirmEnvironmentRestart();
            await _diagnosticLogger.WriteAsync("environment.restart.choice", new Dictionary<string, object?> { ["accepted"] = accepted });
            if (!accepted) return;
            if (RestartExecutor is not null) RestartExecutor();
            else { using var process = Process.Start(EnvironmentRestart.CreateCommand()) ?? throw new InvalidOperationException("RestartCommandUnavailable"); }
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { ShowPreparationStatus("已取消重启授权。环境仍需重启，请保存工作后自行重启。"); }
        catch (Exception error)
        {
            ShowPreparationStatus("重启请求未完成。请保存工作后自行重启，或导出诊断日志。");
            await _diagnosticLogger.WriteExceptionAsync("environment.restart.failed", error, "RequestRestart");
        }
        finally { _restartNoticeOpen = false; }
    }

    private bool ConfirmEnvironmentRestart()
    {
        var dialog = new Window { Owner = this, Title = "环境准备需要重启", Width = 510,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        dialog.SetResourceReference(FontFamilyProperty, "SettingsBodyFont");
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 22) };
        body.Children.Add(new TextBlock { Text = "Windows 需要重启才能使本次环境更改生效。", FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = "请先保存工作和设置，并正常关闭正在运行的虚拟机。选择稍后不会自动重启；重启后请回到安装页继续。\n\n正常重启不应出现带停止代码的蓝屏。若发生，请记录停止代码并先排查系统或驱动，不要反复安装。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 16) });
        var later = Button("稍后", (_, _) => dialog.DialogResult = false);
        var restart = Button("已保存工作，立即重启", (_, _) => dialog.DialogResult = true);
        restart.SetResourceReference(StyleProperty, "PrimaryActionButtonStyle");
        body.Children.Add(ButtonRow(later, restart));
        dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
        return dialog.ShowDialog() == true;
    }
}
