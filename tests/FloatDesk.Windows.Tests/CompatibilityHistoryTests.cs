using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class CompatibilityHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "YueYuCompatibility-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ReopeningRetainsVerifiedEvidenceButNewUnknownReportRemainsUnknown()
    {
        var report = CompatibilityPolicy.Evaluate(new CompatibilityFacts { IsElevated = true, BootEpochMinutes = 100 });
        new CompatibilityHistory(_root).Save(report, "enable-child", true);
        var reopened = new CompatibilityHistory(_root);
        Assert.True(Assert.Single(reopened.Read().Repairs).Verified);
        var unknown = CompatibilityPolicy.Evaluate(report.Facts with { FeatureEnabled = null, BootEpochMinutes = 200 });
        reopened.Save(unknown);
        var state = new CompatibilityHistory(_root).Read();
        Assert.Null(state.LastReport!.Facts.FeatureEnabled);
        Assert.True(state.LastReport.InstallationBlocked);
        Assert.Equal(100, Assert.Single(state.Repairs).BootEpochMinutes);
    }

    [Fact]
    public void UnsupportedActionCannotBecomePersistedRepairEvidence()
    {
        var history = new CompatibilityHistory(_root);
        Assert.Throws<ArgumentException>(() => history.Save(CompatibilityPolicy.Evaluate(new()), "arbitrary-action", true));
    }

    [Fact]
    public void InvalidNullReportCollectionsAreDiscarded()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "compatibility-history.json"),
            "{\"Version\":1,\"Repairs\":[],\"LastReport\":{\"Facts\":null,\"Findings\":null}}");
        Assert.Null(new CompatibilityHistory(_root).Read().LastReport);
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
