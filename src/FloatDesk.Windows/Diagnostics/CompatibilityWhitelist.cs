using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FloatDesk.Windows.Diagnostics;

public sealed record CompatibilityWhitelistEntry(string Id, string Title, string Evidence, DateTimeOffset ConfirmedAt);

/// <summary>Local user decisions. The diagnostic report itself remains unchanged.</summary>
public sealed class CompatibilityWhitelist
{
    private const int MaxEntries = 256;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _file;
    private readonly List<CompatibilityWhitelistEntry> _items = [];

    public CompatibilityWhitelist(string root)
    {
        _file = Path.Combine(root, "compatibility-whitelist.json");
        try
        {
            if (!File.Exists(_file) || new FileInfo(_file).Length > 128 * 1024) return;
            foreach (var entry in JsonSerializer.Deserialize<List<CompatibilityWhitelistEntry>>(File.ReadAllText(_file)) ?? [])
                if (entry is not null && entry.Id?.Length == 64 && entry.Title?.Length <= 100 && entry.Evidence?.Length <= 500 && _items.Count < MaxEntries)
                    _items.Add(entry);
        }
        catch (JsonException) { /* Invalid local cache never suppresses a finding. */ }
        catch (IOException) { /* A failed read leaves the current scan visible. */ }
        catch (UnauthorizedAccessException) { /* A failed read leaves the current scan visible. */ }
    }

    public IReadOnlyList<CompatibilityWhitelistEntry> Items => _items.AsReadOnly();

    public static bool CanConfirm(CompatibilityFinding finding) => finding.RequiresAcknowledgement ||
        finding.Severity == CompatibilitySeverity.Warning &&
        finding.Code is "DeviceProblem" or "AntiCheatPresent" or "OtherVirtualizers" &&
        !string.IsNullOrWhiteSpace(finding.Identity);

    public bool IsConfirmed(CompatibilityFinding finding) => CanConfirm(finding) && _items.Any(item => item.Id == IdFor(finding));

    public void Confirm(CompatibilityFinding finding)
    {
        if (!CanConfirm(finding)) throw new InvalidOperationException("FindingCannotBeWhitelisted");
        if (IsConfirmed(finding)) return;
        if (_items.Count >= MaxEntries) throw new InvalidOperationException("CompatibilityWhitelistFull");
        _items.Add(new(IdFor(finding), finding.Title, finding.Evidence, DateTimeOffset.UtcNow));
    }

    public void Remove(IEnumerable<string> ids)
    {
        var selected = ids.ToHashSet(StringComparer.Ordinal);
        _items.RemoveAll(item => selected.Contains(item.Id));
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(_items, JsonOptions));
            File.Move(temp, _file, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string IdFor(CompatibilityFinding finding) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(finding.Code + "\n" + finding.Identity + "\n" + finding.Evidence)));
}
