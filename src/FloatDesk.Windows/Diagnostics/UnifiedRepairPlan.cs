namespace FloatDesk.Windows.Diagnostics;

/// <summary>One observation supplies both the decision and the positive postcondition.</summary>
public static class UnifiedRepairPlan
{
    public static IReadOnlyList<string> Actions(CompatibilityReport report, EnvironmentFeatureScope scope,
        Func<CompatibilityFinding, bool>? acknowledged = null)
    {
        if (report.Environment is not { } environment || report.CheckedAt < DateTimeOffset.UtcNow.AddMinutes(-10) ||
            report.CheckedAt > DateTimeOffset.UtcNow.AddMinutes(1) || !report.Facts.SupportedWindows || !environment.SupportedWindows ||
            RepairRuleCatalog.BlocksAutomaticBatch(report, scope, acknowledged)) return [];
        var compatibility = RepairRuleCatalog.FromCompatibility(report, scope, acknowledged)
            .Select(finding => finding.ActionId).OfType<string>();
        var matched = RepairRuleCatalog.Match(RepairSnapshotCollector.FromReport(report), "host")
            .Select(finding => finding.ActionId).OfType<string>();
        return EnvironmentRepairPlan.OrderActions(compatibility.Concat(matched))
            .Where(action => action switch
            {
                "install-broker" or "repair-terminal" or "enable-child" => (scope & EnvironmentFeatureScope.LocalDesktop) != 0 && environment.ActiveConsoleSession,
                "enable-hyperv" or "start-hyperv-services" => (scope & EnvironmentFeatureScope.HyperV) != 0,
                "install-webview" => (scope & (EnvironmentFeatureScope.General | EnvironmentFeatureScope.Browser)) != 0,
                _ => false
            })
            .Where(action => !IsSatisfied(report, action) && (action is not ("enable-hyperv" or "start-hyperv-services") ||
                report.Facts.SupportedWindows && !report.Facts.RestartRequired &&
                report.Facts.Edition != "Unknown" && !report.Facts.Edition.Contains("Home", StringComparison.OrdinalIgnoreCase) &&
                !report.Facts.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase) &&
                !report.Findings.Any(finding => finding.Code is "FirmwareVirtualizationDisabled" or "UnsupportedHyperVEdition")))
            .ToArray();
    }

    public static bool IsSatisfied(CompatibilityReport report, string action)
    {
        if (report.Environment is not { } environment || report.CheckedAt < DateTimeOffset.UtcNow.AddMinutes(-10) ||
            report.CheckedAt > DateTimeOffset.UtcNow.AddMinutes(1)) return false;
        var facts = report.Facts;
        return action switch
        {
            "install-webview" => environment.WebViewAvailable,
            "install-broker" => environment.PayloadComplete && environment.BrokerInstalled && environment.BrokerPayloadCurrent,
            "repair-terminal" => environment.TerminalServiceInstalled && environment.TerminalServiceEnabled,
            "enable-child" => environment.ChildSupported && environment.ChildEnabled && environment.ChildQueryError == 0,
            "enable-hyperv" => environment.HyperVStateKnown && environment.HyperVComponentsAvailable &&
                facts.FeatureEnabled is true && facts.ManagementAvailable is true && facts.ManagementReadSucceeded &&
                facts.ServicesQuerySucceeded && facts.VmmsInstalled && facts.HypervisorPresent is true && !facts.RestartRequired,
            "start-hyperv-services" => facts.ServicesQuerySucceeded && facts.VmmsInstalled && facts.VmmsState == "Running",
            _ => false
        };
    }

    public static bool? Verification(CompatibilityReport report, string action)
    {
        if (report.Environment is not { } environment || report.CheckedAt < DateTimeOffset.UtcNow.AddMinutes(-10)) return null;
        if (action == "enable-child" && environment.ChildQueryError != 0 ||
            action == "enable-hyperv" && !environment.HyperVStateKnown ||
            action == "start-hyperv-services" && !report.Facts.ServicesQuerySucceeded) return null;
        return IsSatisfied(report, action);
    }
    public static long CurrentBootEpochMinutes => (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Environment.TickCount64) / 60000;
}
