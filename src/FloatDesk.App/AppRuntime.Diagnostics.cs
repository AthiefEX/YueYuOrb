using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Media;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    internal Task LogExceptionAsync(string eventName,Exception error,string operation)=>_logger.WriteExceptionAsync(eventName,error,operation);
    private Dictionary<string,object?> CaptureSupportInfo()
    {
        var info=new Dictionary<string,object?>
        {
            ["appVersion"]=typeof(AppRuntime).Assembly.GetName().Version?.ToString(),["osVersion"]=Environment.OSVersion.Version.ToString(),["osArchitecture"]=RuntimeInformation.OSArchitecture.ToString(),["processArchitecture"]=RuntimeInformation.ProcessArchitecture.ToString(),["runtimeVersion"]=Environment.Version.ToString(),["uiCulture"]=CultureInfo.CurrentUICulture.Name,
            ["processId"]=Environment.ProcessId,["screenCount"]=System.Windows.Forms.Screen.AllScreens.Length,["renderTier"]=RenderCapability.Tier>>16,["theme"]=_settings.Current.General.Theme.ToString(),["nightModeEnabled"]=_nightMode?.IsEnabled??false,["desktopSessionsEnabled"]=_settings.Current.DesktopSessions.Enabled,["assistantEnabled"]=_settings.Current.Assistant.Enabled
        };
        info["clientAreaAnimation"]=SystemParameters.ClientAreaAnimation;
        info["terminalSession"]=System.Windows.Forms.SystemInformation.TerminalServerSession;
        info["browserVisible"]=GetTool<Views.AiBrowserWindow>()?.IsVisible??false;
        info["browserInteractive"]=GetTool<Views.AiBrowserWindow>() is { IsClickThrough:false };
        info["assistantVisible"]=GetTool<Views.AssistantWindow>()?.IsVisible??false;
        try { using var identity=WindowsIdentity.GetCurrent();info["isElevated"]=new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }catch(System.Security.SecurityException){ }
        if(_settings.Current.DesktopSessions.Enabled)
        {
            try
            {
                using var broker=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\YueYuOrbSessionBroker");
                info["brokerInstalled"]=broker is not null;
                if (broker is not null) info["brokerPayloadCurrent"] = SessionBrokerPayload.Matches(Path.Combine(AppContext.BaseDirectory,"desktop-sessions"), SessionBrokerPayload.InstalledRoot);
            }
            catch(Exception error)when(error is UnauthorizedAccessException or System.Security.SecurityException){info["brokerQueryFailed"]=true;}
            var native=new ChildSessionNative();info["childSessionsSupported"]=native.SupportsChildSessions;
            info["childSessionEnabledQuerySucceeded"]=native.TryGetEnabled(out var enabled);info["childSessionsEnabled"]=enabled;
            info["childSessionExists"]=native.TryGetChildSessionId(out _);info["win32Error"]=native.LastChildSessionQueryError;
        }
        return info;
    }
}
