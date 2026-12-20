namespace FloatDesk.Windows.Diagnostics;

[Flags]
public enum EnvironmentFeatureScope { General = 1, Browser = 2, LocalDesktop = 4, HyperV = 8, Ocr = 16, Voice = 32 }

public static class EnvironmentRepairPlan
{
    public static IReadOnlyList<EnvironmentHealthItem> ForScope(WindowsEnvironmentFacts facts, EnvironmentFeatureScope scope) =>
        WindowsEnvironmentHealth.Evaluate(facts).Where(item => !item.Ready && (item.Id switch
        {
            "windows" => true,
            "webview" => (scope & (EnvironmentFeatureScope.General | EnvironmentFeatureScope.Browser)) != 0,
            "ocr" => (scope & (EnvironmentFeatureScope.General | EnvironmentFeatureScope.Ocr)) != 0,
            "speech" => (scope & EnvironmentFeatureScope.Voice) != 0,
            "payload" or "local-broker" or "local-session" or "child-sessions" or "terminal-service" => (scope & EnvironmentFeatureScope.LocalDesktop) != 0,
            "rdp" => (scope & (EnvironmentFeatureScope.LocalDesktop | EnvironmentFeatureScope.HyperV)) != 0,
            "hyperv" => (scope & EnvironmentFeatureScope.HyperV) != 0,
            _ => false
        })).ToArray();

    public static EnvironmentFeatureScope ForSettings(FloatDesk.Core.Models.AppSettings settings)
    {
        var scope = EnvironmentFeatureScope.General;
        var modes = FloatDesk.Core.Models.DesktopSessionModePolicy.Normalize(settings.DesktopSessions);
        if (modes.Enabled)
        {
            if (modes.LocalChild!.Enabled) scope |= EnvironmentFeatureScope.LocalDesktop;
            if (modes.HyperV!.Enabled) scope |= EnvironmentFeatureScope.HyperV;
        }
        if (settings.Assistant.Enabled && settings.Assistant.Voice.ReadReplies) scope |= EnvironmentFeatureScope.Voice;
        return scope;
    }

    public static IReadOnlyList<EnvironmentHealthItem> ForFailure(WindowsEnvironmentFacts facts, EnvironmentFeatureScope scope, string? code)
    {
        var issues = ForScope(facts, scope).ToList();
        if (scope == EnvironmentFeatureScope.HyperV && code is "GuestOperationFailed" or "HyperVGuestAgentNotPaired" or "HyperVSwitchRequired")
        {
            issues.RemoveAll(item => item.Id == "hyperv");
            if (code == "GuestOperationFailed") issues.Add(new("hyperv-guest-operation", "来宾连接或管理操作未完成", false,
                "宿主组件安装不能修复来宾账号、PowerShell Direct 或来宾远程桌面组件。请先打开原生控制台确认 Windows 已完成安装；再在虚拟机高级设置中核对来宾凭据。家庭版／精简来宾缺少 RDP 服务时应使用原生控制台，不要反复重装宿主 Hyper-V。", null));
        }
        if (scope == EnvironmentFeatureScope.Browser && issues.All(item => item.Id != "webview") && code is not null)
            issues.Add(new("webview-initialization", "悬浮浏览器初始化失败", false,
                "检测到了 WebView2，但初始化未完成。请检查用户目录写入权限、浏览器子进程和图形环境；仅凭初始化异常不能断定运行时缺失。导出故障档案继续定位。", null));
        if (scope == EnvironmentFeatureScope.LocalDesktop && code == "BrokerChildSessionMismatch")
            issues.Add(new("broker-child-mismatch", "子会话身份与 Broker 预期不一致", false,
                "需要核对父会话、子会话、调用者身份和 Broker/Agent 版本。只有证明已安装的产品组件版本不一致时才修复组件；不自动接管或注销未知会话。", null));
        if (scope == EnvironmentFeatureScope.LocalDesktop && code is "ChildSessionQueryFailed" or "ChildSessionStateUnavailable")
            issues.Add(new("child-session-query", "Windows 子会话状态读取失败", false,
                "请核对 WTS 返回的原始错误码、当前是否在物理控制台及系统子会话能力。读取失败不是子会话开关关闭；不要反复安装 Broker。", null));
        if (scope == EnvironmentFeatureScope.HyperV && code == "HyperVGuestAgentNotPaired")
            issues.Add(new("hyperv-agent-pairing", "来宾 Agent 尚未配对", false,
                "先用原生控制台确认来宾已进入桌面，再核对 Agent 服务、配对身份和来宾连接；宿主 Hyper-V 组件修复不能代替来宾配对。", null));
        if (scope == EnvironmentFeatureScope.HyperV && code == "HyperVSwitchRequired")
            issues.Add(new("hyperv-switch", "创建虚拟机缺少可选择的网络交换机", false,
                "先核对 Hyper-V 管理命令和实际交换机列表，再使用设置中的一键准备网络；不要删除现有交换机或重绑物理网卡来猜测修复。", null));
        if (code == "BrokerCallerNotActiveConsole" && issues.All(item => item.Id != "local-session"))
            issues.Add(new("session-context", "当前 Windows 会话不支持本地分身", false,
                "本地分身要求从物理控制台主会话启动；当前远程桌面会话不满足该安全条件。请在目标电脑的本机桌面运行月语，或使用 Hyper-V 分身。环境安装无法绕过此限制。", null));
        if (code == "NativeDependencyMissing")
            issues.Add(new("native-dependency", "程序组件无法加载", false,
                "请确认使用完整的 Windows x64 便携包并重新解压全部文件；不要单独复制 EXE。若系统组件被精简，请通过 Windows 更新或原版系统镜像恢复。", null));
        if (code == "OcrLanguageUnavailable" && issues.All(item => item.Id != "ocr"))
            issues.Add(new("ocr-language", "所选文字识别语言不可用", false,
                "当前选择的 OCR 语言未安装或无法加载。请在翻译设置中选择已安装的识别语言，或在 Windows 语言设置安装该语言的文字识别组件。", "open-language-settings", "打开语言设置"));
        if (code == "MicrophoneUnavailable")
            issues.Add(new("microphone", "麦克风设备或权限不可用", false,
                "请连接可用的麦克风，并在 Windows 麦克风隐私设置中允许桌面应用访问。月语不会替你绕过系统权限。", "open-microphone-settings", "麦克风设置"));
        if (FunctionFailureCatalog.Find(code) is { } guidance)
        {
            if (issues.Count == 0) issues.Add(new("function-failure", "功能连接需要进一步检查", false, FunctionFailureCatalog.Describe(guidance), null));
            else issues[^1] = issues[^1] with { Detail = issues[^1].Detail + FunctionFailureCatalog.Describe(guidance) };
        }
        return issues;
    }

