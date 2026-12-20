namespace FloatDesk.Windows.DesktopSessions;

public sealed partial class HyperVVirtualMachineManager
{
    public async Task<HyperVVmDeletionPlan> PreviewDeleteAsync(Guid id, CancellationToken token)
    {
        var json = await _host.RunScriptForManagementAsyncCore(HyperVVmDeletion.BuildPreviewScript(id), token).ConfigureAwait(false);
        return HyperVVmDeletion.ParsePlan(json);
    }
    public async Task<HyperVVmDeletionResult> DeletePlannedAsync(HyperVVmDeletionPlan plan, HyperVDeletionReceiptStore receipts, CancellationToken token)
    {
        HyperVVmDeletion.Validate(plan);
        receipts.Save(plan); // A failed process or partial cleanup must not lose the approved file list.
        var json = await _host.RunScriptForManagementAsyncCore(
            HyperVVmDeletion.BuildDeleteScript(plan.VmId, true, plan.Fingerprint), token).ConfigureAwait(false);
        var result = HyperVVmDeletion.ParseResult(json);
        if (result.VmRemoved && result.Remaining.Count == 0) receipts.Complete(plan.VmId);
        return result;
    }
    public async Task<HyperVVmDeletionResult> RetryCleanupAsync(HyperVVmDeletionPlan plan, HyperVDeletionReceiptStore receipts, CancellationToken token)
    {
        var json = await _host.RunScriptForManagementAsyncCore(HyperVVmDeletion.BuildRetryScript(plan), token).ConfigureAwait(false);
        var result = HyperVVmDeletion.ParseResult(json);
        if (result.VmRemoved && result.Remaining.Count == 0) receipts.Complete(plan.VmId);
        return result;
    }
}
