using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class RepairTransactionTests
{
    [Fact]
    public async Task TwoCoordinatorsDoNotRunDifferentSystemRepairsConcurrently()
    {
        using var first = new RepairTransaction();
        using var second = new RepairTransaction();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = false;
        var active = first.ExecuteAsync(Guid.NewGuid(), "install-webview", () => true,
            async _ => { entered.SetResult(); await release.Task; return 0; },
            _ => Task.FromResult(true), CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var queued = second.ExecuteAsync(Guid.NewGuid(), "install-broker", () => true,
            _ => { secondStarted = true; return Task.FromResult(0); },
            _ => Task.FromResult(true), CancellationToken.None);
        try
        {
            await Task.Delay(100);
            Assert.False(secondStarted);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(RepairOutcome.Solved, await active);
        Assert.Equal(RepairOutcome.Solved, await queued);
    }
    [Fact]
    public async Task SecondCoordinatorDoesNotReplayJournalWrittenAfterItsConstruction()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuRepairJournal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var first = new RepairTransaction(root);
            using var second = new RepairTransaction(root);
            var id = Guid.NewGuid();
            Assert.Equal(RepairOutcome.Solved, await first.ExecuteAsync(id, "install-broker", () => true,
                _ => Task.FromResult(0), _ => Task.FromResult(true), CancellationToken.None));
            var replayed = false;
            Assert.Equal(RepairOutcome.Unverified, await second.ExecuteAsync(id, "install-broker", () => true,
                _ => { replayed = true; return Task.FromResult(0); }, _ => Task.FromResult(true), CancellationToken.None));
            Assert.False(replayed);
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task SuccessfulCommandWithFailedReadbackIsNotSolvedAndDuplicateDoesNotRunAgain()
    {
        var calls = 0;
        var engine = new RepairTransaction();
        var id = Guid.NewGuid();
        var first = await engine.ExecuteAsync(id, "install-webview", () => true,
            _ => { calls++; return Task.FromResult(0); }, _ => Task.FromResult(false), CancellationToken.None);
        var duplicate = await engine.ExecuteAsync(id, "install-webview", () => true,
            _ => { calls++; return Task.FromResult(0); }, _ => Task.FromResult(true), CancellationToken.None);
        Assert.Equal(RepairOutcome.Unverified, first);
        Assert.Equal(first, duplicate);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RevokedAuthorizationStopsBeforeMutation()
    {
        var engine = new RepairTransaction();
        var called = false;
        var outcome = await engine.ExecuteAsync(Guid.NewGuid(), "install-webview", () => false,
            _ => { called = true; return Task.FromResult(0); }, _ => Task.FromResult(true), CancellationToken.None);
        Assert.Equal(RepairOutcome.Denied, outcome);
        Assert.False(called);
    }
    [Fact]
    public async Task CancelledWindowsElevationIsReportedAsCancellation()
    {
        using var engine = new RepairTransaction();
        var result = await engine.ExecuteAsync(Guid.NewGuid(), "install-broker", () => true,
            _ => throw new System.ComponentModel.Win32Exception(1223),
            _ => Task.FromResult(true), CancellationToken.None);
        Assert.Equal(RepairOutcome.Cancelled, result);
    }

    [Fact]
    public async Task RestartDoesNotReplayCompletedSystemMutation()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuRepairJournal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var id = Guid.NewGuid();
            using (var first = new RepairTransaction(root))
                Assert.Equal(RepairOutcome.Solved, await first.ExecuteAsync(id, "install-broker", () => true,
                    _ => Task.FromResult(0), _ => Task.FromResult(true), CancellationToken.None));
            var calls = 0;
            using var restarted = new RepairTransaction(root);
            var result = await restarted.ExecuteAsync(id, "install-broker", () => true,
                _ => { calls++; return Task.FromResult(0); }, _ => Task.FromResult(true), CancellationToken.None);
            Assert.Equal(RepairOutcome.Unverified, result);
            Assert.Equal(0, calls);
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task PersistentJournalIsBounded()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuRepairJournal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var engine = new RepairTransaction(root);
            for (var index = 0; index < 35; index++)
                _ = await engine.ExecuteAsync(Guid.NewGuid(), "install-broker", () => true,
                    _ => Task.FromResult(0), _ => Task.FromResult(true), CancellationToken.None);
            Assert.InRange(Directory.EnumerateFiles(root, "*.json").Count(), 1, 32);
        }
        finally { Directory.Delete(root, true); }
    }
}
