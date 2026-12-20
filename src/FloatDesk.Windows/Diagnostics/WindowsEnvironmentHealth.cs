using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Diagnostics;

public sealed record WindowsEnvironmentFacts(bool SupportedWindows,bool WebViewAvailable,bool PayloadComplete,bool RdpAvailable,bool ChildSupported,bool ChildEnabled,bool BrokerInstalled,int ChildQueryError,bool AnimationsEnabled,bool TerminalServiceInstalled,bool TerminalServiceEnabled)
{
    public bool OcrAvailable { get; init; } = true;
    public bool SpeechAvailable { get; init; } = true;
    public bool HyperVComponentsAvailable { get; init; } = true;
    public bool HyperVStateKnown { get; init; } = true;
    public bool ActiveConsoleSession { get; init; } = true;
    public bool BrokerPayloadCurrent { get; init; } = true;
}
public sealed record EnvironmentHealthItem(string Id,string Title,bool Ready,string Detail,string? Action,string ActionLabel="修复");

public static class WindowsEnvironmentHealth
{
    public static WindowsEnvironmentFacts Inspect(string directory,bool webViewAvailable,bool animationsEnabled)
    {
        var native=new ChildSessionNative();
        var queried=native.TryGetEnabled(out var enabled);
        _=native.TryGetChildSessionId(out _);
        using var broker=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\YueYuOrbSessionBroker");
        using var terminal=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\TermService");
        using var hyperV=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\vmms");
        using var rdp=Registry.ClassesRoot.OpenSubKey(@"CLSID\{8B918B82-7985-4C24-89DF-C33AD2BBFBCD}\InprocServer32");
        var complete=HasSessionPayload(directory);
        bool ocr = false, speech = false;
        try { ocr = global::Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Count > 0; }
        catch (Exception error) when (error is COMException or TypeLoadException or DllNotFoundException) { }
        try { speech = global::Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices.Count > 0; }
        catch (Exception error) when (error is COMException or TypeLoadException or DllNotFoundException) { }
        using var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
        return new(OperatingSystem.IsWindowsVersionAtLeast(10,0,19045)&&RuntimeInformation.OSArchitecture==Architecture.X64,webViewAvailable,complete,rdp is not null,native.SupportsChildSessions,queried&&enabled,broker is not null,native.LastChildSessionQueryError,animationsEnabled,terminal is not null,terminal?.GetValue("Start") is int start&&start!=4)
        { OcrAvailable = ocr, SpeechAvailable = speech,
            BrokerPayloadCurrent = broker is null || SessionBrokerPayload.Matches(Path.Combine(directory,"desktop-sessions"), SessionBrokerPayload.InstalledRoot),
            HyperVComponentsAvailable = hyperV is not null &&
            HasHyperVModule(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules")),
            ActiveConsoleSession = WTSGetActiveConsoleSessionId() == (uint)currentProcess.SessionId };
    }
    public static IReadOnlyList<EnvironmentHealthItem> Evaluate(WindowsEnvironmentFacts facts) =>
    [
        new("windows","Windows 与运行时",facts.SupportedWindows,facts.SupportedWindows?"Windows 10 22H2 / Windows 11 x64；当前 .NET 运行时已启动。":"需要 Windows 10 22H2 / Windows 11 x64 的完整系统；缺失系统组件或不支持的版本无法通过安装普通依赖保证运行。",null),
        new("webview","WebView2 网页运行时",facts.WebViewAvailable,facts.WebViewAvailable?"网页运行时已检测到，浏览器可使用。":"未检测到 WebView2。可下载并运行 Microsoft 官方安装器；安装后点击重新检查。","install-webview","安装/修复"),
        new("ocr","Windows 文字识别语言",facts.OcrAvailable,facts.OcrAvailable?"已检测到 OCR 识别语言。":"未检测到 OCR 语言组件，框选翻译／提取文字可能不可用。请在 Windows 语言设置安装所需语言及文字识别组件后重新检查。",facts.OcrAvailable?null:"open-language-settings","语言设置"),
        new("speech","Windows 语音资源",facts.SpeechAvailable,facts.SpeechAvailable?"已检测到系统语音资源。":"未检测到系统语音资源，助手本地朗读可能不可用。请在 Windows 语言设置安装语音资源；云端语音另依赖接口配置。",facts.SpeechAvailable?null:"open-language-settings","语言设置"),
        new("hyperv","Hyper-V 宿主管理组件",facts.HyperVStateKnown&&facts.HyperVComponentsAvailable,!facts.HyperVStateKnown?"当前权限或系统查询未取得完整状态。未知不代表缺失，请先解决查询错误后复查；不重复安装组件。":facts.HyperVComponentsAvailable?"已检测到 Hyper-V 服务和管理模块；硬件虚拟化、宿主启动及来宾仍需实际验证。":"未完整检测到 Hyper-V 服务和管理模块。支持 Hyper-V 的 Windows 版本可安装／启用，通常需要重启；不会创建或删除虚拟机。",facts.SupportedWindows&&facts.HyperVStateKnown&&!facts.HyperVComponentsAvailable?"enable-hyperv":null,"安装/启用"),
        new("animations","Windows 窗口动画",facts.AnimationsEnabled,facts.AnimationsEnabled?"系统动画已开启，轮盘使用完整展开效果。":"系统动画关闭，轮盘会直接展开。可开启当前用户的窗口动画；远程桌面客户端策略仍可能影响视觉效果。",facts.AnimationsEnabled?null:"enable-animations","开启动画"),
        new("payload","本地分身随包组件",facts.PayloadComplete,facts.PayloadComplete?"会话客户端、Broker、Agent 及 Agent 哈希清单完整。":"随包组件缺失或 Agent 哈希不匹配。请重新解压完整便携包，不要只复制主 EXE。",null),
        new("local-broker","本地分身服务",facts.BrokerInstalled&&facts.BrokerPayloadCurrent,!facts.BrokerInstalled?"未安装本地分身 Broker。安装时需要管理员授权，不会创建分身或修改现有虚拟机。":facts.BrokerPayloadCurrent?"服务已安装且与当前便携包一致；启动时按需运行。":"已安装服务与当前包的 Broker／Agent 不一致。请安装/修复服务同步组件；仅更换便携包不会升级已安装服务。",facts.PayloadComplete&&facts.SupportedWindows?"install-broker":null,"安装/修复服务"),
        new("local-session","本地分身的主会话条件",facts.ActiveConsoleSession,facts.ActiveConsoleSession?"当前进程位于物理控制台主会话。":"当前处于远程桌面或非活动控制台会话。本地分身要求物理控制台主会话；请在目标电脑本机桌面运行，或使用 Hyper-V 分身。安装环境、提权均不能绕过此限制。",null),
        new("child-sessions","Windows 子会话",facts.ChildSupported&&facts.ChildEnabled&&facts.ChildQueryError==0,!facts.ChildSupported?"系统未提供子会话 API，无法自动补装。":facts.ChildQueryError!=0?$"查询未完成：{ChildSessionQueryFailure.Describe(facts.ChildQueryError)}。不会接管未知会话，请在管理员权限下复查。":facts.ChildEnabled?"Windows 子会话开关已开启；此项不代表实际会话已通过启动验证。":"系统子会话尚未开启。点击开启后重新检测；系统要求重启时请保存工作后自行重启。",facts.ChildSupported&&facts.PayloadComplete&&facts.SupportedWindows&&!facts.ChildEnabled&&facts.ChildQueryError==0?"enable-child":null,"开启子会话"),
        new("terminal-service","Windows 远程桌面服务",facts.TerminalServiceInstalled&&facts.TerminalServiceEnabled,!facts.TerminalServiceInstalled?"TermService 系统组件缺失，请用 Windows 组件修复或完整系统镜像恢复。":facts.TerminalServiceEnabled?"TermService 未被禁用；子会话连接仍需通过实际身份验证。":"TermService 已禁用。可恢复为按需启动并启动服务，不开放外部 RDP 端口或更改防火墙。",facts.TerminalServiceInstalled&&!facts.TerminalServiceEnabled&&facts.PayloadComplete?"repair-terminal":null,"恢复服务"),
        new("rdp","RDP 桌面控件",facts.RdpAvailable,facts.RdpAvailable?"本地分身所需的 Windows RDP ActiveX 控件已注册。":"RDP ActiveX 系统控件缺失。打开 Windows 更新恢复系统组件；月语不会从第三方网站下载系统 DLL。",facts.RdpAvailable?null:"windows-update","打开 Windows 更新")
    ];
    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();

    internal static bool HasHyperVModule(string modulesRoot)
    {
        try
        {
            var directory = Path.Combine(modulesRoot, "Hyper-V");
            if (!Directory.Exists(directory)) return false;
            if (File.Exists(Path.Combine(directory, "Hyper-V.psd1"))) return true;
            return Directory.EnumerateDirectories(directory).Take(32).Any(version =>
                Version.TryParse(Path.GetFileName(version), out _) && File.Exists(Path.Combine(version, "Hyper-V.psd1")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    private static bool HasSessionPayload(string directory)
    {
        try
        {
            var root=Path.Combine(directory,"desktop-sessions");
            var agent=Path.Combine(root,"agent","YueYuOrb.SessionAgent.exe");
            var manifest=agent+".sha256";
            if(!File.Exists(agent)||!File.Exists(manifest)||!File.Exists(Path.Combine(root,"client","YueYuOrb.SessionClient.exe"))||!File.Exists(Path.Combine(root,"broker","YueYuOrb.SessionBroker.exe")))return false;
            if(new FileInfo(manifest).Length>4096)return false;
            var expected=File.ReadAllText(manifest).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            using var file=File.OpenRead(agent);
            return expected?.Length==64&&string.Equals(expected,Convert.ToHexString(SHA256.HashData(file)),StringComparison.OrdinalIgnoreCase);
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException){return false;}
    }
}
