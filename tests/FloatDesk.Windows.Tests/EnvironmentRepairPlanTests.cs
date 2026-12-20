using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class EnvironmentRepairPlanTests
{
    [Fact]
    public void GuestOperationFailureDoesNotReinstallHostHyperV()
    {
        var facts = new WindowsEnvironmentFacts(true, true, true, true, true, true, true, 0, true, true, true)
        { HyperVComponentsAvailable = false };
        var issues = EnvironmentRepairPlan.ForFailure(facts, EnvironmentFeatureScope.HyperV, "GuestOperationFailed");
        Assert.DoesNotContain(issues, issue => issue.Action == "enable-hyperv");
        Assert.Contains(issues, issue => issue.Id == "hyperv-guest-operation");
    }
    [Fact]
    public void LegacyVirtualMachineOnlyConfigurationDoesNotRequireLocalChildDependencies()
    {
        var settings = FloatDesk.Core.Models.AppSettings.CreateDefault();
        var vm = FloatDesk.Core.Models.EnvironmentProfile.CreateDefault() with { Id = Guid.NewGuid(), Backend = FloatDesk.Core.Models.DesktopSessionBackendKind.HyperV };
        settings = settings with { DesktopSessions = settings.DesktopSessions with { Enabled = true, Environments = [vm] } };
        var scope = EnvironmentRepairPlan.ForSettings(settings);
        Assert.True(scope.HasFlag(EnvironmentFeatureScope.HyperV));
        Assert.False(scope.HasFlag(EnvironmentFeatureScope.LocalDesktop));
    }

    [Fact]
    public void BrowserFailureOnlyOffersRelatedRepairAndExplainsUnsupportedSessionWithoutBypass()
    {
        var facts = new WindowsEnvironmentFacts(true, true, true, true, true, true, true, 0, true, true, true);
        var issues = EnvironmentRepairPlan.ForFailure(facts, EnvironmentFeatureScope.Browser, "COMException");
        Assert.Empty(EnvironmentRepairPlan.Actions(issues));
        issues = EnvironmentRepairPlan.ForFailure(facts, EnvironmentFeatureScope.LocalDesktop, "BrokerCallerNotActiveConsole");
        Assert.Empty(EnvironmentRepairPlan.Actions(issues));
        Assert.Contains("物理控制台", Assert.Single(issues).Detail);
        Assert.Empty(EnvironmentRepairPlan.ForFailure(facts, EnvironmentFeatureScope.LocalDesktop, "TaskInvalid"));
    }

    [Fact]
    public void BrokerMismatchExplainsIdentityEvidenceAndOnlyRepairsProvenOutdatedPayload()
    {
        var ready = new WindowsEnvironmentFacts(true, true, true, true, true, true, true, 0, true, true, true);
        var unknown = EnvironmentRepairPlan.ForFailure(ready, EnvironmentFeatureScope.LocalDesktop, "BrokerChildSessionMismatch");
        Assert.Contains(unknown, issue => issue.Id == "broker-child-mismatch" && issue.Action is null);
        var oldPayload = EnvironmentRepairPlan.ForFailure(ready with { BrokerPayloadCurrent = false }, EnvironmentFeatureScope.LocalDesktop, "BrokerChildSessionMismatch");
        Assert.Contains(oldPayload, issue => issue.Action == "install-broker");
    }
    [Theory]
    [InlineData("ChildSessionQueryFailed", EnvironmentFeatureScope.LocalDesktop, "child-session-query")]
    [InlineData("HyperVGuestAgentNotPaired", EnvironmentFeatureScope.HyperV, "hyperv-agent-pairing")]
    [InlineData("HyperVSwitchRequired", EnvironmentFeatureScope.HyperV, "hyperv-switch")]
    public void KnownFailuresHaveSpecificDiagnosticWithoutBlindSystemRepair(string code, EnvironmentFeatureScope scope, string issueId)
    {
        var facts = new WindowsEnvironmentFacts(true, true, true, true, true, true, true, 0, true, true, true);
        var issues = EnvironmentRepairPlan.ForFailure(facts, scope, code);
        Assert.Contains(issues, issue => issue.Id == issueId && issue.Action is null);
    }
    [Theory]
    [InlineData("HyperVGuestAgentNotPaired")]
    [InlineData("HyperVSwitchRequired")]
    public void GuestAndSwitchFailuresDoNotReinstallHostComponents(string code)
    {
        var facts = new WindowsEnvironmentFacts(true, true, true, true, true, true, true, 0, true, true, true)
        { HyperVComponentsAvailable = false };
        Assert.DoesNotContain(EnvironmentRepairPlan.ForFailure(facts, EnvironmentFeatureScope.HyperV, code), item => item.Action == "enable-hyperv");
    }

    [Fact]
    public void UnusedSessionDependenciesAndAnimationPreferencesAreNotInstalledByBatchRepair()
    {
        var facts = new WindowsEnvironmentFacts(true, false, true, true, true, false, false, 0, false, true, false);
        var plan = EnvironmentRepairPlan.ForScope(facts, EnvironmentFeatureScope.General);
        Assert.Equal("install-webview", Assert.Single(EnvironmentRepairPlan.Actions(plan)));
        Assert.DoesNotContain(plan, item => item.Id == "animations");
        var local = EnvironmentRepairPlan.ForScope(facts, EnvironmentFeatureScope.LocalDesktop);
        Assert.Contains("install-broker", EnvironmentRepairPlan.Actions(local));
        Assert.Contains("repair-terminal", EnvironmentRepairPlan.Actions(local));
        Assert.DoesNotContain("install-webview", EnvironmentRepairPlan.Actions(local));
    }

    [Fact]
    public async Task BatchStopsAfterRestartRequirementOrCancelledElevation()
    {
        var calls = new List<string>();
        var result = await EnvironmentRepairBatch.RunAsync(["install-webview", "install-broker"], action =>
        { calls.Add(action); return Task.FromResult(3010); }, CancellationToken.None);
        Assert.True(result.RestartRequired); Assert.Single(calls);
        calls.Clear();
        result = await EnvironmentRepairBatch.RunAsync(["install-webview", "install-broker"], action =>
        { calls.Add(action); throw new System.ComponentModel.Win32Exception(1223); }, CancellationToken.None);
        Assert.True(result.Cancelled); Assert.Single(calls);
    }
    [Fact]
    public async Task FailedIndependentRepairContinuesToNextAction()
    {
        var calls = new List<string>();
        var result = await EnvironmentRepairBatch.RunAsync(["install-webview", "install-broker"], action =>
        { calls.Add(action); return Task.FromResult(5); }, CancellationToken.None);
        Assert.Equal(["install-webview", "install-broker"], calls);
        Assert.Equal([5, 5], result.ExitCodes);
    }
}
