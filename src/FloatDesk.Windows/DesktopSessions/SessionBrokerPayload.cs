using System.Security.Cryptography;

namespace FloatDesk.Windows.DesktopSessions;

public static class SessionBrokerPayload
{
    public static IReadOnlyList<string> RequiredFiles { get; } = Array.AsReadOnly(new[]
    {
        "broker/YueYuOrb.SessionBroker.exe", "agent/YueYuOrb.SessionAgent.exe", "agent/YueYuOrb.SessionAgent.dll",
        "agent/YueYuOrb.SessionAgent.exe.sha256", "agent/FloatDesk.Windows.dll", "agent/FloatDesk.Core.dll"
    });
    public static string InstalledRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "YueYuOrb", "desktop-sessions");
    public static bool Matches(string packagedRoot, string installedRoot)
    {
        try
        {
            foreach (var relative in RequiredFiles)
            {
                var source = new FileInfo(Path.Combine(packagedRoot, relative));
                var target = new FileInfo(Path.Combine(installedRoot, relative));
                if (!source.Exists || !target.Exists || source.Length != target.Length || source.Length > 256L * 1024 * 1024 ||
                    (source.Attributes & FileAttributes.ReparsePoint) != 0 || (target.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                using var first = source.OpenRead(); using var second = target.OpenRead();
                if (!SHA256.HashData(first).AsSpan().SequenceEqual(SHA256.HashData(second))) return false;
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
}
