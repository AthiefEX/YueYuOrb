using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class RepairContinuationTests
{
    [Fact]
    public void PendingRestartIsNotReplayedAndOnlyReadbackCanVerifyIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuRepairResume-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RepairContinuationStore(root);
            store.SavePending("1.4.test", 100, 9, ["enable-hyperv"]);
            var reads = 0;
            Assert.Equal("AwaitingRestart", store.Reconcile("1.4.test", 100, 9, _ => { reads++; return true; })!.State);
            Assert.Equal(0, reads);
            var unknown = store.Reconcile("1.4.test", 200, 9, _ => null)!;
            Assert.Equal("Unknown", unknown.State);
            Assert.Equal("Verified", new RepairContinuationStore(root).Reconcile("1.4.test", 200, 9, _ => true)!.State);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void PackageOrScopeChangesRequireFreshPlanAndDamageDoesNotCrash()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuRepairResume-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RepairContinuationStore(root);
            store.SavePending("old", 100, 9, ["enable-hyperv"]);
            Assert.Equal("PlanChanged", store.Reconcile("new", 200, 9, _ => throw new InvalidOperationException())!.State);
            store.SavePending("new", 100, 9, ["enable-hyperv"]);
            Assert.Equal("PlanChanged", store.Reconcile("new", 200, 1, _ => true)!.State);
            File.WriteAllText(Path.Combine(root, "repair-continuation.json"), "{broken");
            Assert.Null(store.Read());
            Assert.Throws<ArgumentException>(() => store.SavePending("new", 100, 9, ["arbitrary-command"]));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
