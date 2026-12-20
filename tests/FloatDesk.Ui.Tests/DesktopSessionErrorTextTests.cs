using FloatDesk.App.DesktopSessions;

namespace FloatDesk.Ui.Tests;

/// <summary>
/// Every code a desktop-session backend can raise reaches the settings page as a message, so each one
/// has to be a sentence the user can act on. The reported failure was
/// "桌面环境启动失败：Child session existence query failed." — English, no cause, no next step.
/// </summary>
public sealed class DesktopSessionErrorTextTests
{
    [Theory]
    [InlineData("ChildSessionsDisabled", "重启")]
    [InlineData("ChildSessionsUnavailable", "Windows 10")]
    [InlineData("ChildSessionStateUnavailable", "管理员")]
    [InlineData("ManagedOnlyUnsupported", "策略")]
    [InlineData("UnsupportedBackend", "后端")]
    public void KnownCodesBecomeActionableChinese(string code, string expected)
    {
        var text = DesktopSessionErrorText.Describe(code);

        Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.DoesNotContain(code, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingCodeSaysSoInsteadOfShowingNothing()
    {
        var text = DesktopSessionErrorText.Describe(null);

        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("失败", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownCodeIsPassedThroughSoItCanStillBeReported()
    {
        Assert.Equal("SomeFutureCode", DesktopSessionErrorText.Describe("SomeFutureCode"));
    }
}
