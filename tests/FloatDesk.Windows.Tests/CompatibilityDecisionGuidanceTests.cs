using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class CompatibilityDecisionGuidanceTests
{
    [Fact]
    public void ConfirmAndSkipAreDistinctAndEvidenceChangeInvalidatesBoth()
    {
        var store = new CompatibilityRiskDecisionStore();
        var first = Report(new CompatibilityFinding("DeviceProblem", "显卡驱动", CompatibilitySeverity.Warning,
            "DISPLAY / 10", "核对驱动", RequiresAcknowledgement: true));
        Assert.Equal(CompatibilityRiskDecision.Pending, store.For(first));
        store.Set(first, CompatibilityRiskDecision.Skipped);
        Assert.Equal(CompatibilityRiskDecision.Skipped, store.For(first));
        Assert.False(store.AllowsInstallation(first));
        store.Set(first, CompatibilityRiskDecision.Confirmed);
        Assert.True(store.AllowsInstallation(first));
        var changed = Report(first.Findings[0] with { Evidence = "DISPLAY / 43" });
        Assert.Equal(CompatibilityRiskDecision.Pending, store.For(changed));
        Assert.False(store.AllowsInstallation(changed));
    }

    [Fact]
    public void AcknowledgementCannotOverrideInstallationBlocker()
    {
        var store = new CompatibilityRiskDecisionStore();
        var report = Report(new CompatibilityFinding("RecentBugcheck", "系统崩溃", CompatibilitySeverity.Warning,
            "1001", "检查停止代码", RequiresAcknowledgement: true),
            new CompatibilityFinding("UnsupportedWindows", "版本", CompatibilitySeverity.Blocker, "Home", "升级", BlocksInstallation: true));
        store.Set(report, CompatibilityRiskDecision.Confirmed);
        Assert.False(store.AllowsInstallation(report));
    }

    [Theory]
    [InlineData(10, "设备无法启动")]
    [InlineData(12, "资源不足")]
    [InlineData(14, "需要重启")]
    [InlineData(28, "缺少驱动")]
    [InlineData(31, "无法加入")]
    [InlineData(43, "报告故障")]
    public void DeviceGuidanceExplainsDocumentedCodeWithoutClaimingCause(int code, string phrase)
    {
        var guidance = CompatibilityGuidanceCatalog.ForDevice(code, "DISPLAY");
        Assert.Contains(phrase, guidance.Explanation, StringComparison.Ordinal);
        Assert.StartsWith("https://learn.microsoft.com/", guidance.SourceUrl, StringComparison.Ordinal);
        Assert.Contains("不能", guidance.Limitation, StringComparison.Ordinal);
    }

    [Fact]
    public void CrashAndManagementGuidanceHasRiskAndOfficialSource()
    {
        foreach (var code in new[] { "RecentBugcheck", "UnexpectedRestart", "HyperVManagementMissing", "RestartRequired" })
        {
            var guidance = CompatibilityGuidanceCatalog.ForCode(code);
            Assert.NotEmpty(guidance.RiskLevel);
            Assert.NotEmpty(guidance.PotentialImpact);
            Assert.StartsWith("https://learn.microsoft.com/", guidance.SourceUrl, StringComparison.Ordinal);
        }
    }

    private static CompatibilityReport Report(params CompatibilityFinding[] findings) =>
        new(DateTimeOffset.UtcNow, new CompatibilityFacts(), findings);
}
