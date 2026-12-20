using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private FileLogger _diagnosticLogger = null!;
    private Func<IReadOnlyDictionary<string,object?>>? _supportInfo;
    private TextBlock _diagnosticExportStatus = null!;
    private MenuItem _diagnosticExportItem = null!;
    private bool _exportingDiagnostics;

    private void InitializeDiagnosticSettings(FileLogger? logger,Func<IReadOnlyDictionary<string,object?>>? supportInfo)
    {
        _diagnosticLogger=logger??new FileLogger(_paths.Logs);_supportInfo=supportInfo;
        AboutVersionText.Text="月语悬浮球 "+(typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)??"unknown");
        var about=SettingsTabControl.Items.OfType<TabItem>().Single(tab=>AutomationProperties.GetName(tab)=="关于");
        var panel=new StackPanel();panel.Children.Add(SectionTitle("诊断记录与导出"));
        panel.Children.Add(Description("自动记录启动、窗口、黑夜模式和分身等技术事件；日志自动轮换。遇到问题后导出诊断包，可帮助定位其他电脑上的错误。"));
        panel.Children.Add(Description("仅导出脱敏事件及系统/功能概要。不包含API密钥、密码、聊天/笔记、网页登录状态、截图、原始异常消息、完整路径、证书或虚拟机。"));
        _diagnosticExportItem=MenuAction("导出完整诊断包",OnExportDiagnosticLogs);AutomationProperties.SetName(_diagnosticExportItem,"导出完整诊断包");
        _diagnosticExportStatus=Description("日志保留最近7天并限制大小；导出前会再次过滤旧日志。");panel.Children.Add(_diagnosticExportStatus);
        var card=Card();card.Child=panel;
        if(about.Content is TabControl categories)AddCategory(categories,"诊断日志",card);
        else if(about.Content is ScrollViewer { Content: Panel existing })existing.Children.Add(card);
        else{var previous=(UIElement)about.Content;about.Content=null;var newCategories=CategoryTabs();AddCategory(newCategories,"软件说明",previous);AddCategory(newCategories,"诊断日志",card);about.Content=newCategories;}
    }

    private async void OnExportDiagnosticLogs(object sender,RoutedEventArgs args)
    {
        if(_exportingDiagnostics)return;
        var dialog=new Microsoft.Win32.SaveFileDialog { Filter="月语诊断包|*.zip",FileName="YueYu-diagnostics-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+".zip",OverwritePrompt=true };
        if(dialog.ShowDialog(this)==true)await ExportDiagnosticBundleAsync(dialog.FileName);
    }
    private async Task ExportDiagnosticBundleAsync(string destination)
    {
        if(_exportingDiagnostics)return;_exportingDiagnostics=true;_diagnosticExportItem.IsEnabled=false;
        try
        {
            _diagnosticExportStatus.Text="正在收集脱敏诊断信息…";
            await _diagnosticLogger.WriteAsync("diagnostics.export.begin");
            var info=_supportInfo?.Invoke()??new Dictionary<string,object?> { ["appVersion"]=typeof(SettingsWindow).Assembly.GetName().Version?.ToString(),["osVersion"]=Environment.OSVersion.Version.ToString(),["processArchitecture"]=System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString() };
            await UnifiedDiagnosticExporter.ExportAsync(_paths.Logs,Path.Combine(_paths.Root,"incidents"),destination,info,CancellationToken.None);
            _diagnosticExportStatus.Text="完整诊断包已导出，包含脱敏日志与最近的故障档案（若有）。";await _diagnosticLogger.WriteAsync("diagnostics.export.completed");
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { _diagnosticExportStatus.Text="导出未完成，请选择可写的保存位置后重试。";await _diagnosticLogger.WriteExceptionAsync("diagnostics.export.failed",error,"ExportDiagnostics"); }
        finally { _exportingDiagnostics=false;_diagnosticExportItem.IsEnabled=true; }
    }
}
