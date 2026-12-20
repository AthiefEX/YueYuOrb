namespace FloatDesk.Windows.Diagnostics;

public enum CompatibilitySeverity { Info, Warning, Blocker, Unknown }
public sealed record CompatibilityDeviceProblem(string DeviceClass, int ErrorCode, string? DeviceHash = null);
public sealed record CompatibilityDriver(string DeviceClass, string Provider, string Version, bool IsSigned);
public sealed record CompatibilitySystemEvent(DateTimeOffset Time, string Provider, int EventId, uint? BugcheckCode);
public sealed record CompatibilityFacts
{
    public IReadOnlyDictionary<string, bool> ApplicationChecks { get; init; } = new Dictionary<string, bool>();
    public bool SupportedWindows { get; init; }
    public bool IsElevated { get; init; }
    public string Edition { get; init; } = "Unknown";
    public bool IsVirtualMachine { get; init; }
    public bool? FirmwareVirtualization { get; init; }
    public bool? HypervisorPresent { get; init; }
    public bool? FeatureEnabled { get; init; }
    public int FeatureQueryError { get; init; }
    public bool? ManagementAvailable { get; init; }
    public bool VmmsInstalled { get; init; }
    public bool ServicesQuerySucceeded { get; init; } = true;
    public bool ManagementReadSucceeded { get; init; } = true;
    public string VmmsState { get; init; } = "Unknown";
    public string BrokerServiceState { get; init; } = "Unknown";
    public bool RestartRequired { get; init; }
    public bool AntiCheatDetected { get; init; }
    public IReadOnlyList<string> AntiCheatServices { get; init; } = [];
    public bool OtherVirtualizersDetected { get; init; }
    public IReadOnlyList<string> OtherVirtualizerServices { get; init; } = [];
    public bool? VbsRunning { get; init; }
    public int RecentBugchecks { get; init; }
    public int UnexpectedRestarts { get; init; }
    public bool EventQuerySucceeded { get; init; }
    public bool HardwareQuerySucceeded { get; init; }
    public bool DriverQuerySucceeded { get; init; }
    public double AvailableMemoryGiB { get; init; }
    public long BootEpochMinutes { get; init; }
    public IReadOnlyList<CompatibilityDeviceProblem> DeviceProblems { get; init; } = [];
    public IReadOnlyList<CompatibilityDriver> Drivers { get; init; } = [];
    public IReadOnlyList<CompatibilitySystemEvent> Events { get; init; } = [];
    public IReadOnlyList<string> FailedQueries { get; init; } = [];
}
public sealed record CompatibilityFinding(string Code, string Title, CompatibilitySeverity Severity, string Evidence,
    string Recommendation, string? RepairAction = null, bool BlocksInstallation = false, bool RequiresAcknowledgement = false)
{
    public CompatibilityGuidance? Guidance { get; init; }
    public string? Identity { get; init; }
}
public sealed record CompatibilityReport(DateTimeOffset CheckedAt, CompatibilityFacts Facts, IReadOnlyList<CompatibilityFinding> Findings)
{
    public WindowsEnvironmentFacts? Environment { get; init; }
    public bool InstallationBlocked => Findings.Any(f => f.BlocksInstallation);
    public bool RequiresAcknowledgement => Findings.Any(f => f.RequiresAcknowledgement);
}

