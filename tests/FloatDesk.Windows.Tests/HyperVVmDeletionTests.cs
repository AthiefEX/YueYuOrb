using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class HyperVVmDeletionTests
{
    [Theory]
    [InlineData(@"C:\", @"C:\system.vhdx")]
    [InlineData(@"C:\VMs\one", @"C:\VMs\one-other\system.vhdx")]
    [InlineData(@"C:\VMs\one", @"C:\VMs\one\Windows.iso")]
    [InlineData(@"C:\VMs\one", @"C:\VMs\one\personal.txt")]
    public void CleanupRejectsRootOutsidePathsAndUnrelatedFiles(string root, string file)
    {
        var plan = new HyperVVmDeletionPlan(Guid.NewGuid(), "Test", root,
            [new(file, 10, 1, "Disk")], [], new string('a', 64));
        Assert.Throws<InvalidOperationException>(() => HyperVVmDeletion.Validate(plan));
    }

    [Fact]
    public void ReceiptSurvivesPartialCleanupAndDoesNotDeleteItsStorageRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuDeletionReceipt-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new HyperVDeletionReceiptStore(root);
            var id = Guid.NewGuid();
            var plan = new HyperVVmDeletionPlan(id, "Test", Path.Combine(root, "vm"),
                [new(Path.Combine(root, "vm", "system.vhdx"), 10, 1, "Disk")], [], new string('a', 64));
            store.Save(plan);
            Assert.Equal(id, Assert.Single(new HyperVDeletionReceiptStore(root).ReadPending()).VmId);
            store.Complete(id);
            Assert.Empty(store.ReadPending()); Assert.True(Directory.Exists(root));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
