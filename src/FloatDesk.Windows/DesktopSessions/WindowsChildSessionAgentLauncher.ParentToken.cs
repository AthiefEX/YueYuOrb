using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace FloatDesk.Windows.DesktopSessions;

public sealed partial class WindowsChildSessionAgentLauncher
{
    internal static SafeAccessTokenHandle DuplicateParentProbeToken(SessionPeerIdentity caller)
    {
        // A session's default logon token is not necessarily the elevated caller's token.
        // Query in the authenticated caller's exact security context, with no rights added.
        using var process = OpenParentProbeProcess(0x1000, false, caller.ProcessId);
        if (process.IsInvalid) throw Win32("ParentProbeOpenCaller");
        if (!GetProcessTimes(process, out var creation, out _, out _, out _)) throw Win32("ParentProbeCallerTime");
        var started = DateTimeOffset.FromFileTime(((long)creation.HighDateTime << 32) | creation.LowDateTime);
        if (caller.ProcessStartedAtUtc == default || started != caller.ProcessStartedAtUtc)
            throw new InvalidOperationException("ParentProbeCallerReused");
        if (!OpenProcessToken(process.DangerousGetHandle(), 0x000A, out var raw)) throw Win32("ParentProbeOpenCallerToken");
        using var token = new SafeAccessTokenHandle(raw);
        if (!string.Equals(GetTokenUserSid(token), caller.UserSid, StringComparison.OrdinalIgnoreCase) ||
            GetParentTokenSession(token) != caller.SessionId)
            throw new InvalidOperationException("ParentProbeCallerIdentityMismatch");
        if (!DuplicateParentToken(token, 0x02000000, IntPtr.Zero, 2, 1, out var duplicate))
            throw Win32("ParentProbeDuplicateCallerToken");
        return duplicate;
    }

    private static uint GetParentTokenSession(SafeAccessTokenHandle token)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(uint));
        try
        {
            if (!GetTokenInformation(token, 12, buffer, sizeof(uint), out _)) throw Win32("ParentProbeTokenSession");
            return unchecked((uint)Marshal.ReadInt32(buffer));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    [DllImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)]
    private static extern SafeProcessHandle OpenParentProbeProcess(uint access, bool inherit, uint processId);
    [DllImport("advapi32.dll", EntryPoint = "DuplicateTokenEx", SetLastError = true)]
    private static extern bool DuplicateParentToken(SafeAccessTokenHandle source, uint access, IntPtr attributes,
        int impersonationLevel, int tokenType, out SafeAccessTokenHandle duplicate);
}
