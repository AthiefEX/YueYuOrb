using System.Text.Json;

namespace FloatDesk.Infrastructure.Diagnostics;

public sealed record RepairContinuation(int Version, string AppVersion, long BootEpochMinutes, int Scope,
    IReadOnlyList<string> Actions, string State, DateTimeOffset UpdatedAt);

/// <summary>A reminder to verify, never an executable command or permission to replay one.</summary>
public sealed class RepairContinuationStore(string root)
{
    private readonly string _path = Path.Combine(root, "repair-continuation.json");
    private static bool Allowed(string action) => action is "install-webview" or "install-broker" or "repair-terminal" or "enable-child" or "enable-hyperv" or "start-hyperv-services";
    public RepairContinuation? Read()
    {
        try
        {
            if (!File.Exists(_path) || new FileInfo(_path).Length > 16 * 1024 || IsLink(_path)) return null;
            var value = JsonSerializer.Deserialize<RepairContinuation>(File.ReadAllText(_path));
            return value is { Version: 1, AppVersion.Length: > 0 and <= 80, Actions.Count: > 0 and <= 6 } &&
                value.Scope is > 0 and <= 63 && value.Actions.All(Allowed) &&
                value.State is "AwaitingRestart" or "Verified" or "NeedsRepair" or "Unknown" or "PlanChanged" ? value : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return null; }
    }

    public void SavePending(string appVersion, long bootEpochMinutes, int scope, IReadOnlyList<string> actions)
    {
        if (string.IsNullOrWhiteSpace(appVersion) || appVersion.Length > 80 || scope is <= 0 or > 63 ||
            actions.Count is < 1 or > 6 || actions.Any(action => !Allowed(action))) throw new ArgumentException("InvalidRepairContinuation");
        Write(new(1, appVersion, bootEpochMinutes, scope, actions.Distinct(StringComparer.Ordinal).ToArray(), "AwaitingRestart", DateTimeOffset.UtcNow));
    }

    public RepairContinuation? Reconcile(string appVersion, long bootEpochMinutes, int enabledScope, Func<string, bool?> verify)
    {
        var pending = Read();
        if (pending is null) return null;
        if (pending.State == "Verified") return pending;
        string state;
        if (pending.AppVersion != appVersion || (pending.Scope & enabledScope) != pending.Scope) state = "PlanChanged";
        else if (bootEpochMinutes <= 0 || pending.BootEpochMinutes <= 0) state = "Unknown";
        else if (bootEpochMinutes == pending.BootEpochMinutes && pending.State == "AwaitingRestart") return pending;
        else
        {
            var checks = pending.Actions.Select(verify).ToArray();
            state = checks.Any(result => result is null) ? "Unknown" : checks.All(result => result == true) ? "Verified" : "NeedsRepair";
        }
        var updated = pending with { State = state, UpdatedAt = DateTimeOffset.UtcNow };
        Write(updated); return updated;
    }

    public static string Describe(RepairContinuation? value) => value?.State switch
    {
        "AwaitingRestart" => "上次修复等待重启；不会重复执行安装。",
        "Verified" => "上次待重启修复已通过本次状态复查；实际连接仍需启动功能验证。",
        "NeedsRepair" => "上次修复在重启后仍有未就绪项；点击修复可处理项生成新的计划。",
        "PlanChanged" => "程序版本或功能范围已变化；请重新检查并确认当前修复计划。",
        "Unknown" => "待重启修复尚未取得完整验证证据，请检查权限或导出诊断包。",
        _ => string.Empty
    };

    private void Write(RepairContinuation value)
    {
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        if (IsLink(directory) || File.Exists(_path) && IsLink(_path)) throw new IOException("RepairContinuationLink");
        var temporary = Path.Combine(directory, "repair-continuation-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) JsonSerializer.Serialize(stream, value);
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
