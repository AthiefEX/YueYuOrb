using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class RepairRuleTests
{
    [Theory]
    [InlineData(RepairFactState.Unknown)]
    [InlineData(RepairFactState.NotApplicable)]
    [InlineData(RepairFactState.Healthy)]
    public void UnknownOrUnconfirmedEvidenceCannotAuthorizeRepair(RepairFactState state)
    {
        var rules = RepairRuleCatalog.Match([new("browser.webview.runtimeMissing", state, "host", DateTimeOffset.UtcNow)], "host");
        Assert.DoesNotContain(rules, rule => rule.ActionId == "install-webview");
    }

    [Fact]
    public void ConfirmedMissingRuntimeCanProposeFixedAction()
    {
        var rules = RepairRuleCatalog.Match([new("browser.webview.runtimeMissing", RepairFactState.Fault, "host", DateTimeOffset.UtcNow)], "host");
        Assert.Contains(rules, rule => rule.ActionId == "install-webview" && rule.Confidence == RepairConfidence.Confirmed);
    }

    [Fact]
    public void AnotherTargetCannotAuthorizeHostRepair()
    {
        var rules = RepairRuleCatalog.Match([new("browser.webview.runtimeMissing", RepairFactState.Fault, "guest:123", DateTimeOffset.UtcNow)], "host");
        Assert.DoesNotContain(rules, rule => rule.ActionId is not null);
    }

    [Fact]
    public void ContradictoryOrStaleEvidenceCannotAuthorizeRepair()
    {
        var old = DateTimeOffset.UtcNow.AddHours(-1);
        Assert.DoesNotContain(RepairRuleCatalog.Match([new("browser.webview.runtimeMissing", RepairFactState.Fault, "host", old)], "host"),
            finding => finding.ActionId is not null);
        Assert.DoesNotContain(RepairRuleCatalog.Match([
            new("browser.webview.runtimeMissing", RepairFactState.Fault, "host", DateTimeOffset.UtcNow),
            new("browser.webview.runtimeMissing", RepairFactState.Healthy, "host", DateTimeOffset.UtcNow)], "host"),
            finding => finding.ActionId is not null);
    }

    [Fact]
    public void CompatibilityUnknownAndRecentCrashCannotTriggerAutomaticHyperVInstall()
    {
        var report = CompatibilityPolicy.Evaluate(new CompatibilityFacts
        { SupportedWindows = true, IsElevated = true, FeatureEnabled = null, FeatureQueryError = 5,
            ManagementAvailable = null, RecentBugchecks = 1 });
        var decisions = RepairRuleCatalog.FromCompatibility(report);
        Assert.DoesNotContain(decisions, decision => decision.ActionId == "enable-hyperv");
    }
    [Fact]
    public void RecentSystemCrashBlocksUnifiedBatchRepair()
    {
        var report = CompatibilityPolicy.Evaluate(new CompatibilityFacts
        { SupportedWindows = true, IsElevated = true, FeatureEnabled = true, RecentBugchecks = 1 });
        Assert.True(RepairRuleCatalog.BlocksAutomaticBatch(report));
    }
    [Fact]
    public void ExplicitCrashAcknowledgementAllowsKnownRepairsButNotUnknownEvidence()
    {
        var facts = new CompatibilityFacts
        {
            SupportedWindows = true, IsElevated = true, Edition = "Professional", FeatureEnabled = false,
            ManagementAvailable = false, HypervisorPresent = false, FirmwareVirtualization = true,
            RecentBugchecks = 1, EventQuerySucceeded = true, DriverQuerySucceeded = true
        };
        var report = CompatibilityPolicy.Evaluate(facts);
        var root = Path.Combine(Path.GetTempPath(), "YueYuWhitelist-" + Guid.NewGuid().ToString("N"));
        var whitelist = new CompatibilityWhitelist(root);
        whitelist.Confirm(Assert.Single(report.Findings, f => f.Code == "RecentBugcheck"));
        Assert.False(RepairRuleCatalog.BlocksAutomaticBatch(report, whitelist.IsConfirmed));
        Assert.Contains(RepairRuleCatalog.FromCompatibility(report, EnvironmentFeatureScope.HyperV, whitelist.IsConfirmed),
            f => f.ActionId == "enable-hyperv");
        var unknown = CompatibilityPolicy.Evaluate(facts with { FeatureEnabled = null, FeatureQueryError = 5 });
        Assert.DoesNotContain(RepairRuleCatalog.FromCompatibility(unknown, EnvironmentFeatureScope.HyperV, whitelist.IsConfirmed),
            f => f.FactKey == "HyperVFeatureUnknown" && f.ActionId is not null);
    }
    [Fact]
    public void DisabledHyperVIsNotPreparedByGeneralDiagnostics()
    {
        var report = CompatibilityPolicy.Evaluate(new CompatibilityFacts
        { SupportedWindows = true, IsElevated = true, FeatureEnabled = false, ManagementAvailable = true,
            HypervisorPresent = false, FirmwareVirtualization = true, EventQuerySucceeded = true,
            DriverQuerySucceeded = true, HardwareQuerySucceeded = true });
        Assert.Contains(RepairRuleCatalog.FromCompatibility(report), item => item.ActionId == "enable-hyperv");
        Assert.DoesNotContain(RepairRuleCatalog.FromCompatibility(report, EnvironmentFeatureScope.General),
            item => item.ActionId == "enable-hyperv");
    }

    [Fact]
    public void FailedChildSessionQueryProducesUnknownFact()
    {
        var environment = new WindowsEnvironmentFacts(true, true, true, true, true, false, true, 5, true, true, true);
        var facts = RepairSnapshotCollector.FromEnvironment(environment, DateTimeOffset.UtcNow);
        Assert.Contains(facts, fact => fact.Key == "local.child-session" && fact.State == RepairFactState.Unknown);
    }
}
