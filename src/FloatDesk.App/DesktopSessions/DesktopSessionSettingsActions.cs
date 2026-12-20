namespace FloatDesk.App.DesktopSessions;

public sealed record DesktopSessionActionStatus(
    bool Success,
    string Message)
{
    public string? ErrorCode { get; init; }
    public string? Stage { get; init; }
    public int NativeErrorCode { get; init; }
    public FloatDesk.Windows.DesktopSessions.ParentChildSessionProbeResult? ParentProbe { get; init; }
    public uint? RequestedSessionId { get; init; }
}

public interface IDesktopSessionSettingsActions
{
    bool IsRuntimeAvailable { get; }

    Task<DesktopSessionActionStatus> StartEnvironmentAsync(
        Guid environmentId,
        CancellationToken cancellationToken);

    Task<DesktopSessionActionStatus> StopEnvironmentAsync(
        Guid environmentId,
        CancellationToken cancellationToken);

    Task<DesktopSessionActionStatus> RunTaskAsync(
        Guid taskId,
        CancellationToken cancellationToken);

    Task<DesktopSessionActionStatus> CancelLatestRunAsync(
        CancellationToken cancellationToken);

    IReadOnlyList<string> GetRecentActivity();
}
