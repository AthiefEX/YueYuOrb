using FloatDesk.SessionAgent;
using FloatDesk.Core.Models;
using System.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class SessionIsolationPolicyTests
{
    [Theory]
    [InlineData(7u, 7u, 1u, true)]
    [InlineData(7u, 8u, 1u, false)]
    [InlineData(7u, 7u, 7u, false)]
    [InlineData(0u, 7u, 1u, false)]
    public void AllowsAutomationOnlyInTheBoundNonHostSession(
        uint actualSession,
        uint expectedSession,
        uint hostSession,
        bool expected)
    {
        Assert.Equal(
            expected,
            SessionIsolationPolicy.IsAutomationSessionAllowed(
                actualSession,
                expectedSession,
                hostSession));
    }

    [Fact]
    public async Task AutomationBackendRejectsInputWhenProcessIsOutsideBoundSession()
    {
        var hostSession = checked((uint)Process.GetCurrentProcess().SessionId);
        var expectedSession = hostSession == uint.MaxValue
            ? hostSession - 1
            : hostSession + 1;
        var backend = new WindowsSessionAutomationBackend(
            expectedSessionId: expectedSession,
            hostSessionId: hostSession);
        var command = new SessionCommand(
            Guid.NewGuid(),
            new SessionHandle(
                Guid.NewGuid(),
                Guid.NewGuid(),
                expectedSession,
                Guid.NewGuid(),
                true),
            SessionCommandKind.SendKeys,
            new Dictionary<string, string> { ["keys"] = "ENTER" },
            DateTimeOffset.UtcNow.AddMinutes(1));

        var result = await backend.SendKeysAsync(
            command,
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("InputSessionMismatch", result.ErrorCode);
    }
}
