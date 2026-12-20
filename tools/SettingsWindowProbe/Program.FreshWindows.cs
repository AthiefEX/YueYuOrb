using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using FloatDesk.App;
using FloatDesk.App.Assistant;
using FloatDesk.App.Views;
using FloatDesk.Core.Assistant;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;
using Application=System.Windows.Application;
using Button=System.Windows.Controls.Button;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyFreshChildSessionAsync()
    {
        var native=new FloatDesk.Windows.DesktopSessions.ChildSessionNative();
        if(native.TryGetChildSessionId(out _)||native.LastChildSessionQueryError!=0)
            throw new InvalidOperationException("ExistingOrUnknownChildSessionNoTestPerformed");
        using var bootstrap=new FloatDesk.App.DesktopSessions.ChildSessionAgentBootstrapStore();
        var brokerType=typeof(FloatDesk.App.DesktopSessions.RdpChildSessionLauncher).Assembly.GetType("FloatDesk.App.DesktopSessions.ServiceStartingSessionBroker",true)!;
        var broker=(FloatDesk.Core.Contracts.IChildSessionAgentBootstrapper)Activator.CreateInstance(brokerType)!;
        var launcher=new FloatDesk.App.DesktopSessions.RdpChildSessionLauncher(native,agentBootstrapper:broker,bootstrapStore:bootstrap);
        await using var backend=new FloatDesk.App.DesktopSessions.ChildSessionBackend(native,launcher);
        await using var transport=new FloatDesk.Windows.DesktopSessions.NamedPipeSessionTransport(handle=>bootstrap.Take(handle));
        var profile=new EnvironmentProfile(Guid.NewGuid(),"月语隔离启动验证",DesktopSessionBackendKind.LocalChild,"probe",SessionStartupPolicy.EnvironmentDefault,new(),[]){DesktopWidth=1024,DesktopHeight=720};
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        SessionHandle? handle=null;
        try
        {
            var prepared=await backend.PrepareAsync(profile,profile.StartupPolicy,timeout.Token);
            if(!prepared.Succeeded)throw new InvalidOperationException(prepared.ErrorCode);
            Console.WriteLine("fresh.childPrepared=PASS");
            handle=await backend.StartAsync(profile,prepared,timeout.Token);
            Console.WriteLine("fresh.realChildCreated=PASS");
            var handshake=await transport.ConnectAsync(handle,timeout.Token);
            if(!handshake.Succeeded)throw new InvalidOperationException(handshake.ErrorCode);
            Console.WriteLine("fresh.realChildAuthenticatedAgent=PASS");
        }
        finally
        {
            if(handle is not null)
            {
                using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await backend.StopAsync(handle,SessionStopMode.LogoffOwnedSession,cleanup.Token);
                Console.WriteLine("fresh.ownedChildLoggedOff=PASS");
            }
        }
        if(native.TryGetChildSessionId(out _)||native.LastChildSessionQueryError!=0)throw new InvalidOperationException("ChildCleanupNotConfirmed");
        Console.WriteLine("fresh.noRemainingChildSession=PASS");
    }
    private static async Task VerifyFreshWindowsAsync()
    {
        var output=Environment.GetEnvironmentVariable("FLOATDESK_PROBE_OUT")??Path.Combine(AppContext.BaseDirectory,"fresh-windows-evidence");Directory.CreateDirectory(output);
        var paths=new AppDataPaths(Path.Combine(output,"isolated-"+Guid.NewGuid().ToString("N")));
        ThemeService.Apply(AppTheme.Dark);
        var settings=AppSettings.CreateDefault();var coordinator=new AssistantProbeCoordinator(settings);
        using var store=new AssistantStore(Path.Combine(paths.Root,"assistant","assistant.db"));
        using var http=AssistantApiClient.CreateHttpClient();
        using var runtime=new AssistantRuntime(()=>coordinator.Current.Assistant,store,new AssistantApiClient(http),new AssistantProbeCredentials());
        using var assistant=new AssistantWindow(paths,coordinator,store,runtime,()=>{});
        using var browser=new AiBrowserWindow(paths,_=>Task.CompletedTask);
        var window=new SettingsWindow(coordinator,paths,null,new NullCredentialStore(),new NullTranslationProviderFactory(),()=>[],assistantStore:store,assistantCredentials:new AssistantProbeCredentials(),openAssistant:()=>assistant.Show(),openBrowser:()=>{browser.PrepareForOpen(true);browser.Show();});
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        try
        {
            window.Show();window.SelectEnvironmentRepairPage();
            await Task.Delay(900);
            var refreshing=(bool)typeof(SettingsWindow).GetField("_repairBusy",Flags)!.GetValue(window)!;
            for(var count=0;refreshing&&count<40;count++){await Task.Delay(100);refreshing=(bool)typeof(SettingsWindow).GetField("_repairBusy",Flags)!.GetValue(window)!;}
            if(refreshing)throw new InvalidOperationException("Environment check did not complete.");
            var facts=typeof(SettingsWindow).GetField("_repairFacts",Flags)!.GetValue(window) as FloatDesk.Windows.Diagnostics.WindowsEnvironmentFacts??throw new InvalidOperationException("Environment snapshot missing.");
            CaptureProbeWindow(window,Path.Combine(output,"environment-repair.png"));
            Console.WriteLine($"fresh.environmentPage=PASS;windows={facts.SupportedWindows};webview={facts.WebViewAvailable};broker={facts.BrokerInstalled};childEnabled={facts.ChildEnabled};animation={facts.AnimationsEnabled}");
            window.Hide();
            browser.ApplySettings(settings);browser.PrepareForOpen(true);browser.Show();await Task.Delay(200);
            var handle=new WindowInteropHelper(browser).Handle;
            if(browser.IsClickThrough||(BrowserProbeGetStyle(handle,-20)&0x20)!=0)throw new InvalidOperationException("Explicit browser open is still transparent to mouse.");
            var point=browser.PointToScreen(new System.Windows.Point(20,20));var packed=((int)point.Y<<16)|((int)point.X&0xffff);
            if(SendFreshMessage(handle,0x84,0,packed)==new nint(-1))throw new InvalidOperationException("Title bar is hit-test transparent.");
            var initial=browser.Width;browser.Width=initial+50;browser.UpdateLayout();if(browser.Width<=initial)throw new InvalidOperationException("Browser resize failed.");
            var maximize=Descendants(browser).OfType<Button>().First(item=>item.ToolTip?.ToString()?.Contains("最大化",StringComparison.Ordinal)==true);
            maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(80);
            if(browser.WindowState!=WindowState.Maximized)throw new InvalidOperationException("Browser maximize control failed.");
            maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(80);
            browser.Close();if(browser.IsVisible)throw new InvalidOperationException("Browser close control failed.");
            Console.WriteLine("fresh.browserInputTitleResizeButtons=PASS");
            assistant.Show();assistant.MessageInput.Text="验证关闭状态，不发送";await Task.Delay(300);
            if(!assistant.IsVisible||coordinator.Current.Assistant.Enabled)throw new InvalidOperationException("Disabled assistant cannot display safely.");
            var send=(Button)typeof(AssistantWindow).GetField("_send",Flags)!.GetValue(assistant)!;
            if(send.IsEnabled)throw new InvalidOperationException("Disabled assistant unexpectedly allows sending.");
            CaptureProbeWindow(assistant,Path.Combine(output,"assistant-disabled.png"));
            Console.WriteLine("fresh.disabledAssistantVisibleNoModelPermission=PASS");
        }
        finally{window.Hide();window.Close();browser.Close();assistant.Hide();}
    }
    [DllImport("user32.dll",EntryPoint="SendMessageW")]private static extern nint SendFreshMessage(nint hwnd,uint message,nint wp,nint lp);
}
