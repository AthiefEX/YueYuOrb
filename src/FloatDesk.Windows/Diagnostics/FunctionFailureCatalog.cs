namespace FloatDesk.Windows.Diagnostics;

public sealed record FunctionFailureGuidance(string Stage, string Explanation, string EvidenceNeeded,
    string NextStep, string Risk, string SourceUrl, string? AutomaticAction = null);

/// <summary>Offline, versioned explanations. Explanations cannot introduce executable commands.</summary>
public static class FunctionFailureCatalog
{
    public const int Version = 1;
    public static string StageCode(string? code) => code switch
    {
        "BrokerChildSessionMismatch" or "ChildSessionQueryFailed" or "ChildSessionStateUnavailable" => "ChildSessionIdentity",
        "HyperVGuestAgentNotPaired" => "GuestAgentHandshake",
        "GuestOperationFailed" => "GuestAuthentication",
        "HyperVSwitchRequired" => "VirtualNetwork",
        "0x800f081f" or "0x800f0906" => "ComponentSource",
        _ => "StartEnvironment"
    };
    private const string Child = "https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions";
    private const string Host = "https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/install-hyper-v";
    private const string Guest = "https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/manage/manage-windows-virtual-machines-with-powershell-direct";
    public static FunctionFailureGuidance? Find(string? code) => code switch
    {
        "BrokerChildSessionMismatch" => new("会话身份", "父子会话与 Broker 预期身份不一致，不能据此判定系统组件损坏。",
            "父/子会话编号、登录身份、查询原始错误、Broker/Agent版本与哈希、失败发生阶段。",
            "产品组件确实过旧时修复服务；版本一致时导出故障档案定位身份读取，不接管未知会话。", "不可自动放宽身份校验或注销会话。", Child),
        "ChildSessionQueryFailed" or "ChildSessionStateUnavailable" => new("会话查询", "WTS 未返回可信的子会话状态。",
            "原始 Win32 错误、活动控制台、权限、系统版本及服务状态。", "恢复查询权限或在物理控制台运行；未知不作为安装依据。", "不能通过重复启用子会话修复所有查询错误。", Child),
        "BrokerCallerNotActiveConsole" => new("主会话条件", "当前进程不在活动物理控制台会话。", "活动控制台编号和进程会话是否一致。",
            "从本机桌面启动月语，或使用已配置的 Hyper-V 分身。", "提权不改变会话类型。", Child),
        "HyperVGuestAgentNotPaired" => new("来宾 Agent", "虚拟机可能已经运行，但来宾控制通道尚未完成认证。", "VM电源/心跳、Agent进程、部署版本和配对阶段。",
            "先打开控制台；来宾系统可用后使用高级设置的部署/配对功能。", "不重装宿主Hyper-V或绕过配对。", Guest),
        "GuestOperationFailed" => new("来宾认证", "来宾操作未完成，宿主组件安装无法代替来宾登录和服务准备。", "来宾启动阶段、本地管理员凭据验证、PowerShell Direct返回码。",
            "先打开控制台完成Windows初始化，再验证凭据；需要原生控制台的系统保留控制台使用。", "不清空密码或降低认证。", Guest),
        "HyperVSwitchRequired" => new("虚拟网络", "缺少可用交换机，或管理命令未成功读取网络。", "Get-VMSwitch读取结果、vmms状态、交换机及NAT/网段占用。",
            "管理后端就绪后使用一键准备网络，保留现有交换机和主机物理网络。", "不自动重绑物理网卡或重置系统网络。", Host),
        "0x800f081f" or "0x800f0906" => new("Windows组件源", "系统找不到匹配的组件源或无法下载修复内容。", "DISM/CBS错误码、系统版本和镜像版本是否匹配。",
            "检查Windows更新和企业更新策略；需要离线源时使用匹配系统版本的官方镜像。", "不反复重装或下载未知系统DLL。", "https://learn.microsoft.com/en-us/troubleshoot/windows-client/installing-updates-features-roles/fix-windows-update-errors"),
        "HyperVSaveStateGpuUnsupported" or "HyperVGpuSaveUnsupported" => new("GPU共享与保存", "分配GPU分区的虚拟机不支持当前保存状态路径。", "GPU分区与当前电源状态。",
            "使用正常关机，或先关机后在硬件设置关闭GPU共享；不伪报已保存。", "强制断电可能丢失来宾未保存内容。", Host),
        "HyperVManagementMissing" or "HyperVManagementUnavailable" => new("宿主管理", "管理模块缺失与管理查询权限失败需要分别判断。", "组件状态、64位PowerShell实际导入和Get-VM返回结果。",
            "只对已证明缺少的组件执行安装；待重启先重启，权限不足先恢复查询。", "管理文件存在不代表后端可用。", Host),
        _ => null
    };

    public static string Describe(FunctionFailureGuidance guidance) =>
        "\n故障阶段：" + guidance.Stage + "。" + guidance.Explanation + "\n需要核对：" + guidance.EvidenceNeeded +
        "\n建议：" + guidance.NextStep + "\n边界：" + guidance.Risk + "\n依据：" + guidance.SourceUrl;
}