    public static IReadOnlyList<string> Actions(IEnumerable<EnvironmentHealthItem> items) => items
        .Where(item => !item.Ready && item.Action is "install-webview" or "install-broker" or "enable-child" or "repair-terminal" or "enable-hyperv")
        .Select(item => item.Action!).Distinct(StringComparer.Ordinal).OrderBy(action => action switch
        { "install-webview" => 0, "install-broker" => 1, "repair-terminal" => 2, _ => 3 }).ToArray();

    public static IReadOnlyList<string> OrderActions(IEnumerable<string> actions) => actions
        .Where(action => action is "install-webview" or "install-broker" or "repair-terminal" or "enable-child" or "enable-hyperv" or "start-hyperv-services")
        .Distinct(StringComparer.Ordinal).OrderBy(action => action switch
        { "install-webview" => 0, "install-broker" => 1, "repair-terminal" => 2, "enable-child" => 3, "enable-hyperv" => 4, _ => 5 }).ToArray();

    public static string? Prerequisite(string action) => action switch
    { "enable-child" => "install-broker", "start-hyperv-services" => "enable-hyperv", _ => null };
}

public sealed record EnvironmentRepairAttempt(string Action, int ExitCode, string? BlockedBy = null);
public sealed record EnvironmentRepairBatchResult(bool RestartRequired, bool Cancelled, IReadOnlyList<int> ExitCodes)
{
    public IReadOnlyList<EnvironmentRepairAttempt> Attempts { get; init; } = [];
}

public static class EnvironmentRepairBatch
{
    public static async Task<EnvironmentRepairBatchResult> RunAsync(IReadOnlyList<string> actions, Func<string, Task<int>> execute, CancellationToken token)
    {
        var exits = new List<int>();
        var attempts = new List<EnvironmentRepairAttempt>();
        EnvironmentRepairBatchResult Result(bool restart = false, bool cancelled = false) => new(restart, cancelled, exits) { Attempts = attempts };
        foreach (var action in actions.Distinct(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var dependency = EnvironmentRepairPlan.Prerequisite(action);
            if (dependency is not null && attempts.Any(item => item.Action == dependency && item.ExitCode != 0))
            { attempts.Add(new(action, 50, dependency)); exits.Add(50); continue; }
            int exit;
            try { exit = await execute(action); }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
            { attempts.Add(new(action, 1223)); return Result(cancelled: true); }
            exits.Add(exit);
            attempts.Add(new(action, exit));
            if (exit == 3010) return Result(restart: true);
            if (exit == 1223) return Result(cancelled: true);
            // Independent repairs may still succeed after one action fails. A restart
            // or cancelled elevation remains a hard stop.
        }
        return Result();
    }
}
