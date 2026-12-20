using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class CompatibilityPolicyTests
{
    [Fact]
    public void KnownMissingModuleDoesNotCreateAnUnrepairableReadFailureDuringFirstSetup()
    {
        var report = CompatibilityPolicy.Evaluate(new CompatibilityFacts
        { SupportedWindows = true, Edition = "Professional", IsElevated = true, FeatureEnabled = false,
            ManagementAvailable = false, ManagementReadSucceeded = false, HypervisorPresent = false,
            FirmwareVirtualization = true, ServicesQuerySucceeded = true });
        Assert.DoesNotContain(report.Findings, finding => finding.Code == "ManagementReadFailed");
        Assert.All(report.Findings.Where(finding => finding.BlocksInstallation), finding => Assert.Equal("enable-hyperv", finding.RepairAction));
    }
    [Fact]
    public void DeniedQueriesAreUnknownAndNeverProduceReinstallAdvice()
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with { IsElevated = false, FeatureEnabled = null, FeatureQueryError = 5 });
        Assert.Contains(report.Findings, f => f.Code == "AdministratorRequired" && f.BlocksInstallation);
        Assert.Contains(report.Findings, f => f.Code == "HyperVFeatureUnknown" && f.Severity == CompatibilitySeverity.Unknown);
        Assert.DoesNotContain(report.Findings, f => f.RepairAction == "enable-hyperv");
    }
    [Fact]
    public void StoppedDemandServiceAndVirtualizedCpuFlagsDoNotMeanBrokenEnvironment()
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with { IsVirtualMachine = true, FirmwareVirtualization = false, BrokerServiceState = "Stopped" });
        Assert.DoesNotContain(report.Findings, f => f.Code is "FirmwareVirtualizationDisabled" or "BrokerMissing");
        Assert.False(report.InstallationBlocked);
    }
    [Fact]
    public void CrashAndThirdPartyDriversAreEvidenceNotProvenConflict()
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with
        { RecentBugchecks = 1, AntiCheatDetected = true, DeviceProblems = [new("MEDIA", 10)] });
        Assert.True(report.RequiresAcknowledgement);
        Assert.Contains(report.Findings, f => f.Code == "RecentBugcheck" && f.Severity == CompatibilitySeverity.Warning);
        Assert.DoesNotContain(report.Findings, f => f.Code.Contains("ConfirmedConflict", StringComparison.Ordinal));
    }
    [Fact]
    public void UnknownClassMissingDriversAreGroupedAndDoNotRequireRepeatedConfirmation()
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with
        { DeviceProblems = [new("", 28), new("", 28)], AntiCheatDetected = true });
        var device = Assert.Single(report.Findings, f => f.Code == "DeviceProblem");
        Assert.Contains("2", device.Evidence, StringComparison.Ordinal);
        Assert.False(device.RequiresAcknowledgement);
        Assert.False(report.RequiresAcknowledgement);
        Assert.False(report.InstallationBlocked);
        Assert.False(RepairRuleCatalog.BlocksAutomaticBatch(report));
        Assert.Contains(report.Findings, f => f.Code == "AntiCheatPresent" && !f.RequiresAcknowledgement);
    }
    [Theory]
    [InlineData("NET", 28)]
    [InlineData("DISPLAY", 10)]
    [InlineData("", 31)]
    public void ImportantDeviceFailuresStillRequireConfirmation(string deviceClass, int errorCode)
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with
        { DeviceProblems = [new(deviceClass, errorCode)] });
        Assert.Contains(report.Findings, f => f.Code == "DeviceProblem" && f.RequiresAcknowledgement);
    }
    [Fact]
    public void PendingRestartBlocksInstallationAndDoesNotLoopInstallation()
    {
        var report = CompatibilityPolicy.Evaluate(Ready() with { RestartRequired = true });
        Assert.True(report.InstallationBlocked);
        Assert.DoesNotContain(report.Findings, f => f.RepairAction == "enable-hyperv");
    }
    private static CompatibilityFacts Ready() => new()
    { IsElevated = true, SupportedWindows = true, Edition = "Professional", FeatureEnabled = true,
        ManagementAvailable = true, HypervisorPresent = true, VmmsInstalled = true, VmmsState = "Running", FirmwareVirtualization = true,
        EventQuerySucceeded = true, DriverQuerySucceeded = true };
}
