namespace FloatDesk.Windows.Diagnostics;

/// <summary>Adapts existing read-only environment checks without converting failed reads into missing components.</summary>
public static class RepairSnapshotCollector
{
    public static IReadOnlyList<RepairFact> FromEnvironment(WindowsEnvironmentFacts environment, DateTimeOffset observedAt) =>
    [
        new("platform.supported", environment.SupportedWindows ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("browser.webview.runtimeMissing", environment.WebViewAvailable ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("local.payload", environment.PayloadComplete ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("local.broker", !environment.PayloadComplete ? RepairFactState.Unknown :
            environment.BrokerInstalled && environment.BrokerPayloadCurrent ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("local.terminal", !environment.TerminalServiceInstalled || !environment.PayloadComplete ? RepairFactState.Unknown :
            environment.TerminalServiceEnabled ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("hyperv.components", !environment.HyperVStateKnown ? RepairFactState.Unknown :
            environment.HyperVComponentsAvailable ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt),
        new("local.child-session", environment.ChildQueryError != 0 || !environment.PayloadComplete ? RepairFactState.Unknown
            : !environment.ChildSupported ? RepairFactState.NotApplicable
            : environment.ChildEnabled ? RepairFactState.Healthy : RepairFactState.Fault, "host", observedAt)
    ];

    public static IReadOnlyList<RepairFact> FromReport(CompatibilityReport report) => report.Environment is not { } environment ? [] :
        FromEnvironment(environment, report.CheckedAt).Append(new RepairFact("hyperv.service",
            !report.Facts.ServicesQuerySucceeded || !report.Facts.VmmsInstalled ? RepairFactState.Unknown :
                report.Facts.VmmsState == "Stopped" ? RepairFactState.Fault :
                report.Facts.VmmsState == "Running" ? RepairFactState.Healthy : RepairFactState.Unknown, "host", report.CheckedAt)).ToArray();
}
