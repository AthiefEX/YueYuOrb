using FloatDesk.App;
using FloatDesk.App.DesktopSessions;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

public sealed class ProductOperationsTests
{
    [Fact]
    public void LatestIncidentRequiresExplicitHostTargetAndReadPermissionOnly()
    {
        Assert.Null(ProductOperationService.Validate(new("incident.latest", GlobalTaskTarget.Id)));
        Assert.NotNull(ProductOperationService.Validate(new("incident.latest", Guid.NewGuid())));
        Assert.True(ProductOperationService.IsReadOnly("incident.latest"));
    }
    [Fact]
    public async Task RevokedAuthorizationStopsQueuedOperationBeforeItRuns()
    {
        var release = new TaskCompletionSource<DesktopSessionControlResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var service = new ProductOperationService((_, _) => { Interlocked.Increment(ref calls); return release.Task; });
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        service.Submit(new("compatibility.scan", GlobalTaskTarget.Id), first);
        var allowed = true;
        service.Submit(new("compatibility.scan", GlobalTaskTarget.Id), second, () => allowed);
        allowed = false;
        release.SetResult(new(true, null, null, null, null, null, null, null, null));
        for (var attempt = 0; attempt < 100 && service.Status(second).RunOutcome == "Running"; attempt++) await Task.Delay(10);
        Assert.Equal(1, calls);
        Assert.Equal("ProductAuthorizationRevoked", service.Status(second).ErrorCode);
    }
    [Fact]
    public async Task ExecutorCanRecheckAuthorizationAfterItsReadOnlyScan()
    {
        var scanStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var continueScan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var changedSystem = false;
        using var service = new ProductOperationService((_, _) => throw new InvalidOperationException("unused"),
            async (_, authorized, _) =>
            {
                scanStarted.SetResult();
                await continueScan.Task;
                if (authorized is null || !authorized()) return DesktopSessionControlResponse.Fail("ProductAuthorizationRevoked", "撤权");
                changedSystem = true;
                return new DesktopSessionControlResponse(true, null, null, null, null, null, null, null, null);
            });
        var allowed = true;
        var id = Guid.NewGuid();
        service.Submit(new("environment.repair", GlobalTaskTarget.Id, "install-webview"), id, () => allowed);
        await scanStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        allowed = false;
        continueScan.SetResult();
        for (var attempt = 0; attempt < 100 && service.Status(id).RunOutcome == "Running"; attempt++) await Task.Delay(10);
        Assert.False(changedSystem);
        Assert.Equal("ProductAuthorizationRevoked", service.Status(id).ErrorCode);
    }
    [Fact]
    public async Task HostDiagnosticsCannotSilentlyOperateOnAGuest()
    {
        using var service = new ProductOperationService((_, _) => throw new InvalidOperationException("must not run"));
        var response = service.Submit(new("compatibility.scan", Guid.NewGuid()), Guid.NewGuid());
        Assert.False(response.Success);
        Assert.Equal("ProductScopeMismatch", response.ErrorCode);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task LongOperationReturnsJobAndActualFailureWithoutBlockingCaller()
    {
        var completion = new TaskCompletionSource<DesktopSessionControlResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = new ProductOperationService((_, _) => completion.Task);
        var id = Guid.NewGuid();
        var reply = service.Submit(new("compatibility.scan", GlobalTaskTarget.Id), id);
        Assert.True(reply.Success); Assert.Equal("Running", reply.RunOutcome);
        Assert.Equal(id, reply.RunId);
        completion.SetResult(DesktopSessionControlResponse.Fail("FixtureFailure", "fixture"));
        for (var attempt = 0; attempt < 100 && service.Status(id).RunOutcome == "Running"; attempt++) await Task.Delay(10);
        Assert.False(service.Status(id).Success);
        Assert.Equal("FixtureFailure", service.Status(id).ErrorCode);
        Assert.Equal("Failed", service.Status(id).RunOutcome);
    }

    [Theory]
    [InlineData("shell.execute")]
    [InlineData("restart.host")]
    [InlineData("repair.arbitrary")]
    public void UnsupportedCommandsNeverReachExecutor(string action)
    {
        using var service = new ProductOperationService((_, _) => throw new InvalidOperationException("must not run"));
        Assert.False(service.Submit(new(action, GlobalTaskTarget.Id), Guid.NewGuid()).Success);
    }
}
