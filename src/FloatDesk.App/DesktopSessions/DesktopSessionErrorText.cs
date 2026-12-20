namespace FloatDesk.App.DesktopSessions;

/// <summary>
/// Turns the codes the desktop-session backends raise into something a user can act on. They used to be
/// shown as-is — "桌面环境启动失败：ChildSessionsDisabled" — which tells the person nothing about what to
/// change on their machine.
/// </summary>
public static class DesktopSessionErrorText
{
    public static string Describe(string? code) => code switch
    {
        "BrokerChildSessionMismatch" => "主程序与独立探针查到的子会话不同，已安全停止。请导出本次诊断日志；不会接管未知会话。",
        "ParentProbeChildNotVisible" => "子会话已由主程序观察到，但独立探针暂未看到。请重试；反复出现时导出日志以核对会话编号。",
        "ParentProbeQueryFailed" => "独立探针无法查询子会话。请导出日志查看原生错误码；重复安装 Hyper-V 不能修复本地会话查询。",
        "ParentProbeProtocolMismatch" or "BrokerRepairRequired" => "本地分身组件与当前便携包不一致。请在关于 → 环境修复中安装/修复本地分身服务，再重试。",
        "ParentProbeCallerReused" or "ParentProbeCallerIdentityMismatch" or "ParentProbePeerMismatch" => "本地分身调用者身份复核失败，已停止启动；请重新打开月语并导出日志。",
        "ChildSessionsDisabled" =>
            "系统尚未允许「Windows 子会话」。请打开设置 → 关于 → 环境修复，以管理员授权开启后复查；" +
            "如果系统要求重启，请保存工作后重启电脑。",
        "ChildSessionsUnavailable" =>
            "当前系统没有 WTS 子会话能力：需要 Windows 10 1607 及以上的完整版系统，" +
            "精简版或服务器核心安装不提供。",
        "ChildSessionStateUnavailable" =>
            "无法读取系统子会话开关，可能被组策略限制；请以管理员身份运行月语后重试。",
        "UnsupportedBackend" =>
            "该环境的后端类型不受当前版本支持。",
        "ManagedOnlyUnsupported" =>
            "当前后端不支持“仅受限启动”策略，请改用环境默认策略。",
        null or "" => "桌面环境准备失败，系统没有给出原因。",
        _ => code
    };
}
