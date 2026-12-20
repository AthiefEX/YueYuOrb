using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _unifiedRepairRunning;
    private async Task RunUnifiedRepairCoreAsync(EnvironmentFeatureScope? requestedScope, CancellationToken token)
    {
        if (_unifiedRepairRunning || _repairBusy || _compatibilityRepairBusy) return;
        _unifiedRepairRunning = true; _repairAll.IsEnabled = false; _repairRefresh.IsEnabled = false; _repairItems.IsEnabled = false;
        try { await ExecuteUnifiedRepairCoreAsync(requestedScope, token); }
        finally
        {
            _unifiedRepairRunning = false; _repairRefresh.IsEnabled = true; _repairItems.IsEnabled = true;
            UpdateRepairAllButton();
        }
    }
    private async Task ExecuteUnifiedRepairCoreAsync(EnvironmentFeatureScope? requestedScope, CancellationToken token)
    {
        if (_repairBusy || _compatibilityRepairBusy) return;
        var report = await CheckCompatibilityAsync(token);
        if (report?.Environment is null) { _repairStatus.Text = "检测未取得完整快照，请重新检查或导出日志。"; return; }
        await RenderEnvironmentFactsAsync(report.Environment);
        var scope = requestedScope ?? EnvironmentRepairPlan.ForSettings(_settings.Current);
        if (RepairRuleCatalog.BlocksAutomaticBatch(report, scope, finding => IsCompatibilityRiskAccepted(report, finding)))
        { _compatibilityStatus.Text = "存在未确认的系统异常或关键查询未知，请确认相关项目或恢复查询后再修复。"; return; }
        var actions = UnifiedRepairPlan.Actions(report, scope, finding => IsCompatibilityRiskAccepted(report, finding));
        if (actions.Count == 0) { _repairStatus.Text = "当前没有适用的自动修复动作；请查看未就绪项的具体说明。"; return; }
        _repairBusy = true; _compatibilityRepairBusy = true;
        _repairRefresh.IsEnabled = false; _repairAll.IsEnabled = false; _repairItems.IsEnabled = false;
        try
        {
            using var transaction = new RepairTransaction(Path.Combine(_paths.Root, "repair-journal"));
            var index = 0;
            var batch = await EnvironmentRepairBatch.RunAsync(actions, async action =>
            {
                token.ThrowIfCancellationRequested();
                _repairStatus.Text = $"正在修复 {++index}/{actions.Count}：{ActionTitle(action)}";
                var incident = await _compatibilityIncidents.RecordAsync("RepairAttempt", "unified.repair", "Confirmed", null, token);
                _lastCompatibilityIncident = incident;
                await _compatibilityIncidents.AppendAsync(incident, "RepairAttempt", action, "Started", null, token);
                var outcome = await transaction.ExecuteAsync(Guid.NewGuid(), action, () => true, async inner =>
                {
                    var fresh = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, inner);
                    _repairFacts = fresh.Environment;
                    if (UnifiedRepairPlan.IsSatisfied(fresh, action)) return 0;
                    if (!UnifiedRepairPlan.Actions(fresh, scope, finding => IsCompatibilityRiskAccepted(fresh, finding)).Contains(action)) return 50;
                    return await Dispatcher.InvokeAsync(() => ExecuteEnvironmentRepairActionAsync(action)).Task.Unwrap();
                }, async inner =>
                {
                    var after = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, inner);
                    _repairFacts = after.Environment;
                    if (EnvironmentRepairExecutor is null) _compatibility.RecordRepair(action, after);
                    return UnifiedRepairPlan.IsSatisfied(after, action);
                }, token);
                await _compatibilityIncidents.AppendAsync(incident, "RepairAttempt", action, outcome.ToString(), null, CancellationToken.None);
                await _diagnosticLogger.WriteAsync("environment.repair.finished", new Dictionary<string, object?>
                { ["operation"] = action, ["status"] = outcome.ToString() });
                return outcome switch { RepairOutcome.Solved => 0, RepairOutcome.RestartRequired => 3010, RepairOutcome.Cancelled => 1223, _ => 1 };
            }, token);
            var final = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, token);
            RenderCompatibility(final);
            await RenderEnvironmentFactsAsync(final.Environment!);
            foreach (var step in batch.Attempts.Where(step => step.BlockedBy is not null))
                await _diagnosticLogger.WriteAsync("environment.repair.dependency-skipped", new Dictionary<string, object?>
                { ["operation"] = step.Action, ["status"] = "PrerequisiteFailed" });
            _repairStatus.Text = batch.Cancelled ? "已取消授权，停止本轮修复。"
                : batch.RestartRequired ? "需要重启后复查。请保存工作后选择重启；不会自动重放安装。"
                : batch.ExitCodes.Any(code => code != 0) ? "部分项目未解决；独立动作已继续执行，依赖失败的项目已跳过。请查看检查结果或导出故障档案。"
                : "本轮动作均已通过环境复查。请启动对应功能验证实际连接；环境就绪不等于桌面连接已验证。";
            if (batch.RestartRequired)
            {
                new RepairContinuationStore(_paths.Root).SavePending(RepairAppVersion, UnifiedRepairPlan.CurrentBootEpochMinutes,
                    (int)scope, actions.Where(action => !UnifiedRepairPlan.IsSatisfied(final, action) ||
                        batch.Attempts.Any(step => step.Action == action && step.ExitCode == 3010)).ToArray());
                RefreshRepairContinuation(final);
                await OfferEnvironmentRestartAsync();
            }
        }
        catch (OperationCanceledException) { _repairStatus.Text = "已取消修复；重新检查后可继续。"; }
        catch (Exception error)
        {
            _repairStatus.Text = "修复未完成，已记录技术错误；请导出诊断包。";
            await _diagnosticLogger.WriteExceptionAsync("environment.batch.failed", error, "UnifiedRepair");
        }
        finally { _repairBusy = false; _compatibilityRepairBusy = false; _repairRefresh.IsEnabled = true; _repairItems.IsEnabled = true; UpdateRepairAllButton(); }
    }

    internal static string RepairAppVersion => typeof(SettingsWindow).Assembly.GetName().Version?.ToString() ?? "unknown";
    private void RefreshRepairContinuation(CompatibilityReport report)
    {
        try
        {
            var pending = new RepairContinuationStore(_paths.Root).Reconcile(RepairAppVersion,
                UnifiedRepairPlan.CurrentBootEpochMinutes, (int)(EnvironmentRepairPlan.ForSettings(_settings.Current) | EnvironmentFeatureScope.Browser),
                action => UnifiedRepairPlan.Verification(report, action));
            _repairContinuationStatus.Text = RepairContinuationStore.Describe(pending);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { _repairContinuationStatus.Text = "修复续检记录无法保存，请检查用户数据目录权限。"; }
    }
}
