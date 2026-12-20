using System.Windows;
using FloatDesk.App.Views;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private bool _environmentNoticeBusy;
    private bool _browserOpenWasUserInitiated;

    private async Task CheckFirstRunEnvironmentAsync()
    {
        await CheckPendingRepairVerificationAsync();
        var state = new EnvironmentFirstRunState(_paths.Root);
        if (!state.NeedsCheck) return;
        try
        {
            var scope = EnvironmentRepairPlan.ForSettings(_settings.Current);
            var facts = await SettingsWindow.InspectCurrentEnvironmentAsync();
            if (_disposed) return;
            var issues = EnvironmentRepairPlan.ForScope(facts, scope);
            await _logger.WriteAsync("environment.first-check.finished", new Dictionary<string, object?> { ["count"] = issues.Count });
            if (issues.Count > 0) await PresentEnvironmentNoticeAsync(issues, scope, true, () => state.AcknowledgeAsync(_lifetime.Token));
            else await state.AcknowledgeAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { await _logger.WriteExceptionAsync("environment.first-check.failed", error, "FirstEnvironmentCheck"); }
    }

    private async Task CheckPendingRepairVerificationAsync()
    {
        try
        {
            var store = new RepairContinuationStore(_paths.Root);
            if (store.Read() is not { State: not "Verified" } pending) return;
            if (pending.BootEpochMinutes == UnifiedRepairPlan.CurrentBootEpochMinutes && pending.State == "AwaitingRestart") return;
            var service = new CompatibilityService(_paths.Root, _settings, _logger);
            var report = await service.ScanAsync(_lifetime.Token);
            var result = store.Reconcile(SettingsWindow.RepairAppVersion, UnifiedRepairPlan.CurrentBootEpochMinutes,
                (int)(EnvironmentRepairPlan.ForSettings(_settings.Current) | EnvironmentFeatureScope.Browser), action => UnifiedRepairPlan.Verification(report, action));
            await _logger.WriteAsync("environment.repair.continuation", new Dictionary<string, object?> { ["status"] = result?.State });
            if (!_disposed && result?.State is "NeedsRepair" or "Unknown" or "PlanChanged")
                _tray?.ShowWarning("修复续检", RepairContinuationStore.Describe(result));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error)
        { await _logger.WriteExceptionAsync("environment.repair.continuation.failed", error, "RepairContinuation"); }
    }

    private async Task ReportEnvironmentFailureAsync(EnvironmentFeatureScope scope, string? code)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            try
            {
                var archive = new IncidentArchive(Path.Combine(_paths.Root, "incidents"));
                var id = await archive.RecordAsync(DiagnosticLogPolicy.EventName(code), "environment." + scope,
                    "Unknown", null, _lifetime.Token);
                await archive.AppendAsync(id, "FunctionFailure", scope.ToString().Replace(", ", "_", StringComparison.Ordinal), "Reported", null, _lifetime.Token);
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            { await _logger.WriteExceptionAsync("environment.incident.failed", error, "IncidentRecord"); }
        }
        await Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            if (_disposed || _environmentNoticeBusy) return;
            try
            {
                var facts = await SettingsWindow.InspectCurrentEnvironmentAsync();
                var issues = EnvironmentRepairPlan.ForFailure(facts, scope, code);
                if (issues.Count > 0) await PresentEnvironmentNoticeAsync(issues, scope, false);
            }
            catch (Exception error) { await _logger.WriteExceptionAsync("environment.failure-notice.failed", error, "EnvironmentFailureNotice"); }
        }).Task.Unwrap();
    }

    private async Task PresentEnvironmentNoticeAsync(IReadOnlyList<EnvironmentHealthItem> issues, EnvironmentFeatureScope scope, bool firstRun, Func<Task>? acknowledge = null)
    {
        if (_environmentNoticeBusy || _disposed) return;
        _environmentNoticeBusy = true;
        try
        {
            var notice = new EnvironmentNoticeWindow(issues, firstRun);
            var owner = Application.Current.Windows.Cast<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible);
            if (owner is not null) { notice.Owner = owner; notice.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            notice.ShowDialog();
            if (acknowledge is not null) await acknowledge();
            if (notice.Choice == EnvironmentNoticeChoice.Dismiss || _disposed) return;
            ShowSettings();
            if (GetTool<SettingsWindow>() is not { } settings) return;
            settings.SelectEnvironmentRepairPage(inspect: notice.Choice != EnvironmentNoticeChoice.Repair);
            if (notice.Choice == EnvironmentNoticeChoice.Repair) await settings.RepairRequiredEnvironmentAsync(scope, issues);
        }
        finally { _environmentNoticeBusy = false; }
    }

    private void OnBrowserInitializationFailed(Exception error)
    {
        _ = _logger.WriteExceptionAsync("browser.initialization.failed", error, "WebViewInitialization");
        if (_browserOpenWasUserInitiated) _ = ReportEnvironmentFailureAsync(EnvironmentFeatureScope.Browser, error.GetType().Name);
    }
}
