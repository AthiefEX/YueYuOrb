using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class FunctionFailureCatalogTests
{
    [Theory]
    [InlineData("BrokerChildSessionMismatch", "会话身份")]
    [InlineData("HyperVGuestAgentNotPaired", "来宾 Agent")]
    [InlineData("GuestOperationFailed", "来宾认证")]
    [InlineData("0x800f081f", "组件源")]
    [InlineData("HyperVSwitchRequired", "虚拟网络")]
    public void SpecificFailureHasStageAndEvidenceWithoutBlindReinstallation(string code, string stage)
    {
        var guidance = FunctionFailureCatalog.Find(code)!;
        Assert.Contains(stage, guidance.Stage);
        Assert.NotEmpty(guidance.EvidenceNeeded); Assert.StartsWith("https://learn.microsoft.com/", guidance.SourceUrl);
        Assert.Null(guidance.AutomaticAction);
    }
}
