namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private readonly CompatibilityService _compatibilityService;
    private async Task RecheckCompatibilityAfterStartupAsync()
    {
        try { await _compatibilityService.ScanAsync(_lifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception error) { await _logger.WriteExceptionAsync("compatibility.startup-check.failed", error, "RecheckAfterStartup"); }
    }
}