public static class CompatibilityPolicy
{
    public static CompatibilityReport Evaluate(CompatibilityFacts f)
    {
        var items = new List<CompatibilityFinding>();
        void Add(string code, string title, CompatibilitySeverity severity, string evidence, string remedy, string? action = null, bool block = false, bool acknowledge = false)
            => items.Add(new CompatibilityFinding(code, title, severity, evidence, remedy, action, block, acknowledge)
            { Guidance = CompatibilityGuidanceCatalog.ForCode(code) });
        if (!f.SupportedWindows) Add("UnsupportedWindows", "系统不满足支持范围", CompatibilitySeverity.Blocker, "需要 Windows 10 22H2 / Windows 11 x64。", "使用完整且受支持的 Windows。", block: true);
        if (!f.IsElevated) Add("AdministratorRequired", "当前为普通权限", CompatibilitySeverity.Blocker, "安装组件的单独授权不会提升月语主进程。", "在环境修复启用默认管理员启动，从托盘退出并重新打开，确认 Windows 授权。", "open-admin-settings", true);
        if (f.RestartRequired) Add("RestartRequired", "系统存在待重启状态", CompatibilitySeverity.Blocker, "检测到组件安装／更新尚待重启。", "保存工作和关闭虚拟机后重启，再复查。", "offer-restart", true);
        if (f.Edition.Contains("Home", StringComparison.OrdinalIgnoreCase) || f.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase))
            Add("UnsupportedHyperVEdition", "当前版本不支持 Hyper-V 宿主", CompatibilitySeverity.Blocker, f.Edition, "使用支持 Hyper-V 的 Windows 版本；不安装非官方补丁。", block: true);
        if (f.FeatureEnabled is null) Add("HyperVFeatureUnknown", "Hyper-V 组件状态无法确认", CompatibilitySeverity.Unknown, $"查询错误码：{f.FeatureQueryError}。无法读取不等于未安装。", "先解决权限或查询错误，再检测；不要反复安装。", block: true);
        else if (!f.FeatureEnabled.Value && !f.RestartRequired && f.IsElevated) Add("HyperVFeatureDisabled", "Hyper-V 尚未启用", CompatibilitySeverity.Blocker, "组件查询成功，状态为未启用。", "通过 Windows 官方组件安装，完成后复查。", "enable-hyperv", true);
        if (f.ManagementAvailable is false && f.IsElevated && !f.RestartRequired) Add("HyperVManagementMissing", "管理模块无法使用", CompatibilitySeverity.Blocker, "PowerShell 无法加载 Hyper-V 管理命令。", "安装／修复完整管理工具；安装退出成功后仍需复查。", "enable-hyperv", true);
        if (f.ManagementAvailable is null) Add("ManagementUnknown", "管理模块检测未完成", CompatibilitySeverity.Unknown, "检测失败，未把它当作组件缺失。", "查看报告中的失败项目并重新检测。", block: true);
        if (f.ManagementAvailable is true && !f.ManagementReadSucceeded) Add("ManagementReadFailed", "管理命令无法读取实际状态", CompatibilitySeverity.Unknown, "管理命令存在，但实际虚拟机查询失败。", "检查当前权限、vmms 服务及失败查询代码，不凭模块文件存在判定可用。",
            f.ServicesQuerySucceeded && f.VmmsInstalled && f.VmmsState == "Stopped" ? "start-hyperv-services" : null, block: true);
        if (!f.ServicesQuerySucceeded) Add("ServicesUnknown", "服务状态无法确认", CompatibilitySeverity.Unknown, "本次服务查询失败，未认定为卸载。", "恢复读取权限或检查系统服务接口后重新检测。", block: true);
        if (f.FeatureEnabled is true && f.ServicesQuerySucceeded && !f.VmmsInstalled && !f.RestartRequired)
            Add("VmmsMissing", "Hyper-V 管理服务缺失", CompatibilitySeverity.Blocker, "组件已启用但没有 vmms 服务。", "修复 Windows Hyper-V 组件并复查服务。", "enable-hyperv", true);
        if (f.FeatureEnabled is true && f.VmmsInstalled && f.VmmsState == "Stopped" && !f.RestartRequired)
            Add("VmmsStopped", "Hyper-V 管理服务未运行", CompatibilitySeverity.Blocker, "vmms 已安装但当前停止。", "启动服务后重新检测，不必据此认定组件被卸载。", "start-hyperv-services", true);
        if (f.FeatureEnabled is true && f.HypervisorPresent is false && !f.RestartRequired)
            Add("HypervisorNotRunning", "虚拟化宿主尚未运行", CompatibilitySeverity.Blocker, "组件存在但系统未检测到运行的 hypervisor。", "核对启动项与固件／外层虚拟化配置，准备完成后重启。", "enable-hyperv", true);
        if (f.HypervisorPresent is null) Add("HypervisorUnknown", "虚拟化宿主状态未知", CompatibilitySeverity.Unknown, "系统硬件状态查询未完成。", "先恢复查询权限／系统组件，不推断为固件关闭。", block: true);
        if (!f.IsVirtualMachine && f.FirmwareVirtualization is false && f.HypervisorPresent is not true)
            Add("FirmwareVirtualizationDisabled", "固件虚拟化未就绪", CompatibilitySeverity.Blocker, "系统没有检测到运行的 hypervisor，固件标志为关闭。", "在主板 BIOS/UEFI 中开启硬件虚拟化。", block: true);
        if (f.IsVirtualMachine) Add("NestedVirtualization", "当前运行在虚拟机内", CompatibilitySeverity.Info,
            "内层 CPU 标志可能被 hypervisor 隐藏，不能仅据此判定不支持。", "确认外层已公开虚拟化扩展；嵌套测试不能替代物理驱动兼容性测试。");
        if (f.RecentBugchecks > 0)
        {
            Add("RecentBugcheck", "近期存在系统崩溃记录", CompatibilitySeverity.Warning, $"近 7 天的有界样本中发现 {f.RecentBugchecks} 条 BugCheck。", "先核对停止代码、驱动和发生时间；不能据此直接认定 Hyper-V 是原因。", acknowledge: true);
            items[^1] = items[^1] with { Identity = EventIdentity(f.Events.Where(e => e.EventId == 1001)) };
        }
        if (f.UnexpectedRestarts > 0)
        {
            Add("UnexpectedRestart", "近期存在非正常重启", CompatibilitySeverity.Warning, $"近 7 天的有界样本中发现 {f.UnexpectedRestarts} 条非正常重启。", "结合 BugCheck 和设备日志定位；异常重启本身不能证明蓝屏。", acknowledge: true);
            items[^1] = items[^1] with { Identity = EventIdentity(f.Events.Where(e => e.EventId == 41)) };
        }
        foreach (var group in f.DeviceProblems.Where(p => p.ErrorCode != 45).Take(32)
            .GroupBy(p => (DeviceClass: p.DeviceClass?.Trim().ToUpperInvariant() ?? string.Empty, p.ErrorCode)))
        {
            var deviceClass = group.Key.DeviceClass;
            var missingDriver = group.Key.ErrorCode == 28;
            var importantClass = deviceClass is "NET" or "MEDIA" or "DISPLAY" or "SYSTEM";
            var acknowledge = !missingDriver || importantClass;
            var category = deviceClass.Length == 0 ? "未识别" : deviceClass;
            items.Add(new CompatibilityFinding("DeviceProblem", missingDriver ? "设备缺少驱动" : "设备初始化异常", CompatibilitySeverity.Warning,
                $"类别 {category}，设备管理器错误码 {group.Key.ErrorCode}，同类设备 {group.Count()} 个。",
                missingDriver
                    ? "无法凭错误码自动确定设备和正确驱动；可继续修复其他环境项目。请在设备管理器中按硬件 ID 核对厂商驱动。"
                    : "通过设备管理器和厂商核对相应设备与驱动；不自动卸载设备。",
                RequiresAcknowledgement: acknowledge)
            {
                Guidance = CompatibilityGuidanceCatalog.ForDevice(group.Key.ErrorCode, deviceClass),
                Identity = string.Join(";", group.Select(p => p.DeviceHash).Where(hash => !string.IsNullOrWhiteSpace(hash)).Order(StringComparer.Ordinal))
            });
        }
        if (f.AntiCheatDetected)
        {
            Add("AntiCheatPresent", "检测到反作弊相关服务", CompatibilitySeverity.Warning, "存在 ACE／其他已知反作弊服务名称，尚无版本冲突证明。", "按游戏和厂商当前兼容说明核对，不自动停用反作弊，也不把服务存在认定为冲突。");
            items[^1] = items[^1] with { Identity = string.Join(";", f.AntiCheatServices.Order(StringComparer.OrdinalIgnoreCase)) };
        }
        if (f.OtherVirtualizersDetected)
        {
            Add("OtherVirtualizers", "存在其他虚拟化软件服务", CompatibilitySeverity.Warning, "可能使用不同的虚拟化后端。", "按具体软件版本核对 Hyper-V 共存支持，不自动卸载或停用。");
            items[^1] = items[^1] with { Identity = string.Join(";", f.OtherVirtualizerServices.Order(StringComparer.OrdinalIgnoreCase)) };
        }
        if (f.VbsRunning is true) Add("VbsEnabled", "基于虚拟化的安全功能正在运行", CompatibilitySeverity.Info, "VBS 已启用；它本身不是故障证据。", "保持当前安全配置，仅在有明确兼容依据时由用户决定调整。");
        if (!f.EventQuerySucceeded) Add("EventsUnknown", "系统异常历史检测不完整", CompatibilitySeverity.Unknown, "系统事件查询失败或不可访问。", "在管理员权限下重新检测；缺少记录不能判断为没有崩溃。", acknowledge: true);
        if (!f.DriverQuerySucceeded) Add("DriversUnknown", "设备／驱动检测不完整", CompatibilitySeverity.Unknown, "设备问题或驱动元数据未能完整读取。", "检查 CIM/WMI 服务与读取权限；没有结果不代表没有设备异常。", acknowledge: true);
        if (items.Count == 0) Add("NoKnownIssue", "未发现已知阻塞项", CompatibilitySeverity.Info, "本次读取范围内没有已知阻塞。", "不代表已排除所有驱动、固件或硬件故障。");
        return new(DateTimeOffset.UtcNow, f, items);
    }

    private static string EventIdentity(IEnumerable<CompatibilitySystemEvent> events) => string.Join(";",
        events.Select(e => e.Time.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture) +
            ":" + e.EventId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
            e.BugcheckCode?.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Order(StringComparer.Ordinal));
}
