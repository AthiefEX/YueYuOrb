using System.Diagnostics;
using System.Text.Json;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class SharedDriveLeaseJournalTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    [Fact]
    public void RecoversDeadOwnersExactAliasButPreservesLiveChangedAndRootMappings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "YueYu-Journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var current = Process.GetCurrentProcess();
        using var child = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) { Arguments = "/c exit 0", UseShellExecute = false, CreateNoWindow = true })!;
        child.WaitForExit();
        var dead = new SharedDriveLeaseJournal.Entry(1, child.Id, 1, current.SessionId, "Z:", @"\??\C:\temp\owned");
        string Write(SharedDriveLeaseJournal.Entry entry)
        { var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json"); File.WriteAllText(path, JsonSerializer.Serialize(entry, Json)); return path; }
        try
        {
            var owned = Write(dead);
            var changed = Write(dead with { Name = "Y:" });
            var root = Write(dead with { Name = "X:", Target = @"\??\C:\" });
            var live = SharedDriveLeaseJournal.Write(directory, "W:", @"\??\C:\temp\live");
            var removed = new List<string>();
            var count = SharedDriveLeaseJournal.Recover(directory, name => name == "Y:" ? @"\??\C:\different" : name == "W:" ? @"\??\C:\temp\live" : dead.Target, (name, target) => { Assert.Equal(dead.Target, target); removed.Add(name); return true; });
            Assert.Equal(1, count); Assert.Equal("Z:", Assert.Single(removed));
            Assert.False(File.Exists(owned)); Assert.True(File.Exists(changed)); Assert.True(File.Exists(root)); Assert.True(File.Exists(live));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void MissingAliasRetiresRecordButRemovalFailureRetainsIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "YueYu-Journal-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        using var current = Process.GetCurrentProcess();
        try
        {
            var path = SharedDriveLeaseJournal.Write(directory, "Z:", @"\??\C:\temp\owned");
            var json = File.ReadAllText(path); using var document = JsonDocument.Parse(json);
            var entry = JsonSerializer.Deserialize<SharedDriveLeaseJournal.Entry>(json, Json)!;
            File.WriteAllText(path, JsonSerializer.Serialize(entry with { ProcessStartedUtcTicks = 1 }, Json));
            Assert.Equal(0, SharedDriveLeaseJournal.Recover(directory, _ => entry.Target, (_, _) => false)); Assert.True(File.Exists(path));
            Assert.Equal(0, SharedDriveLeaseJournal.Recover(directory, _ => null, (_, _) => throw new InvalidOperationException())); Assert.False(File.Exists(path));
        }
        finally { Directory.Delete(directory, true); }
    }
}
