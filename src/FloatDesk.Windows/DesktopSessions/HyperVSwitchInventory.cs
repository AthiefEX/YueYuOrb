namespace FloatDesk.Windows.DesktopSessions;

public sealed record HyperVSwitchInventory(string Code, IReadOnlyList<HyperVSwitch> Switches, string? ErrorType = null, int HResult = 0)
{
    public bool Ready => Code == "Ready" && Switches.Count > 0;
    public string Description => Code switch
    {
        "Ready" => $"已读取 {Switches.Count} 个交换机。交换机存在不代表来宾已联网；内部／专用交换机还需相应路由、NAT 或 DHCP。",
        "ModuleUnavailable" => "未检测到可用的 Hyper-V PowerShell 管理工具。请安装／启用完整 Hyper-V 及管理工具并重启。如果在虚拟机内运行，还需在外层宿主开放嵌套虚拟化。",
        "VmmsUnavailable" => "未检测到 Hyper-V 虚拟机管理服务（vmms）。请在环境修复中检查完整 Hyper-V 组件及权限，安装后按要求重启。",
        "VmmsNotRunning" => "Hyper-V 虚拟机管理服务（vmms）未运行。请检查 Hyper-V 安装、启动状态及是否等待系统重启。",
        "NetworkServiceNotRunning" => "当前没有可用交换机，Host Network Service（hns）未运行或未安装。请检查完整 Hyper-V 环境；重启后仍为空时在 Hyper-V 管理器配置虚拟交换机。",
        "NoSwitches" => "读取成功，但系统中没有虚拟交换机。默认交换机可能尚未创建或已被移除；请在 Hyper-V 管理器的“虚拟交换机管理器”配置可用网络后刷新。",
        "Timeout" => "读取网络交换机超时。请检查 Hyper-V 服务、待重启状态和系统策略后重试，或导出诊断日志。",
        _ => "无法读取 Hyper-V 网络交换机。即使已提权，缺失组件、服务异常或系统策略仍可能阻止读取；请打开环境修复并导出诊断日志。"
    };
}
