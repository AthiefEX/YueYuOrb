namespace FloatDesk.Infrastructure.Diagnostics;

public sealed class EnvironmentFirstRunState(string directory)
{
    private readonly string _path = Path.Combine(directory, "environment-check-v1.done");
    public bool NeedsCheck => !File.Exists(_path);

    public async Task AcknowledgeAsync(CancellationToken token)
    {
        var root = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(root);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("EnvironmentStateDirectoryRejected");
        var temporary = Path.Combine(root, ".environment-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
                await file.WriteAsync("1"u8.ToArray(), token);
            File.Move(temporary, _path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
