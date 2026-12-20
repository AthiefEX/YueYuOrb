using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using FloatDesk.Windows.Diagnostics;
using FloatDesk.Windows.DesktopSessions;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private readonly Func<EnvironmentFeatureScope, string?, Task>? _reportEnvironmentFailure;

    private async Task NotifyEnvironmentFailureAsync(EnvironmentFeatureScope scope, string? code)
    {
        if (_reportEnvironmentFailure is not null) { await _reportEnvironmentFailure(scope, code); return; }
        var facts = await (EnvironmentInspector?.Invoke() ?? InspectCurrentEnvironmentAsync());
        var issues = EnvironmentRepairPlan.ForFailure(facts, scope, code);
        if (issues.Count == 0 || !IsVisible) return;
        var notice = new EnvironmentNoticeWindow(issues, false) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        notice.ShowDialog();
        if (notice.Choice == EnvironmentNoticeChoice.Dismiss) return;
        SelectEnvironmentRepairPage(inspect: notice.Choice != EnvironmentNoticeChoice.Repair);
        if (notice.Choice == EnvironmentNoticeChoice.Repair) await RepairRequiredEnvironmentAsync(scope, issues);
    }

    internal static Task<WindowsEnvironmentFacts> InspectCurrentEnvironmentAsync()
    {
        var animation = SystemParameters.ClientAreaAnimation;
        return Task.Run(() => WindowsEnvironmentHealth.Inspect(AppContext.BaseDirectory, HasWebViewRuntime(), animation));
    }

    private void UpdateRepairAllButton() => _repairAll.IsEnabled = !_repairBusy && !_compatibilityRepairBusy && !_unifiedRepairRunning &&
        _compatibility?.LastReport is { } report && UnifiedRepairPlan.Actions(report,
            EnvironmentRepairPlan.ForSettings(_settings.Current), finding => IsCompatibilityRiskAccepted(report, finding)).Count > 0;

    public Task RepairRequiredEnvironmentAsync(EnvironmentFeatureScope? scope = null, IReadOnlyList<EnvironmentHealthItem>? reported = null,
        IReadOnlySet<string>? alreadyAttempted = null) => RunUnifiedRepairCoreAsync(scope, CancellationToken.None);

    private static string ActionTitle(string action) => action switch
    {
        "install-webview" => "WebView2 网页运行时（需要网络）", "install-broker" => "本地分身服务（需要管理员授权）",
        "repair-terminal" => "Windows 远程桌面服务", "enable-child" => "Windows 子会话", "enable-hyperv" => "Hyper-V 组件（可能需要重启）", "start-hyperv-services" => "启动 Hyper-V 管理服务", _ => "系统环境"
    };

    private async Task<int> ExecuteEnvironmentRepairActionAsync(string action)
    {
        if (EnvironmentRepairExecutor is not null) return await EnvironmentRepairExecutor(action);
        switch (action)
        {
            case "install-webview":
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(65) }) return await new OfficialWebViewInstaller(client).InstallAsync(CancellationToken.None);
            case "enable-animations": EnvironmentRepairActions.EnableClientAnimations(); return 0;
            case "install-broker": return await RunPackagedRepairAsync("--install");
            case "enable-child": return await RunPackagedRepairAsync("--enable-child-sessions");
            case "repair-terminal": return await RunPackagedRepairAsync("--repair-terminal-service");
            case "enable-hyperv":
                if (_vmNetworkSetupRunning) throw new InvalidOperationException("NetworkSetupInProgress");
                if (!_hyperVInstallationPreparing && !await CheckInstallationRiskAsync(preparing: true)) return 50;
                return await PrepareHyperVComponentsAsync();
            case "start-hyperv-services":
                using (var service = Process.Start(FloatDesk.Windows.DesktopSessions.HyperVFeatureManagement.CreateServiceStartCommand())
                    ?? throw new InvalidOperationException("HyperVServiceStartUnavailable"))
                { await service.WaitForExitAsync(); return service.ExitCode; }
            case "windows-update": Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); return 0;
            case "open-language-settings": Process.Start(new ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true }); return 0;
            case "open-browser": _repairOpenBrowser?.Invoke(); return 0;
            case "open-assistant": _repairOpenAssistant?.Invoke(); return 0;
            case "enable-assistant":
                var changed = await _settings.UpdateAsync(current => current with { Assistant = current.Assistant with { Enabled = true } }, CancellationToken.None);
                if (!changed.Success) throw new InvalidOperationException("AssistantEnableSaveFailed");
                _viewModel.AssistantEnabled = true; return 0;
            default: throw new InvalidOperationException("UnsupportedRepairAction");
        }
    }
}
