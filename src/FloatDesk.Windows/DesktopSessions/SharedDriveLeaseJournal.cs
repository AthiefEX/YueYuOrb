using System.Diagnostics;
using System.Text.Json;

namespace FloatDesk.Windows.DesktopSessions;

internal static class SharedDriveLeaseJournal
{
    internal sealed record Entry(int Version, int ProcessId, long ProcessStartedUtcTicks, int SessionId, string Name, string Target);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    internal static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FloatDesk", "desktop-sessions", "shared-drive-leases");

    internal static string Write(string directory, string name, string target)
    {
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("共享盘符记录目录不能是链接。");
        using var process = Process.GetCurrentProcess();
        var entry = new Entry(1, process.Id, process.StartTime.ToUniversalTime().Ticks, process.SessionId, name, target);
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); JsonSerializer.Serialize(file, entry, Json); file.Flush(true); return path;
    }

    internal static int Recover(string directory, Func<string, string?> query, Func<string, string, bool> remove)
    {
        if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return 0;
        var count = 0; using var current = Process.GetCurrentProcess();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Take(256))
        {
            try
            {
                var info = new FileInfo(path); if (info.Length > 16384 || (info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var entry = JsonSerializer.Deserialize<Entry>(file, Json);
                if (entry is null || entry.Version != 1 || entry.ProcessId <= 0 || entry.ProcessStartedUtcTicks <= 0 || entry.SessionId != current.SessionId || entry.Name is null || entry.Target is null || entry.Name.Length != 2 || entry.Name[0] is < 'D' or > 'Z' || entry.Name[1] != ':' || !entry.Target.StartsWith(@"\??\", StringComparison.Ordinal) || !Path.IsPathFullyQualified(entry.Target[4..]) || string.Equals(entry.Target[4..].TrimEnd('\\'), Path.GetPathRoot(entry.Target[4..])?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                var alive = true;
                try { using var owner = Process.GetProcessById(entry.ProcessId); alive = !owner.HasExited && owner.StartTime.ToUniversalTime().Ticks == entry.ProcessStartedUtcTicks; }
                catch (ArgumentException) { alive = false; }
                catch (InvalidOperationException) { alive = false; }
                catch (System.ComponentModel.Win32Exception) { continue; }
                if (alive) continue;
                var actual = query(entry.Name);
                if (actual is not null && !string.Equals(actual, entry.Target, StringComparison.OrdinalIgnoreCase)) continue;
                if (actual is not null && !remove(entry.Name, entry.Target)) continue;
                file.Dispose(); File.Delete(path); if (actual is not null) count++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or System.ComponentModel.Win32Exception) { }
        }
        return count;
    }
}
