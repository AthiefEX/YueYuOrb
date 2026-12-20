using System.Text.Json;

namespace FloatDesk.Windows.Diagnostics;

public sealed record CompatibilityRepairRecord(string Action, DateTimeOffset At, bool Verified, long BootEpochMinutes);
public sealed record CompatibilityHistoryState(int Version, CompatibilityReport? LastReport, IReadOnlyList<CompatibilityRepairRecord> Repairs);

public sealed class CompatibilityHistory(string root)
{
    private readonly string _path = Path.Combine(root, "compatibility-history.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public CompatibilityHistoryState Read()
    {
        try
        {
            if (!File.Exists(_path) || new FileInfo(_path).Length > 1024 * 1024 || (File.GetAttributes(_path) & FileAttributes.ReparsePoint) != 0)
                return new(1, null, []);
            var value = JsonSerializer.Deserialize<CompatibilityHistoryState>(File.ReadAllText(_path));
            if (value is not { Version: 1, Repairs: not null } || value.Repairs.Count > 24 ||
                value.Repairs.Any(repair => repair is null || !IsRepairAction(repair.Action)) ||
                value.LastReport is { } report && (report.Facts is null || report.Findings is null || report.Findings.Count > 256))
                return new(1, null, []);
            return value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(1, null, []); }
    }
    public void Save(CompatibilityReport report, string? repairAction = null, bool verified = false)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (repairAction is not null && !IsRepairAction(repairAction)) throw new ArgumentException("UnsupportedRepairEvidence", nameof(repairAction));
        var directory = Path.GetDirectoryName(_path)!; Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
            (File.Exists(_path) && (File.GetAttributes(_path) & FileAttributes.ReparsePoint) != 0)) throw new IOException("CompatibilityHistoryReparsePoint");
        var old = Read();
        var repairs = repairAction is null ? old.Repairs : old.Repairs.Append(new CompatibilityRepairRecord(repairAction, DateTimeOffset.UtcNow, verified, report.Facts.BootEpochMinutes)).TakeLast(24).ToArray();
        var temporary = Path.Combine(directory, "compatibility-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, new CompatibilityHistoryState(1, report, repairs), Json);
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static bool IsRepairAction(string action) => action is "enable-hyperv" or "start-hyperv-services" or "install-broker" or "enable-child" or "repair-terminal" or "install-webview";
}
