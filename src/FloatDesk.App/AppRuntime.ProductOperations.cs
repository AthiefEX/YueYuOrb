using System.Text.Json;
using System.Windows;
using FloatDesk.App.Coordination;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Core.Contracts;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private readonly ProductOperationService _productOperations;
    private static readonly string[] ProductActions = ["compatibility.scan", "environment.inspect", "incident.latest", "environment.repair", "window.open", "environment.start", "environment.stop", "network.prepare", "settings.set"];
    private static readonly string[] ManualProductActions = ["host reboot confirmation", "guest credentials", "certificate trust", "VM creation hardware/ISO form"];
    private async Task<DesktopSessionControlResponse> ExecuteProductOperationAsync(ProductOperationRequest operation, CancellationToken token, Func<bool>? authorized = null)
    {
        try
        {
            if (operation.Action == "capabilities") return ProductResult(new
            {
                actions = ProductActions,
                hostTarget = GlobalTaskTarget.Id,
                manualOnly = ManualProductActions,
                note = "No arbitrary host command. Host diagnostics require explicit host target. Use product_status with runId."
            });
            if (operation.Action == "compatibility.scan") return ProductResult(await _compatibilityService.ScanAsync(token));
            if (operation.Action == "incident.latest")
            {
                var archive = new FloatDesk.Infrastructure.Diagnostics.IncidentArchive(Path.Combine(_paths.Root, "incidents"));
                var summary = await archive.LatestSummaryAsync(token);
                return summary is null ? ProductResult(new { status = "NoIncident" }) : ProductResult(summary);
            }
            if (operation.Action == "environment.inspect")
                return ProductResult(WindowsEnvironmentHealth.Evaluate(await SettingsWindow.InspectCurrentEnvironmentAsync()));
            if (operation.Action is "environment.start" or "environment.stop")
            {
                var status = operation.Action == "environment.start"
                    ? await _desktopSessions.StartEnvironmentAsync(operation.EnvironmentId, token)
                    : await _desktopSessions.StopEnvironmentAsync(operation.EnvironmentId, token);
                return status.Success ? ProductResult(new { status.Success, status.Message })
                    : DesktopSessionControlResponse.Fail(status.ErrorCode ?? "EnvironmentOperationFailed", status.Message);
            }
            return await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                token.ThrowIfCancellationRequested();
                if (operation.Action == "settings.set")
                {
                    if (operation.Option is "night.on" or "night.off")
                    {
                        if (_nightMode is null) return DesktopSessionControlResponse.Fail("NightModeUnavailable", "黑夜模式尚未就绪。");
                        _nightMode.SetEnabled(operation.Option == "night.on");
                        return _nightMode.IsEnabled == (operation.Option == "night.on") ? ProductResult(new { enabled = _nightMode.IsEnabled })
                            : DesktopSessionControlResponse.Fail("NightModeReadbackFailed", "黑夜模式未达到请求状态。");
                    }
                    var result = await _settings.UpdateAsync(current => operation.Option switch
                    {
                        "theme.system" => current with { General = current.General with { Theme = AppTheme.System } },
                        "theme.light" => current with { General = current.General with { Theme = AppTheme.Light } },
                        "theme.dark" => current with { General = current.General with { Theme = AppTheme.Dark } },
                        "browser-topmost.on" => current with { FloatingBrowser = current.FloatingBrowser with { AlwaysOnTop = true } },
                        "browser-topmost.off" => current with { FloatingBrowser = current.FloatingBrowser with { AlwaysOnTop = false }, BrowserTopmost = false },
                        _ => throw new InvalidOperationException("UnsupportedProductSetting")
                    }, token);
                    return result.Success ? ProductResult(new { saved = operation.Option }) : DesktopSessionControlResponse.Fail("SettingSaveFailed", "设置未保存。");
                }
                if (operation.Action == "window.open" && operation.Option is "browser" or "notes")
                { ShowTool(operation.Option == "browser" ? ToolWindow.AiBrowser : ToolWindow.Notes); return ProductResult(new { opened = operation.Option }); }
                ShowSettings();
                var window = GetTool<SettingsWindow>() ?? throw new InvalidOperationException("SettingsUnavailable");
                if (operation.Action == "window.open")
                {
                    if (operation.Option == "compatibility") window.SelectCompatibilityPage();
                    if (operation.Option == "repair") window.SelectEnvironmentRepairPage();
                    return ProductResult(new { opened = operation.Option });
                }
                return await window.ExecuteProductPreparationAsync(operation, token, authorized);
            }).Task.Unwrap();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await _logger.WriteExceptionAsync("product.operation.failed", error, operation.Action);
            return DesktopSessionControlResponse.Fail("ProductOperationFailed", "操作未完成，请导出诊断日志；未返回成功。");
        }
    }
    private static DesktopSessionControlResponse ProductResult(object value) => new(true, null, null, null, null, null, null, null, null)
    { DataJson = JsonSerializer.Serialize(value) };
}
