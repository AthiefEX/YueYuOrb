using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FloatDesk.Windows.DesktopSessions;

/// <summary>Owns only temporary folder aliases; existing drive roots are never removed.</summary>
public sealed class HyperVSharedDriveLease : IDisposable
{
    private readonly List<(string Name, string Target, string Journal)> _aliases = [];
    private readonly List<string> _drives = [];
    private int _disposed;
    public IReadOnlyList<string> Drives => _drives;

    public static HyperVSharedDriveLease Create(IEnumerable<string> paths, string? journalDirectory = null)
    {
        var lease = new HyperVSharedDriveLease();
        try
        {
            // Serialize letter allocation across all YueYu processes in this Windows session.
            using var mutex = new Mutex(false, @"Local\YueYuOrb.SharedDriveAllocation");
            try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
            try
            {
                var journal = journalDirectory ?? SharedDriveLeaseJournal.DefaultDirectory;
                _ = SharedDriveLeaseJournal.Recover(journal, QueryTarget, RemoveExact);
                foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (lease._drives.Count >= 16) throw new ArgumentException("最多共享 16 个位置。", nameof(paths));
                    if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                        path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\')
                        throw new ArgumentException("共享位置必须是本地磁盘或文件夹的完整路径。", nameof(paths));
                    var fullPath = Path.GetFullPath(path);
                    if (!Directory.Exists(fullPath)) throw new DirectoryNotFoundException("共享位置不存在或无法访问。");
                    var root = Path.GetPathRoot(fullPath)!;
                    if (string.Equals(fullPath.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        lease._drives.Add(root.ToUpperInvariant());
                        continue;
                    }
                    var letter = Enumerable.Range('D', 'Z' - 'D' + 1).Reverse()
                        .Select(value => $"{(char)value}:")
                        .FirstOrDefault(name => QueryDosDevice(name, new char[32768], 32768) == 0 && Marshal.GetLastWin32Error() == 2)
                        ?? throw new InvalidOperationException("没有可用的临时盘符，请减少共享文件夹。");
                    var target = @"\??\" + fullPath.TrimEnd('\\');
                    var record = SharedDriveLeaseJournal.Write(journal, letter, target);
                    if (!DefineDosDevice(0x1 | 0x8, letter, target)) { var error = Marshal.GetLastWin32Error(); File.Delete(record); throw new Win32Exception(error); }
                    lease._aliases.Add((letter, target, record));
                    lease._drives.Add(letter + "\\");
                }
            }
            finally { mutex.ReleaseMutex(); }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        foreach (var (name, target, journal) in _aliases)
        {
            // EXACT_MATCH prevents removing a mapping another process has replaced.
            if (RemoveExact(name, target))
                try { File.Delete(journal); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _aliases.Clear();
    }

    public static int RecoverOrphans(string? journalDirectory = null)
    {
        using var mutex = new Mutex(false, @"Local\YueYuOrb.SharedDriveAllocation");
        try { if (!mutex.WaitOne(TimeSpan.FromSeconds(2))) return 0; } catch (AbandonedMutexException) { }
        try { return SharedDriveLeaseJournal.Recover(journalDirectory ?? SharedDriveLeaseJournal.DefaultDirectory, QueryTarget, RemoveExact); }
        finally { mutex.ReleaseMutex(); }
    }
    private static bool RemoveExact(string name, string target) => DefineDosDevice(0x1 | 0x2 | 0x4 | 0x8, name, target);
    private static string? QueryTarget(string name)
    {
        var buffer = new char[32768];
        if (QueryDosDevice(name, buffer, buffer.Length) != 0) return new string(buffer).Split('\0')[0];
        var error = Marshal.GetLastWin32Error();
        if (error == 2) return null;
        throw new Win32Exception(error);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DefineDosDevice(uint flags, string deviceName, string targetPath);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, [Out] char[] targetPath, int maxLength);
}
