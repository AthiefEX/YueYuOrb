namespace FloatDesk.Windows.DesktopSessions;

public static class HyperVPreparationPolicy
{
    public static bool CanContinue(int exitCode, HyperVFeatureStatus status) =>
        exitCode == 0 && status.QueriesSucceeded && status.FeatureEnabled && status.HypervisorLaunchEnabled &&
        status.HypervisorRunning && status.ManagementToolsAvailable && !status.RestartRequired;
}
