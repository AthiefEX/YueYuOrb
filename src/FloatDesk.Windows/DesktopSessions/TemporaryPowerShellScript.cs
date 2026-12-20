using System.Text;
using System.Security.Cryptography;

namespace FloatDesk.Windows.DesktopSessions;

/// <summary>Large scripts avoid the Windows command-line limit; the open handle denies edits until execution ends.</summary>
internal sealed class TemporaryPowerShellScript : IDisposable
{
    private readonly FileStream? _file;
    public string Path { get; }
    public TemporaryPowerShellScript(string script)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "YueYuManagement-" + Guid.NewGuid().ToString("N") + ".ps1");
        try
        {
            var encoding = new UTF8Encoding(true);
            var content = encoding.GetPreamble().Concat(encoding.GetBytes("[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false);\n" + script)).ToArray();
            using (var write = new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { write.Write(content); write.Flush(true); }
            _file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(content), SHA256.HashData(_file)))
                throw new IOException("PowerShellScriptChanged");
        }
        catch { _file?.Dispose(); File.Delete(Path); throw; }
    }
    public void Dispose()
    {
        _file?.Dispose();
        try { File.Delete(Path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
