using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Windows.Diagnostics;
using Microsoft.Web.WebView2.Core;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private StackPanel _repairItems=null!;
    private TextBlock _repairStatus=null!;
    private bool _repairBusy;
    private Button _repairRefresh=null!;
    private Button _repairAll=null!;
    internal Func<Task<WindowsEnvironmentFacts>>? EnvironmentInspector { get; set; }
    internal Func<string,Task<int>>? EnvironmentRepairExecutor { get; set; }
    private Action? _repairOpenAssistant;
    private Action? _repairOpenBrowser;
    private WindowsEnvironmentFacts? _repairFacts;
    private TabItem _repairTab=null!;
    private bool _suppressRepairRefresh;
    private TextBlock _repairContinuationStatus = null!;

    private void InitializeEnvironmentRepairPage(Action? openAssistant,Action? openBrowser)
    {
        _repairOpenAssistant=openAssistant;_repairOpenBrowser=openBrowser;
        var about=SettingsTabControl.Items.OfType<TabItem>().Single(tab=>AutomationProperties.GetName(tab)=="关于");
        var categories=(TabControl)about.Content;
        var panel=new StackPanel();
        var controls = new StackPanel();
        controls.Children.Add(SectionTitle("环境检查与修复"));
        controls.Children.Add(Description("只检查当前电脑，不创建或注销分身。缺失项目按需安装/开启；管理员操作会弹出 Windows 授权。修复后再次检查实际状态，不会自动重启。"));
        controls.Children.Add(Description("一键修复按当前已启用功能处理依赖，不开启未使用的分身、不更改动画偏好。首次提示选择后不再随启动弹出；后续仅在主动使用遇到环境错误时提示。"));
        controls.Children.Add(Description("适用于 Windows 10 22H2 / Windows 11 x64 完整系统。精简系统、缺失的系统组件、企业策略和账户权限可能限制部分功能；系统限制不会显示为已修复。"));
        var admin = new CheckBox { Content="默认以管理员权限启动（下次生效）", Margin=new Thickness(0,10,0,10),
            ToolTip="与常规设置同步并自动保存。下次启动请求 Windows UAC 授权；取消授权则退出，不绕过系统确认。" };
        admin.SetResourceReference(StyleProperty,"ToggleSwitchStyle");
        admin.SetBinding(CheckBox.IsCheckedProperty,new System.Windows.Data.Binding(nameof(ViewModels.SettingsViewModel.RunAsAdministrator)){Mode=System.Windows.Data.BindingMode.TwoWay,UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged});
        admin.Click+=OnRunAsAdministratorClick;controls.Children.Add(admin);
        _repairRefresh=Button("检查全部",async (_,_)=>await RunUnifiedInspectionAsync());
        AutomationProperties.SetName(_repairRefresh,"重新检查环境");
        _repairAll=Button("修复可处理项",async (_,_)=>await RunUnifiedRepairAsync(), "PrimaryActionButtonStyle");
        _repairAll.IsEnabled=false;AutomationProperties.SetName(_repairAll,"一键修复环境");
        controls.Children.Add(ButtonRow(Button("Windows 更新",(_,_)=>Process.Start(new ProcessStartInfo("ms-settings:windowsupdate"){UseShellExecute=true}))));
        _repairStatus=Description("选择本页或点击“重新检查”读取当前环境。检测不会安装组件或更改系统设置。");controls.Children.Add(_repairStatus);
        _repairContinuationStatus=Description("");controls.Children.Add(_repairContinuationStatus);
        panel.Children.Add(SettingsGroup(controls));
        _repairItems=new StackPanel();panel.Children.Add(_repairItems);
        AddCategory(categories,"环境修复",panel);
        _repairTab=(TabItem)categories.Items[categories.Items.Count-1];
        categories.Items.Remove(_repairTab);categories.Items.Insert(categories.Items.Count-1,_repairTab);
        categories.SelectionChanged+=async (_,args)=>{if(!_suppressRepairRefresh&&ReferenceEquals(args.Source,categories)&&ReferenceEquals(categories.SelectedItem,_repairTab))await RefreshEnvironmentRepairAsync();};
    }

    public void SelectEnvironmentRepairPage(bool inspect = true)
    {
        _suppressRepairRefresh=!inspect;
        try
        {
            SettingsTabControl.SelectedItem=_diagnosticsTab;
            _diagnosticCategories.SelectedIndex = 1;
        }
        finally { _suppressRepairRefresh=false; }
    }
    internal static bool HasWebViewRuntime()
    {
        try{return !string.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString());}
        catch(Exception error)when(error is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException or System.Runtime.InteropServices.COMException){return false;}
    }
    private async Task RefreshEnvironmentRepairAsync()
    {
        if(_repairBusy||_unifiedRepairRunning)return;
        _repairBusy=true;_repairRefresh.IsEnabled=false;_repairAll.IsEnabled=false;
        try{await InspectAndRenderEnvironmentAsync();}
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or Win32Exception)
        {_repairStatus.Text="部分项目无法检查，请导出诊断日志；也可在管理员权限下重新检查。";await _diagnosticLogger.WriteExceptionAsync("environment.check.failed",error,"EnvironmentCheck");}
        finally{_repairBusy=false;_repairRefresh.IsEnabled=true;UpdateRepairAllButton();}
    }
    private async Task InspectAndRenderEnvironmentAsync()
    {
        _repairStatus.Text="正在检查当前环境…";
        var report=await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync);
        RenderCompatibility(report);RefreshRepairContinuation(report);
        await RenderEnvironmentFactsAsync(report.Environment!);
    }
    private async Task RenderEnvironmentFactsAsync(WindowsEnvironmentFacts facts)
    {
        _repairFacts=facts;
        var rows=WindowsEnvironmentHealth.Evaluate(facts);
        _repairItems.Children.Clear();
        foreach(var item in rows)AddEnvironmentRow(item);
        UpdateRepairAllButton();
        AddEnvironmentRow(new("browser-interaction","悬浮浏览器交互",true,"主动打开浏览器可直接拖动和操作；自动启动仍为穿透观看。Ctrl+Alt+B（或自定义快捷键）切换交互模式。",_repairOpenBrowser is null?null:"open-browser","打开可交互浏览器"));
        AddEnvironmentRow(new("assistant","AI 助手",_settings.Current.Assistant.Enabled,_settings.Current.Assistant.Enabled?"助手已启用；是否能聊天还取决于接口和模型配置。窗口可独立打开。":"助手当前关闭，窗口仍可显示设置提示。启用助手不会自动授权电脑操作或自动任务。",_settings.Current.Assistant.Enabled?(_repairOpenAssistant is null?null:"open-assistant"):"enable-assistant",_settings.Current.Assistant.Enabled?"打开助手":"启用助手"));
        _repairStatus.Text=rows.All(item=>item.Ready)?"所列环境检查通过。实际分身启动、网页和模型连接仍需分别验证。":"检查完成。请查看未就绪项目；不使用的可选功能无需安装。";
        await _diagnosticLogger.WriteAsync("environment.check.finished",new Dictionary<string,object?>{["supportedWindows"]=facts.SupportedWindows,["webViewAvailable"]=facts.WebViewAvailable,["sessionPayloadComplete"]=facts.PayloadComplete,["childSupported"]=facts.ChildSupported,["childEnabled"]=facts.ChildEnabled,["brokerInstalled"]=facts.BrokerInstalled,["brokerPayloadCurrent"]=facts.BrokerPayloadCurrent,["clientAreaAnimation"]=facts.AnimationsEnabled,["win32Error"]=facts.ChildQueryError,["rdpAvailable"]=facts.RdpAvailable});
    }
    private void AddEnvironmentRow(EnvironmentHealthItem item)
    {
        var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var details=new StackPanel{Margin=new Thickness(0,0,14,0)};
        var heading = new DockPanel { LastChildFill = true };
        var badge = StatusBadge(Description(item.Ready ? "已就绪" : "需检查"), item.Ready ? "Success" : "Warning");
        DockPanel.SetDock(badge, Dock.Right);
        heading.Children.Add(badge);
        heading.Children.Add(SectionTitle(item.Title));
        details.Children.Add(heading);
        details.Children.Add(Description(item.Detail));grid.Children.Add(details);
        if(item.Action is {} action)
        {
            var button=Button(item.ActionLabel,async (_,_)=>await RunEnvironmentRepairAsync(action));
            button.Tag=action;button.MinWidth=110;button.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetName(button,item.Title+"："+item.ActionLabel);
            Grid.SetColumn(button,1);grid.Children.Add(button);
        }
        var card=Card();card.Margin=new Thickness(0,10,0,0);card.Child=grid;_repairItems.Children.Add(card);
    }
    private async Task RunEnvironmentRepairAsync(string action)
    {
        if(_repairBusy||_unifiedRepairRunning)return;
        _repairBusy=true;_repairRefresh.IsEnabled=false;_repairItems.IsEnabled=false;
        try
        {
            _repairStatus.Text="正在处理所选项目，请等待；未授权的操作不会执行。";
            await _diagnosticLogger.WriteAsync("environment.repair.begin",new Dictionary<string,object?>{["operation"]=action});
            var exit=await ExecuteEnvironmentRepairActionAsync(action);
            await InspectAndRenderEnvironmentAsync();
            await PersistRepairVerificationAsync([action]);
            _repairStatus.Text=exit==3010?"操作要求重启。请保存工作后自行重启，再重新检查；软件不会自动重启。":exit==0?"操作已结束，已重新检查。请以下方实际状态为准；未就绪项目仍需处理。":$"操作未完成（退出码 {exit}）。已重新检查，请查看当前状态。";
            await _diagnosticLogger.WriteAsync("environment.repair.finished",new Dictionary<string,object?>{["operation"]=action,["exitCode"]=exit});
            if(exit==3010)
            {
                new FloatDesk.Infrastructure.Diagnostics.RepairContinuationStore(_paths.Root).SavePending(RepairAppVersion,
                    FloatDesk.Windows.Diagnostics.UnifiedRepairPlan.CurrentBootEpochMinutes,
                    (int)(action is "enable-hyperv" or "start-hyperv-services" ? FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.HyperV :
                        action == "install-webview" ? FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Browser : FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.LocalDesktop), [action]);
                await OfferEnvironmentRestartAsync();
            }
        }
        catch(Win32Exception error)when(error.NativeErrorCode==1223){_repairStatus.Text="已取消管理员授权，未继续该修复。";await _diagnosticLogger.WriteAsync("environment.repair.cancelled",new Dictionary<string,object?>{["operation"]=action});}
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or OperationCanceledException or Win32Exception or TimeoutException or System.Security.SecurityException)
        {
            _repairStatus.Text=error is EnvironmentRepairException {Code:"InstallerSignatureRejected"}?"安装器未通过 Microsoft 签名验证，已拒绝执行。请检查系统时间、Windows 根证书和网络后重试。":"操作未完成。请检查网络、管理员授权或系统策略后重试；详细错误码可导出诊断日志。";
            await _diagnosticLogger.WriteExceptionAsync("environment.repair.failed",error,action);
            if(error is EnvironmentRepairException known)await _diagnosticLogger.WriteAsync("environment.repair.reason",new Dictionary<string,object?>{["operation"]=action,["errorCode"]=known.Code});
        }
        finally{_repairBusy=false;_repairRefresh.IsEnabled=true;_repairItems.IsEnabled=true;UpdateRepairAllButton();}
    }
    private async Task<int> RunPackagedRepairAsync(string argument)
    {
        if(_repairFacts?.PayloadComplete!=true)throw new InvalidOperationException("SessionPayloadMissing");
        var start=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"desktop-sessions","broker","YueYuOrb.SessionBroker.exe")){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
        start.ArgumentList.Add(argument);
        using var process=Process.Start(start)??throw new InvalidOperationException("RepairHelperUnavailable");
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));return process.ExitCode;
    }
}
