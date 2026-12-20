using FloatDesk.Windows.DesktopSessions;
using System.Security.Cryptography;

namespace FloatDesk.Windows.Tests;

public sealed class SessionBrokerProtocolTests
{
    [Fact]
    public async Task ProbeFailureRetainsNativeErrorAndSessionFactsAcrossBrokerPipe()
    {
        var pipeName = "YueYuOrb.Broker.ProbeFacts." + Guid.NewGuid().ToString("N");
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = new SessionBrokerServer(new ProbeFailureLauncher(), pipeName).RunAsync(cancel.Token);
        try
        {
            var error = await Assert.ThrowsAsync<DesktopSessionOperationException>(() =>
                new SessionBrokerClient(pipeName).LaunchAsync(Guid.NewGuid(), Guid.NewGuid(), 7, cancel.Token));
            Assert.Equal("ParentProbeQueryFailed", error.Code); Assert.Equal(5, error.NativeErrorCode);
            Assert.Equal(7u, error.RequestedSessionId); Assert.False(error.ParentProbe!.Present);
        }
        finally { cancel.Cancel(); try { await server; } catch (OperationCanceledException) { } }
    }
    private sealed class ProbeFailureLauncher : ISessionBrokerAgentLauncher
    {
        public Task<SessionBrokerResponse> LaunchAsync(SessionBrokerRequest request, SessionPeerIdentity caller, CancellationToken cancellationToken) =>
            throw new DesktopSessionOperationException("ParentProbeQueryFailed", "BrokerParentProbe", "ParentProbeQueryFailed", 5)
            { RequestedSessionId = request.WindowsSessionId, ParentProbe = new(caller.SessionId, false, uint.MaxValue, 5) };
    }

    [Fact]
    public async Task Win32LaunchFailureReturnsCodeAndServerAcceptsNextRequest()
    {
        var pipeName = "YueYuOrb.Broker.Win32." + Guid.NewGuid().ToString("N");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = new SessionBrokerServer(new Win32FailureLauncher(), pipeName).RunAsync(cancellation.Token);
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    new SessionBrokerClient(pipeName).LaunchAsync(
                        Guid.NewGuid(), Guid.NewGuid(), 7, cancellation.Token));
                Assert.Equal("BrokerWin32Error:1314", exception.Message);
                Assert.False(serverTask.IsCompleted);
            }
        }
        finally
        {
            cancellation.Cancel();
            try { await serverTask; }
            catch (OperationCanceledException) { }
        }
    }

    private sealed class Win32FailureLauncher : ISessionBrokerAgentLauncher
    {
        public Task<SessionBrokerResponse> LaunchAsync(
            SessionBrokerRequest request, SessionPeerIdentity caller, CancellationToken cancellationToken) =>
            throw new System.ComponentModel.Win32Exception(1314);
    }

    [Fact]
    public async Task ClientReceivesBoundBootstrapAndNeverUsesCommandLineSecret()
    {
        var pipeName = "YueYuOrb.SessionBroker.Tests." +
            Guid.NewGuid().ToString("N");
        var environmentId = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var loginInstanceId = Guid.NewGuid();
        var processStarted = DateTimeOffset.UtcNow.AddMinutes(-1);
        var secret = RandomNumberGenerator.GetBytes(32);
        var expectedSecret = secret.ToArray();
        var launcher = new RecordingLauncher(new SessionBrokerResponse(
            SessionBrokerProtocol.CurrentVersion,
            true,
            loginInstanceId,
            "S-1-5-21-1",
            1234,
            processStarted,
            secret,
            null));
        var server = new SessionBrokerServer(launcher, pipeName);
        using var cancellation = new CancellationTokenSource(
            TimeSpan.FromSeconds(10));
        var serverTask = server.RunAsync(cancellation.Token);
        try
        {
            var client = new SessionBrokerClient(pipeName);
            var bootstrap = await client.LaunchAsync(
                environmentId,
                generation,
                7,
                cancellation.Token);

            Assert.Equal(loginInstanceId, bootstrap.LoginInstanceId);
            Assert.Equal("S-1-5-21-1", bootstrap.UserSid);
            Assert.Equal(1234u, bootstrap.ProcessId);
            Assert.Equal(expectedSecret, bootstrap.BootstrapSecret);
            Assert.NotNull(launcher.LastRequest);
            Assert.Equal(environmentId, launcher.LastRequest.EnvironmentId);
            Assert.Equal(generation, launcher.LastRequest.Generation);
            Assert.Equal(7u, launcher.LastRequest.WindowsSessionId);
        }
        finally
        {
            cancellation.Cancel();
            try
            {
                await serverTask;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    [Fact]
    public async Task AgentManifestMismatchIsRejectedBeforePrivilegedLaunch()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "YueYuOrb.Broker.Tests." + Guid.NewGuid().ToString("N"));
        var brokerDirectory = Path.Combine(root, "broker");
        var agentDirectory = Path.Combine(root, "agent");
        Directory.CreateDirectory(brokerDirectory);
        Directory.CreateDirectory(agentDirectory);
        var agentPath = Path.Combine(
            agentDirectory,
            "YueYuOrb.SessionAgent.exe");
        try
        {
            await File.WriteAllTextAsync(agentPath, "test-agent");
            await File.WriteAllTextAsync(
                agentPath + ".sha256",
                new string('0', 64));
            var launcher = new WindowsChildSessionAgentLauncher(
                brokerDirectory,
                agentPath);
            var request = new SessionBrokerRequest(
                SessionBrokerProtocol.CurrentVersion,
                Guid.NewGuid(),
                Guid.NewGuid(),
                2);
            var caller = new SessionPeerIdentity(
                100,
                1,
                "S-1-5-21-1");

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => launcher.LaunchAsync(
                    request,
                    caller,
                    CancellationToken.None));

            Assert.Equal(
                "SessionAgentManifestMismatch",
                exception.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class RecordingLauncher(
        SessionBrokerResponse response) : ISessionBrokerAgentLauncher
    {
        public SessionBrokerRequest? LastRequest { get; private set; }

        public Task<SessionBrokerResponse> LaunchAsync(
            SessionBrokerRequest request,
            SessionPeerIdentity caller,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(response);
        }
    }
}
