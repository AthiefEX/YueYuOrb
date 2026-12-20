namespace FloatDesk.Windows.Diagnostics;

public static class RepairRuleCatalog
{
    public static bool BlocksAutomaticBatch(CompatibilityReport report, Func<CompatibilityFinding, bool>? acknowledged = null) =>
        BlocksAutomaticBatch(report, EnvironmentFeatureScope.General | EnvironmentFeatureScope.LocalDesktop | EnvironmentFeatureScope.HyperV, acknowledged);

    public static bool BlocksAutomaticBatch(CompatibilityReport report, EnvironmentFeatureScope scope, Func<CompatibilityFinding, bool>? acknowledged = null) =>
        report.Findings.Any(finding =>
            (finding.Code is "RecentBugcheck" or "UnexpectedRestart" ||
             finding.Severity == CompatibilitySeverity.Unknown && finding.BlocksInstallation && Relevant(finding.Code, scope) &&
             !(finding.Code == "ManagementReadFailed" && report.Facts.ManagementAvailable is true && report.Facts.ServicesQuerySucceeded &&
                 report.Facts.VmmsInstalled && report.Facts.VmmsState == "Stopped")) &&
            !(finding.RequiresAcknowledgement && acknowledged?.Invoke(finding) == true));

    private static bool Relevant(string code, EnvironmentFeatureScope scope) => code switch
    {
        "HyperVFeatureUnknown" or "ManagementUnknown" or "ManagementReadFailed" or "ServicesUnknown" or "HypervisorUnknown" =>
            (scope & EnvironmentFeatureScope.HyperV) != 0,
        _ => true
    };
    private static readonly RepairRule[] BuiltIn =
    [
        new("browser.webview.runtime-missing", 1, "browser.webview.runtimeMissing", "install-webview"),
        new("local.broker.missing-or-outdated", 1, "local.broker", "install-broker"),
        new("local.terminal.disabled", 1, "local.terminal", "repair-terminal"),
        new("local.child.disabled", 1, "local.child-session", "enable-child"),
        new("hyperv.components.missing", 1, "hyperv.components", "enable-hyperv"),
        new("hyperv.service.stopped", 1, "hyperv.service", "start-hyperv-services")
    ];

    public static IReadOnlyList<RepairFinding> Match(IReadOnlyList<RepairFact> facts, string target) =>
        BuiltIn.Select(rule => rule.Match(facts, target)).OfType<RepairFinding>().ToArray();

    public static IReadOnlyList<RepairFinding> FromCompatibility(CompatibilityReport report, Func<CompatibilityFinding, bool>? acknowledged = null)
        => FromCompatibilityCore(report, BlocksAutomaticBatch(report, acknowledged));

    private static RepairFinding[] FromCompatibilityCore(CompatibilityReport report, bool blocked) =>
        report.Findings.Where(finding => finding.Code != "NoKnownIssue")
            .Select(finding => new RepairFinding("compatibility." + finding.Code, 1, finding.Code, "host",
                finding.Severity == CompatibilitySeverity.Unknown ? RepairConfidence.Unknown : RepairConfidence.Confirmed,
                blocked || finding.Severity == CompatibilitySeverity.Unknown
                    ? null : finding.RepairAction is "enable-hyperv" or "start-hyperv-services" or "install-broker" or "enable-child" or "repair-terminal" or "install-webview"
                        ? finding.RepairAction : null)).ToArray();

    public static IReadOnlyList<RepairFinding> FromCompatibility(CompatibilityReport report, EnvironmentFeatureScope scope,
        Func<CompatibilityFinding, bool>? acknowledged = null) =>
        FromCompatibilityCore(report, BlocksAutomaticBatch(report, scope, acknowledged)).Select(finding => finding with
        {
            ActionId = finding.ActionId switch
            {
                "enable-hyperv" or "start-hyperv-services" when (scope & EnvironmentFeatureScope.HyperV) == 0 => null,
                "install-broker" or "enable-child" or "repair-terminal" when (scope & EnvironmentFeatureScope.LocalDesktop) == 0 => null,
                _ => finding.ActionId
            }
        }).ToArray();
}
