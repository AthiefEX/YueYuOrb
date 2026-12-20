using FloatDesk.Core.Contracts;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Process/window lifetime managed semaphore has no WaitHandle; it must not be disposed while a scan is completing.")]
public sealed class CompatibilityService(string root, ISettingsCoordinator settings, FileLogger logger)
{
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly CompatibilityHistory _history = new(root);
    public CompatibilityReport? LastReport { get; private set; }
    public CompatibilityHistoryState History => _history.Read();
    internal Func<CancellationToken, Task<CompatibilityReport>>? Inspector { get; set; }
    public Task<CompatibilityReport> ScanAsync(CancellationToken token = default) => ScanAsync(null, token);
    public async Task<CompatibilityReport> ScanAsync(Func<Task<WindowsEnvironmentFacts>>? environmentInspector, CancellationToken token = default)
    {
        await _scanGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var report = await (Inspector?.Invoke(token) ?? CompatibilityInspector.InspectAsync(token)).ConfigureAwait(false);
            if (Inspector is null || environmentInspector is not null)
            {
                var environment = await (environmentInspector?.Invoke() ?? Views.SettingsWindow.InspectCurrentEnvironmentAsync()).ConfigureAwait(false);
                environment = environment with
                {
                    HyperVStateKnown = report.Facts.FeatureEnabled.HasValue && report.Facts.ManagementAvailable.HasValue &&
                        report.Facts.ServicesQuerySucceeded && report.Facts.FeatureQueryError == 0,
                    HyperVComponentsAvailable = report.Facts.FeatureEnabled is true && report.Facts.ManagementAvailable is true && report.Facts.VmmsInstalled
                };
                var appItems = EnvironmentRepairPlan.ForScope(environment, EnvironmentRepairPlan.ForSettings(settings.Current));
                var appFindings = appItems.Where(item => item.Id != "hyperv").Select(item =>
                    new CompatibilityFinding("Application." + item.Id, item.Title, CompatibilitySeverity.Warning, item.Detail,
                        "按环境修复中的对应操作处理，完成后重新检测。", item.Action));
                var checks = WindowsEnvironmentHealth.Evaluate(environment).ToDictionary(item => item.Id, item => item.Ready);
                report = report with { Environment = environment, Facts = report.Facts with { ApplicationChecks = checks }, Findings = report.Findings.Concat(appFindings).ToArray() };
            }
            _history.Save(report); LastReport = report;
            await logger.WriteAsync("compatibility.checked", new Dictionary<string, object?>
            { ["blocked"] = report.InstallationBlocked, ["acknowledgementRequired"] = report.RequiresAcknowledgement, ["findingsCount"] = report.Findings.Count,
                ["isElevated"] = report.Facts.IsElevated, ["featureEnabled"] = report.Facts.FeatureEnabled, ["featureQueryError"] = report.Facts.FeatureQueryError,
                ["managementAvailable"] = report.Facts.ManagementAvailable, ["restartRequired"] = report.Facts.RestartRequired,
                ["bugcheckCount"] = report.Facts.RecentBugchecks, ["unexpectedRestarts"] = report.Facts.UnexpectedRestarts });
            foreach (var evidence in report.Facts.Events)
                await logger.WriteAsync("system.compatibility.evidence", new Dictionary<string, object?>
                { ["provider"] = evidence.Provider, ["eventId"] = evidence.EventId, ["bugcheckCode"] = evidence.BugcheckCode, ["observedAtUnixSeconds"] = evidence.Time.ToUnixTimeSeconds() });
            return report;
        }
        finally { _scanGate.Release(); }
    }

    public void RecordRepair(string action, CompatibilityReport after)
    {
        var verified = UnifiedRepairPlan.IsSatisfied(after, action);
        _history.Save(after, action, verified);
    }
}
