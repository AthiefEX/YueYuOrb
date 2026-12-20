namespace FloatDesk.Windows.Diagnostics;

public sealed record CompatibilityGuidance(string RiskLevel, string Explanation, string PotentialImpact,
    string NextStep, string Limitation, string SourceUrl);

/// <summary>Bounded explanations based on Microsoft documentation; this catalog does not prescribe unverified repairs.</summary>
public static class CompatibilityGuidanceCatalog
{
    private const string DeviceCodes = "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/device-manager-problem-codes";
    private const string DriverHelp = "https://learn.microsoft.com/en-us/windows-hardware/drivers/install/troubleshooting-device-and-driver-installations";
    private const string HyperVRequirements = "https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/system-requirements-for-hyper-v-on-windows";
    private const string HyperVInstall = "https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Install-Hyper-V";
    private const string Event41 = "https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart";

    public static CompatibilityGuidance ForDevice(int code, string? deviceClass)
    {
        var explanation = code switch
        {
            10 => "设备无法启动（代码 10）。",
            12 => "设备资源不足（代码 12）。",
            14 => "设备配置需要重启后生效（代码 14）。",
            28 => "设备缺少驱动，Windows 未选定驱动（代码 28）。",
            31 => "设备无法加入设备树（代码 31）。",
            43 => "设备或驱动报告故障（代码 43）。",
            _ => $"设备管理器报告错误码 {code}；本地规则没有更具体的解释。"
        };
        var critical = deviceClass?.ToUpperInvariant() is "NET" or "MEDIA" or "DISPLAY" or "SYSTEM";
        return new(critical && code is not 28 ? "较高（关键设备异常）" : critical ? "中（关键设备缺驱动）" : "待核实",
            explanation, critical ? "可能影响相关硬件及依赖它的分身功能。" : "设备用途未知，无法判定是否影响月语。",
            "在设备管理器查看设备硬件 ID 和状态；按厂商型号核对官方驱动，安装后重新扫描。",
            "不能仅凭错误码判定 Hyper-V 冲突、驱动型号或蓝屏原因；不会自动卸载或安装未知驱动。",
            code is 10 or 12 or 14 or 28 or 31 or 43 ? DeviceCodes : DriverHelp);
    }

