using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    internal async Task<DesktopSessionControlResponse> ExecuteProductPreparationAsync(ProductOperationRequest operation, CancellationToken token, Func<bool>? authorized = null)
    {
        if (_repairBusy || _compatibilityRepairBusy || _unifiedRepairRunning || _hyperVInstallationPreparing || _hyperVFeatureOperationRunning || _vmNetworkSetupRunning)
            return DesktopSessionControlResponse.Fail("PreparationBusy", "已有环境准备或修复正在运行。");
        if (operation.Action == "network.prepare")
        {
            var ready = await CheckInstallationRiskAsync(true) && await EnsureHyperVInstallationReadyAsync();
            return ready ? new(true, null, "环境与网络已复查就绪。", null, null, null, null, null, null)
                : DesktopSessionControlResponse.Fail("PreparationIncomplete", "环境与网络尚未就绪，请查看设置中的当前阶段；可能需要授权、重启或手动选择网卡。");
        }
        if (operation.Action != "environment.repair" || ProductOperationService.Validate(operation) is not null)
            return DesktopSessionControlResponse.Fail("UnsupportedProductOperation", "不支持此准备动作。");
        _compatibilityRepairBusy = true;
        try
        {
            var before = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, token);
            var scope = operation.Option is "enable-hyperv" or "start-hyperv-services" ? EnvironmentFeatureScope.HyperV :
                operation.Option is "install-broker" or "enable-child" or "repair-terminal" ? EnvironmentFeatureScope.LocalDesktop : EnvironmentFeatureScope.Browser;
            if (operation.Option == "enable-hyperv" && !await CheckInstallationRiskAsync(true))
                return DesktopSessionControlResponse.Fail("RiskCheckBlocked", "兼容性检查未允许组件修改。");
            if (!UnifiedRepairPlan.Actions(before, scope, finding => IsCompatibilityRiskAccepted(before, finding)).Contains(operation.Option))
                return DesktopSessionControlResponse.Fail("RepairNotApplicable", "当前检测不需要此修复；未知状态不会触发重装。");
            if (EnvironmentRepairPlan.Prerequisite(operation.Option!) is { } prerequisite &&
                UnifiedRepairPlan.Actions(before, scope, finding => IsCompatibilityRiskAccepted(before, finding)).Contains(prerequisite))
                return DesktopSessionControlResponse.Fail("RepairPrerequisitePending", "请先完成前置修复：" + prerequisite);
            _repairFacts = before.Environment;
            using var transaction = new RepairTransaction(Path.Combine(_paths.Root, "repair-journal"));
            var action = operation.Option!;
            _lastCompatibilityIncident = await _compatibilityIncidents.RecordAsync("RepairAttempt", "compatibility.repair", "Unknown", null, token);
            await _compatibilityIncidents.AppendAsync(_lastCompatibilityIncident.Value, "RepairAttempt", action, "Started", null, token);
            var outcome = await transaction.ExecuteAsync(Guid.NewGuid(), action, authorized ?? (() => true),
                async innerToken =>
                {
                    var fresh = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, innerToken);
                    _repairFacts = fresh.Environment;
                    if (authorized is not null && !authorized()) return -1;
                    if (!UnifiedRepairPlan.Actions(fresh, scope, finding => IsCompatibilityRiskAccepted(fresh, finding)).Contains(action))
                        return -1;
                    return await Dispatcher.InvokeAsync(() => ExecuteEnvironmentRepairActionAsync(action)).Task.Unwrap();
                },
                async innerToken =>
                {
                    var after = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, innerToken);
                    _compatibility.RecordRepair(action, after);
                    return UnifiedRepairPlan.IsSatisfied(after, action);
                }, token);
            await _compatibilityIncidents.AppendAsync(_lastCompatibilityIncident.Value, "RepairAttempt", action, outcome.ToString(), null, CancellationToken.None);
            if (outcome == RepairOutcome.RestartRequired)
            {
                new RepairContinuationStore(_paths.Root).SavePending(RepairAppVersion, UnifiedRepairPlan.CurrentBootEpochMinutes, (int)scope, [action]);
                await OfferEnvironmentRestartAsync(); return DesktopSessionControlResponse.Fail("RestartRequired", "需要用户确认重启；不会自动重启。");
            }
            return outcome == RepairOutcome.Solved ? new(true, null, "修复已通过实际状态复查。", null, null, null, null, null, null)
                : DesktopSessionControlResponse.Fail("RepairVerificationFailed", "修复未通过复查，请查看兼容性页面或导出故障档案。");
        }
        finally { _compatibilityRepairBusy = false; }
    }
}
