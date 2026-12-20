using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class ParentChildSessionProbeTests
{
    [Fact]
    public async Task RealAgentReturnsVersionedFactsWithoutCreatingASession()
    {
        var pipeName = "YueYuOrb.ParentProbe." + Guid.NewGuid().ToString("N");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        await using var pipe = new System.IO.Pipes.NamedPipeServerStream(pipeName, System.IO.Pipes.PipeDirection.In, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(FloatDesk.SessionAgent.SessionAgentOptions).Assembly.Location);
        start.ArgumentList.Add("--probe-child-v2"); start.ArgumentList.Add(pipeName);
        using var child = System.Diagnostics.Process.Start(start)!;
        try
        {
            await pipe.WaitForConnectionAsync(timeout.Token);
            var bytes = new byte[ParentChildSessionProbe.FrameSize];
            await pipe.ReadExactlyAsync(bytes, timeout.Token);
            var result = ParentChildSessionProbe.Decode(bytes);
            using var current = System.Diagnostics.Process.GetCurrentProcess();
            Assert.Equal((uint)current.SessionId, result.ParentSessionId);
            await child.WaitForExitAsync(timeout.Token); Assert.Equal(0, child.ExitCode);
        }
        finally { if (!child.HasExited) child.Kill(); }
    }
    [Fact]
    public void DuplicatedProbeTokenHasSameUserAsAuthenticatedCallerAndRejectsReusedPid()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var caller = new SessionPeerIdentity((uint)process.Id, (uint)process.SessionId, identity.User!.Value, process.StartTime.ToUniversalTime());
        using var token = WindowsChildSessionAgentLauncher.DuplicateParentProbeToken(caller);
        using var duplicate = new System.Security.Principal.WindowsIdentity(token.DangerousGetHandle());
        Assert.Equal(identity.User, duplicate.User);
        var auth = typeof(WindowsChildSessionAgentLauncher).GetMethod("GetAuthenticationId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Assert.True(Equals(auth.Invoke(null, [identity.AccessToken]), auth.Invoke(null, [token])));
        var error = Assert.Throws<InvalidOperationException>(() => WindowsChildSessionAgentLauncher.DuplicateParentProbeToken(caller with { ProcessStartedAtUtc = caller.ProcessStartedAtUtc.AddSeconds(-1) }));
        Assert.Equal("ParentProbeCallerReused", error.Message);
        Assert.Throws<InvalidOperationException>(() => WindowsChildSessionAgentLauncher.DuplicateParentProbeToken(caller with { SessionId = caller.SessionId + 1 }));
    }

    [Fact]
    public void ProtocolRetainsQueryFailureInsteadOfCallingItAMismatch()
    {
        var result = new ParentChildSessionProbeResult(1, false, uint.MaxValue, 5);
        Assert.Equal(result, ParentChildSessionProbe.Decode(ParentChildSessionProbe.Encode(result)));
        var error = Assert.Throws<DesktopSessionOperationException>(() => ParentChildSessionProbe.Validate(result, 1, 2));
        Assert.Equal("ParentProbeQueryFailed", error.Code); Assert.Equal(5, error.NativeErrorCode);
    }

    [Fact]
    public void KnownDifferentChildAndWrongParentRemainRejected()
    {
        var error = Assert.Throws<DesktopSessionOperationException>(() => ParentChildSessionProbe.Validate(new(1, true, 3, 0), 1, 2));
        Assert.Equal("BrokerChildSessionMismatch", error.Code);
        Assert.Throws<DesktopSessionOperationException>(() => ParentChildSessionProbe.Validate(new(4, true, 2, 0), 1, 2));
        ParentChildSessionProbe.Validate(new(1, true, 2, 0), 1, 2);
    }

    [Fact]
    public void LegacyAndMalformedFramesCannotSupplyOwnershipEvidence()
    {
        Assert.Throws<InvalidOperationException>(() => ParentChildSessionProbe.Decode(new byte[4]));
        Assert.Throws<InvalidOperationException>(() => ParentChildSessionProbe.Decode(new byte[20]));
    }
}