    public static CompatibilityGuidance ForCode(string code) => code switch
    {
        "RecentBugcheck" => new("高（近期崩溃证据）", "事件 1001 指示近期发生 BugCheck。", "安装或切换虚拟化组件前存在稳定性疑问。",
            "在事件查看器核对停止代码、时间和当时更新的驱动，必要时检查转储；修复前保留故障档案。",
            "事件不能单独证明 Hyper-V 或月语造成崩溃；确认不等于排除风险。", Event41),
        "UnexpectedRestart" => new("中（原因待核实）", "事件 41 表示上次未正常关机。", "可能是停机、断电或 Stop 错误。",
            "核对事件 41 的 BugcheckCode、同一时段的 1001/6008 和供电情况。",
            "仅有事件 41 不能确定蓝屏或责任驱动。", Event41),
        "RestartRequired" => new("高（安装未完成）", "Windows 组件处于待重启状态。", "继续安装可能读到旧组件状态。",
            "保存工作后正常重启，再次运行检查。", "不会自动重启或认定组件已可用。", HyperVInstall),
        "HyperVManagementMissing" => new("高（管理功能不可用）", "Hyper-V 管理命令无法加载。", "无法创建或管理虚拟机。",
            "在支持的 Windows 版本中安装完整 Hyper-V 和管理工具，重启后验证 Get-VM。",
            "命令缺失不能证明虚拟机文件损坏。", HyperVInstall),
        "UnsupportedWindows" => new("高（系统范围不符）", "当前系统不在月语支持范围内。", "环境修复不能补齐不支持的系统版本或架构。",
            "核对 Windows 版本、架构及支持期限。", "不会将不支持的系统标为可自动修复。", HyperVRequirements),
        "AdministratorRequired" => new("中（授权缺失）", "当前进程没有管理员令牌。", "读取系统状态或安装组件可能遭拒绝。",
            "保存工作后以管理员身份重启月语，再执行只读复查。", "提升权限不能保证硬件或驱动兼容。", HyperVInstall),
        "UnsupportedHyperVEdition" => new("高（系统限制）", "Windows 版本不提供受支持的 Hyper-V 宿主功能。", "无法使用 Hyper-V 分身。",
            "核对 Windows 版本和官方支持范围。", "不安装非官方补丁。", HyperVRequirements),
        "HyperVFeatureDisabled" => new("中（组件未启用）", "Windows 报告 Hyper-V 可选组件未启用。", "虚拟机不能由当前宿主管理。",
            "使用官方 Windows 功能启用完整组件，按提示重启后重新检测。", "启用组件可能改变其他虚拟化软件的运行方式。", HyperVInstall),
        "HyperVFeatureUnknown" => new("未知（查询失败）", "Hyper-V 可选组件查询失败。", "无法据此决定应安装还是修复。",
            "核对权限及 DISM/Windows 功能查询错误码，再重新检测。", "查询失败不能解释为未安装。", HyperVInstall),
        "ManagementReadFailed" => new("未知（命令存在但读取失败）", "管理命令可加载，但无法读取当前虚拟机状态。", "创建、关机等操作可能失败。",
            "先核对 vmms 服务、权限和失败查询代码，再运行 Get-VM 验证。", "不能仅凭模块文件存在认定管理后端就绪。", HyperVInstall),
        "FirmwareVirtualizationDisabled" => new("高（虚拟化不可用）", "固件虚拟化标志关闭且未检测到 hypervisor。", "Hyper-V 宿主无法正常启动。",
            "在 BIOS/UEFI 中核对硬件虚拟化并重新检测。", "虚拟机中的 CPU 标志不能替代物理机检查。", HyperVRequirements),
        "HypervisorNotRunning" => new("高（宿主未就绪）", "组件存在，但当前未检测到运行的 hypervisor。", "虚拟机无法启动。",
            "核对启动配置、固件虚拟化及是否待重启。", "不能仅凭此项断定 BIOS 被关闭。", HyperVRequirements),
        "NestedVirtualization" => new("待核实（嵌套环境）", "当前系统运行于虚拟机中。", "内层 Hyper-V 取决于外层宿主是否暴露虚拟化扩展。",
            "在外层宿主核对嵌套虚拟化配置，并以实际 Get-VM 结果复查。", "内层检查不能证明物理机的驱动安全。", HyperVRequirements),
        "VmmsMissing" or "VmmsStopped" => new("高（服务未就绪）", "Hyper-V 管理服务缺失或已停止。", "VM 管理操作可能失败。",
            "检查服务状态和组件安装结果，按可用修复操作处理后重新检测。", "按需停止的服务不等于组件损坏。", HyperVInstall),
        "AntiCheatPresent" => new("待核实", "检测到已知反作弊服务名称。", "某些游戏或驱动可能与虚拟化共存方式有关。",
            "按该游戏和反作弊厂商的当前兼容说明核对。", "服务存在本身不是冲突证据；不自动关闭服务。", HyperVRequirements),
        "OtherVirtualizers" => new("待核实", "检测到其他虚拟化软件服务。", "具体版本可能影响 Hyper-V 共存方式。",
            "核对该软件官方版本说明，并在实际运行环境验证。", "服务存在不表示冲突；不会卸载其他软件。", HyperVRequirements),
        "VbsEnabled" => new("信息", "基于虚拟化的安全功能正在运行。", "它可能与部分虚拟化后端共享宿主能力。",
            "保持现有安全设置，仅在明确兼容证据下评估调整。", "VBS 开启本身不构成故障。", HyperVRequirements),
        "EventsUnknown" or "DriversUnknown" or "ManagementUnknown" or "ServicesUnknown" =>
            new("未知（检测不完整）", "当前检测未取得完整系统证据。", "不能断言系统无异常或组件缺失。",
                "核对权限、WMI/CIM 与服务查询，重新扫描并导出报告。", "未知状态不自动批准高风险系统修改。", DriverHelp),
        _ => new("依当前证据", "已记录当前检测事实。", "影响范围取决于该项目所涉及的功能。",
            "按本项处理方式操作，并在变更后重新扫描。", "规则库没有更具体的因果证据；检测通过不保证系统不会故障。", HyperVRequirements)
    };
}
