using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Diagnostics;

public static class EnvironmentRepairActions
{
    public static bool EnableClientAnimations()
    {
        if(!SystemParametersInfo(0x1043,0,new nint(1),3))throw new Win32Exception(Marshal.GetLastWin32Error());
        return true;
    }
    public static int RunElevated(string action)
    {
        using var identity=WindowsIdentity.GetCurrent();
        if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 5;
        if(action=="--enable-child-sessions")
        {
            var native=new ChildSessionNative();
            if(!native.SupportsChildSessions)return 50;
            if(!native.TrySetEnabled(true)){var error=Marshal.GetLastWin32Error();return error==0?1:error;}
            return native.TryGetEnabled(out var enabled)&&enabled?0:3010;
        }
        if(action=="--repair-terminal-service")
        {
            var configured=RunSc("config","TermService","start=","demand");
            if(configured!=0)return configured;
            var started=RunSc("start","TermService");
            return started==1056?0:started;
        }
        return 87;
    }
    private static int RunSc(params string[] arguments)
    {
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"sc.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        foreach(var argument in arguments)start.ArgumentList.Add(argument);
        using var process=Process.Start(start)??throw new InvalidOperationException("ServiceCommandUnavailable");
        _=process.StandardOutput.ReadToEnd();
        if(!process.WaitForExit(15000))return 1460;
        return process.ExitCode;
    }
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool SystemParametersInfo(uint action,uint parameter,nint value,uint flags);
}
