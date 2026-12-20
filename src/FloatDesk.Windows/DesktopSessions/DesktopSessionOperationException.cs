namespace FloatDesk.Windows.DesktopSessions;

public sealed class DesktopSessionOperationException(string code,string stage,string message,int nativeErrorCode=0) : InvalidOperationException(message)
{
    public string Code { get; }=code;
    public string Stage { get; }=stage;
    public int NativeErrorCode { get; }=nativeErrorCode;
    public ParentChildSessionProbeResult? ParentProbe { get; init; }
    public uint? RequestedSessionId { get; init; }
}
