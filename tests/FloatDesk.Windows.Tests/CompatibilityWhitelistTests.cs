using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class CompatibilityWhitelistTests
{
    [Fact]
    public void ConfirmedDeviceIsHiddenOnNextLoadAndRemovalRestoresIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuWhitelist-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = new CompatibilityFinding("DeviceProblem", "显卡异常", CompatibilitySeverity.Warning,
                "DISPLAY/10", "核对", RequiresAcknowledgement: true) { Identity = "device-a" };
            var replacement = first with { Identity = "device-b" };
            var store = new CompatibilityWhitelist(root);
            Assert.True(CompatibilityWhitelist.CanConfirm(first));
            store.Confirm(first);
            store.Save();
            var reopened = new CompatibilityWhitelist(root);
            Assert.True(reopened.IsConfirmed(first));
            Assert.False(reopened.IsConfirmed(replacement));
            Assert.Single(reopened.Items);
            reopened.Remove([reopened.Items[0].Id]);
            reopened.Save();
            Assert.False(new CompatibilityWhitelist(root).IsConfirmed(first));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("RecentBugcheck", CompatibilitySeverity.Warning)]
    [InlineData("UnexpectedRestart", CompatibilitySeverity.Warning)]
    [InlineData("EventsUnknown", CompatibilitySeverity.Unknown)]
    public void EveryAcknowledgementFindingCanBeConfirmed(string code, CompatibilitySeverity severity)
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuWhitelist-" + Guid.NewGuid().ToString("N"));
        var store = new CompatibilityWhitelist(root);
        var finding = new CompatibilityFinding(code, code, severity, "event", "inspect", RequiresAcknowledgement: true);
        Assert.True(CompatibilityWhitelist.CanConfirm(finding));
        store.Confirm(finding);
        Assert.True(store.IsConfirmed(finding));
    }

    [Fact]
    public void NewCrashEventInvalidatesEarlierConfirmationEvenWhenCountIsUnchanged()
    {
        var original = CompatibilityPolicy.Evaluate(ReadyWithCrash(new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero)));
        var changed = CompatibilityPolicy.Evaluate(ReadyWithCrash(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero)));
        var first = Assert.Single(original.Findings, f => f.Code == "RecentBugcheck");
        var second = Assert.Single(changed.Findings, f => f.Code == "RecentBugcheck");
        Assert.NotEqual(first.Identity, second.Identity);
        var root = Path.Combine(Path.GetTempPath(), "YueYuWhitelist-" + Guid.NewGuid().ToString("N"));
        var store = new CompatibilityWhitelist(root);
        store.Confirm(first);
        Assert.False(store.IsConfirmed(second));
    }

    private static CompatibilityFacts ReadyWithCrash(DateTimeOffset time) => new()
    {
        SupportedWindows = true, IsElevated = true, Edition = "Professional", FeatureEnabled = true,
        ManagementAvailable = true, HypervisorPresent = true, VmmsInstalled = true, VmmsState = "Running",
        EventQuerySucceeded = true, DriverQuerySucceeded = true, RecentBugchecks = 1,
        Events = [new(time, "Microsoft-Windows-WER-SystemErrorReporting", 1001, 0x9f)]
    };

    [Fact]
    public void CorruptLocalWhitelistCannotCrashDiagnosticsOrHideFindings()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuWhitelist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "compatibility-whitelist.json"), "[null]");
            var store = new CompatibilityWhitelist(root);
            Assert.Empty(store.Items);
        }
        finally { Directory.Delete(root, true); }
    }
}
