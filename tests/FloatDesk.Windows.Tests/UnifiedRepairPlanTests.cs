using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class UnifiedRepairPlanTests
{
    private static CompatibilityReport Report() => CompatibilityPolicy.Evaluate(new CompatibilityFacts
    {
        SupportedWindows = true, Edition = "Professional", IsElevated = true, FeatureEnabled = true,
        ManagementAvailable = true, HypervisorPresent = true, VmmsInstalled = true, VmmsState = "Running",
        FirmwareVirtualization = true, EventQuerySucceeded = true, DriverQuerySucceeded = true
    });
    private static WindowsEnvironmentFacts Ready() => new(true, true, true, true, true, true, true, 0, true, true, true);

    [Fact]
    public void UnifiedPlanDeduplicatesSourcesAndDoesNotPrepareUnusedFeatures()
    {
        var environment = Ready() with { WebViewAvailable = false, BrokerPayloadCurrent = false };
        var report = Report() with { Environment = environment };
        Assert.Equal(["install-webview"], UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.General));
        Assert.Contains("install-broker", UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.General | EnvironmentFeatureScope.LocalDesktop));
        Assert.DoesNotContain("enable-hyperv", UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.General));
    }

    [Fact]
    public void UnknownOrOldSnapshotDoesNotAuthorizeChangesOrPassVerification()
    {
        var report = Report() with { CheckedAt = DateTimeOffset.UtcNow.AddHours(-1), Environment = Ready() with { WebViewAvailable = false } };
        Assert.Empty(UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.General));
        var unknown = Report() with { Environment = Ready() with { ChildQueryError = 5, HyperVStateKnown = false } };
        Assert.False(UnifiedRepairPlan.IsSatisfied(unknown, "enable-child"));
        Assert.False(UnifiedRepairPlan.IsSatisfied(unknown, "enable-hyperv"));
        Assert.False(UnifiedRepairPlan.IsSatisfied(unknown, "unsupported-action"));
    }

    [Fact]
    public async Task FailedPrerequisiteSkipsDependentButAllowsUnrelatedAction()
    {
        var calls = new List<string>();
        var result = await EnvironmentRepairBatch.RunAsync(["install-broker", "enable-child", "install-webview"], action =>
        { calls.Add(action); return Task.FromResult(action == "install-broker" ? 5 : 0); }, CancellationToken.None);
        Assert.Equal(["install-broker", "install-webview"], calls);
        Assert.Contains(result.Attempts, step => step.Action == "enable-child" && step.BlockedBy == "install-broker");
    }

    [Fact]
    public void ProvenStoppedServiceCanBeStartedWithoutReinstallingHyperV()
    {
        var report = CompatibilityPolicy.Evaluate(Report().Facts with { VmmsState = "Stopped", ManagementReadSucceeded = false })
            with { Environment = Ready() };
        Assert.Equal(["start-hyperv-services"], UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.HyperV));
    }

    [Fact]
    public void UnusedHyperVUnknownDoesNotBlockBrowserRepair()
    {
        var report = CompatibilityPolicy.Evaluate(Report().Facts with { FeatureEnabled = null, ManagementAvailable = null, FeatureQueryError = 5 })
            with { Environment = Ready() with { WebViewAvailable = false, HyperVStateKnown = false } };
        Assert.Contains("install-webview", UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.General));
        Assert.Empty(UnifiedRepairPlan.Actions(report, EnvironmentFeatureScope.HyperV));
    }

    [Fact]
    public void UnsupportedEditionAndPendingRestartDoNotTriggerHyperVInstallation()
    {
        var report = Report() with { Environment = Ready() with { HyperVComponentsAvailable = false } };
        foreach (var facts in new[] { report.Facts with { Edition = "Core" }, report.Facts with { RestartRequired = true } })
            Assert.DoesNotContain("enable-hyperv", UnifiedRepairPlan.Actions(report with { Facts = facts }, EnvironmentFeatureScope.HyperV));
    }

    [Fact]
    public void HyperVUnknownIsVisibleWithoutOfferingComponentReinstallation()
    {
        var issues = WindowsEnvironmentHealth.Evaluate(Ready() with { HyperVComponentsAvailable = false, HyperVStateKnown = false });
        var hyperV = Assert.Single(issues, issue => issue.Id == "hyperv");
        Assert.False(hyperV.Ready); Assert.Null(hyperV.Action);
    }
}
