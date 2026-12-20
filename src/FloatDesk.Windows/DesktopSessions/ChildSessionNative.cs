using System.Runtime.InteropServices;

namespace FloatDesk.Windows.DesktopSessions;

public interface IChildSessionNative
{
    bool SupportsChildSessions { get; }

    /// <summary>
    /// Win32 error behind the last <see cref="TryGetChildSessionId"/> miss, or 0 when the probe simply
    /// found nothing. A probe has to answer "no" instead of throwing: it runs on a timer while the child
    /// session is coming up, and on machines where the caller may not query another user's session the
    /// query is refused outright.
    /// </summary>
    int LastChildSessionQueryError { get; }

    bool TryGetEnabled(out bool enabled);

    bool TrySetEnabled(bool enabled);

    bool TryGetChildSessionId(out uint sessionId);

    bool TryLogoffSession(uint sessionId);
}

public sealed class ChildSessionNative : IChildSessionNative
{
    private readonly Func<(bool Success,uint Id,int Error)> _queryChild;
    private readonly Func<uint,(bool Success,int Error)> _validateChild;
    public ChildSessionNative() : this(QueryNativeChild,ValidateNativeChild) { }
    internal ChildSessionNative(Func<(bool Success,uint Id,int Error)> query,Func<uint,(bool Success,int Error)> validate)
    { _queryChild=query;_validateChild=validate; }
    private static (bool,uint,int) QueryNativeChild()
    { var success=WtsGetChildSessionId(out var id);return(success,id,success?0:Marshal.GetLastWin32Error()); }
    private static (bool,int) ValidateNativeChild(uint id)
    {
        var success=WtsQuerySessionInformation(IntPtr.Zero,id,WtsConnectState,out var buffer,out _);
        var error=success?0:Marshal.GetLastWin32Error();
        if(buffer!=IntPtr.Zero)WtsFreeMemory(buffer);
        return(success,error);
    }
    /// <summary>WTS_INFO_CLASS.WTSConnectState.</summary>
    private const int WtsConnectState = 8;

    private static readonly Lazy<bool> ChildSessionsSupported =
        new(ProbeChildSessionExports, isThreadSafe: true);

    public bool SupportsChildSessions => ChildSessionsSupported.Value;

    public int LastChildSessionQueryError { get; private set; }

    public bool TryGetEnabled(out bool enabled)
    {
        enabled = false;
        if (!SupportsChildSessions)
            return false;

        try
        {
            return WtsIsChildSessionsEnabled(out enabled);
        }
        catch (EntryPointNotFoundException)
        {
            enabled = false;
            return false;
        }
        catch (DllNotFoundException)
        {
            enabled = false;
            return false;
        }
    }

    public bool TrySetEnabled(bool enabled)
    {
        if (!SupportsChildSessions)
            return false;

        try
        {
            return WtsEnableChildSessions(enabled);
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    public bool TryGetChildSessionId(out uint sessionId)
    {
        sessionId = uint.MaxValue;
        LastChildSessionQueryError = 0;
        if (!SupportsChildSessions)
            return false;

        try
        {
            var query=_queryChild();
            if(!query.Success)
            {
                // ERROR_INVALID_PARAMETER means a stale id only when validating
                // an id. The existence API has no input id: preserve error 87.
                if(query.Error==87||!ChildSessionQueryFailure.IsMissing(query.Error))LastChildSessionQueryError=query.Error;
                return false;
            }
            var candidate=query.Id;
            if(candidate is 0 or uint.MaxValue)return false;
            var validation=_validateChild(candidate);
            if (validation.Success)
            {
                sessionId = candidate;
                return true;
            }

            // A session id that the WTS API has just handed out and cannot describe is a session that
            // no longer exists: transient while a child session is being torn down, and normal before one
            // is created. Those are answers, not failures.
            var error = validation.Error;
            if (!ChildSessionQueryFailure.IsMissing(error))
                LastChildSessionQueryError = error;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            sessionId = uint.MaxValue;
            return false;
        }
        catch (DllNotFoundException)
        {
            sessionId = uint.MaxValue;
            return false;
        }
    }

    public bool TryLogoffSession(uint sessionId)
    {
        if (!SupportsChildSessions || sessionId == 0)
            return false;

        try
        {
            return WtsLogoffSession(IntPtr.Zero, sessionId, wait: true);
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    private static bool ProbeChildSessionExports()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        if (!NativeLibrary.TryLoad("wtsapi32.dll", out var module))
            return false;

        try
        {
            return NativeLibrary.TryGetExport(
                       module,
                       "WTSEnableChildSessions",
                       out _) &&
                   NativeLibrary.TryGetExport(
                       module,
                       "WTSIsChildSessionsEnabled",
                       out _) &&
                   NativeLibrary.TryGetExport(
                       module,
                       "WTSGetChildSessionId",
                       out _);
        }
        finally
        {
            NativeLibrary.Free(module);
        }
    }

    [DllImport(
        "wtsapi32.dll",
        EntryPoint = "WTSIsChildSessionsEnabled",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WtsIsChildSessionsEnabled(
        [MarshalAs(UnmanagedType.Bool)] out bool enabled);

    [DllImport(
        "wtsapi32.dll",
        EntryPoint = "WTSEnableChildSessions",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WtsEnableChildSessions(
        [MarshalAs(UnmanagedType.Bool)] bool enabled);

    [DllImport(
        "wtsapi32.dll",
        EntryPoint = "WTSGetChildSessionId",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WtsGetChildSessionId(out uint sessionId);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WtsQuerySessionInformation(IntPtr server, uint sessionId, int infoClass, out IntPtr buffer, out uint bytesReturned);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    private static extern void WtsFreeMemory(IntPtr buffer);

    [DllImport(
        "wtsapi32.dll",
        EntryPoint = "WTSLogoffSession",
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WtsLogoffSession(
        IntPtr server,
        uint sessionId,
        [MarshalAs(UnmanagedType.Bool)] bool wait);
}
