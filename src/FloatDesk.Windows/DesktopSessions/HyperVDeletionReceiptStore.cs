using System.Text.Json;

namespace FloatDesk.Windows.DesktopSessions;

/// <summary>Local deletion receipts are excluded from user-data export and diagnostic content.</summary>
public sealed class HyperVDeletionReceiptStore(string directory)
{
    public void Save(HyperVVmDeletionPlan plan)
    {
        HyperVVmDeletion.Validate(plan);
        Directory.CreateDirectory(directory);
        AssertNoLink(directory);
        var target = Path.Combine(directory, plan.VmId.ToString("N") + ".json");
        if (File.Exists(target)) AssertNoLink(target);
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) JsonSerializer.Serialize(file, plan, HyperVVmDeletion.Json);
            File.Move(temp, target, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public IReadOnlyList<HyperVVmDeletionPlan> ReadPending()
    {
        if (!Directory.Exists(directory)) return [];
        AssertNoLink(directory);
        var plans = new List<HyperVVmDeletionPlan>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Take(128))
        {
            try
            {
                AssertNoLink(path);
                if (new FileInfo(path).Length > 4 * 1024 * 1024) continue;
                var plan = HyperVVmDeletion.ParsePlan(File.ReadAllText(path));
                if (Path.GetFileNameWithoutExtension(path) == plan.VmId.ToString("N")) plans.Add(plan);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException) { }
        }
        return plans;
    }
    public void Complete(Guid vmId)
    {
        var path = Path.Combine(directory, vmId.ToString("N") + ".json");
        if (File.Exists(path)) { AssertNoLink(directory); AssertNoLink(path); File.Delete(path); }
    }
    private static void AssertNoLink(string path)
    {
        for (var current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("HyperVDeletionReceiptLink");
    }
}
