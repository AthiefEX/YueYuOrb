using System.ComponentModel;

namespace FloatDesk.Windows.DesktopSessions;

/// <summary>
/// Reads the Win32 error behind a failed child-session existence probe. The probe used to throw on any
/// code it did not recognise, which turned "this machine will not let me look" into "the environment
/// failed to start" with an English message and no way forward. Two answers are enough:
/// the session is gone (keep waiting, it is normal while one is being created or torn down), or the
/// query itself was refused (stop, and tell the user what to do about it).
/// </summary>
public static class ChildSessionQueryFailure
{
    public const int ErrorAccessDenied = 5;
    public const int ErrorFileNotFound = 2;
    public const int ErrorInvalidParameter = 87;
    public const int ErrorCtxWinStationNotFound = 7022;

    /// <summary>The session is not there. Nothing is wrong with the machine.</summary>
    public static bool IsMissing(int error) =>
        error is 0 or ErrorFileNotFound or ErrorInvalidParameter or ErrorCtxWinStationNotFound or 1168;

    /// <summary>
    /// Why the probe could not answer. Never returns an empty string, so it can be appended to a message
    /// that the settings page shows as-is.
    /// </summary>
    public static string Describe(int error) => error switch
    {
        0 => "查询成功",
        ErrorAccessDenied =>
            "拒绝访问（Win32 5）：当前权限无法核验该会话，需要以管理员身份运行月语",
        ErrorInvalidParameter =>
            "参数或会话标识无效（Win32 87），可能是会话已结束或系统不支持当前查询",
        ErrorCtxWinStationNotFound =>
            "系统里没有这个会话（Win32 7022），它可能已被注销",
        ErrorFileNotFound =>
            "系统里没有这个会话（Win32 2），它可能已被注销",
        _ => $"Win32 错误 {error}：{SystemMessage(error)}"
    };

    /// <summary>
    /// The refusal raised before a launch, when the launcher cannot tell whether a child session already
    /// belongs to someone else. Refusing is the safe answer: this product must never take over a session
    /// it did not create.
    /// </summary>
    public static string ForRefusal(int error) =>
        $"无法核验系统里是否已有子会话：{Describe(error)}。" +
        "为避免接管不属于本进程的会话，本次启动已拒绝。" +
        "请以管理员身份运行月语后重试，或先注销系统里遗留的子会话。";

    /// <summary>The failure raised while waiting for a session that the machine should have created.</summary>
    public static string ForWait(int error) =>
        $"无法查询子会话状态：{Describe(error)}。" +
        "请确认系统已启用「Windows 子会话」（需要重启生效），并以管理员身份运行月语；" +
        "如果远程桌面被系统策略禁用，子会话也无法创建。";

    private static string SystemMessage(int error)
    {
        try
        {
            var message = new Win32Exception(error).Message;
            return string.IsNullOrWhiteSpace(message) ? "系统未提供说明" : message;
        }
        catch (Exception)
        {
            return "系统未提供说明";
        }
    }
}
