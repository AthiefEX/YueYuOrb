using System.Text.Json;

namespace FloatDesk.Infrastructure.Diagnostics;

public enum RepairOutcome { Solved, Unverified, Failed, Denied, Cancelled, RestartRequired, Conflict }

/// <summary>Serial, bounded execution of fixed repair actions; a zero exit code is never proof of repair.</summary>
public sealed class RepairTransaction : IDisposable
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly Dictionary<Guid, (string Action, RepairOutcome Result, bool Loaded)> _completed = [];
    private readonly string? _journalDirectory;
    public RepairTransaction(string? journalDirectory = null)
    {
        _journalDirectory = journalDirectory is null ? null : Path.GetFullPath(journalDirectory);
        if (_journalDirectory is null || !Directory.Exists(_journalDirectory)) return;
        foreach (var path in Directory.EnumerateFiles(_journalDirectory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).Take(32))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id)) continue;
            try
            {
                if (new FileInfo(path).Length > 4096 || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                { _completed[id] = (string.Empty, RepairOutcome.Conflict, true); continue; }
                var entry = JsonSerializer.Deserialize<JournalEntry>(File.ReadAllText(path));
                _completed[id] = entry is { } valid && valid.Id == id && Allowed(valid.Action)
                    ? (valid.Action, RepairOutcome.Unverified, true)
                    : (string.Empty, RepairOutcome.Conflict, true);
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
            { _completed[id] = (string.Empty, RepairOutcome.Conflict, true); }
        }
    }
    public void Dispose() { } // The process-wide repair gate outlives individual coordinators.

    public async Task<RepairOutcome> ExecuteAsync(Guid id, string action, Func<bool> authorized,
        Func<CancellationToken, Task<int>> run, Func<CancellationToken, Task<bool>> verify, CancellationToken token)
    {
        if (id == Guid.Empty || !Allowed(action))
            return RepairOutcome.Denied;
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_completed.TryGetValue(id, out var previous)) return previous.Action == action ? previous.Result : RepairOutcome.Conflict;
            if (_journalDirectory is not null)
            {
                var existing = Path.Combine(_journalDirectory, id.ToString("N") + ".json");
                if (File.Exists(existing))
                {
                    try
                    {
                        if (new FileInfo(existing).Length > 4096 || (File.GetAttributes(existing) & FileAttributes.ReparsePoint) != 0)
                            return RepairOutcome.Conflict;
                        var prior = JsonSerializer.Deserialize<JournalEntry>(File.ReadAllText(existing));
                        return prior is { } valid && valid.Id == id && valid.Action == action && Allowed(valid.Action)
                            ? RepairOutcome.Unverified : RepairOutcome.Conflict;
                    }
                    catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
                    { return RepairOutcome.Conflict; }
                }
            }
            if (!authorized()) return RepairOutcome.Denied;
            try { Save(new(id, action, RepairOutcome.Unverified)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return RepairOutcome.Failed; }
            RepairOutcome result;
            try
            {
                var exit = await run(token).ConfigureAwait(false);
                result = exit switch
                {
                    3010 => RepairOutcome.RestartRequired,
                    1223 => RepairOutcome.Cancelled,
                    0 => await verify(token).ConfigureAwait(false) ? RepairOutcome.Solved : RepairOutcome.Unverified,
                    _ => RepairOutcome.Failed
                };
            }
            catch (OperationCanceledException) { result = RepairOutcome.Cancelled; }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
            { result = RepairOutcome.Cancelled; }
            catch (Exception) { result = RepairOutcome.Failed; }
            if (_completed.Count >= 32) _completed.Remove(_completed.Keys.First());
            _completed[id] = (action, result, false);
            try { Save(new(id, action, result)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return RepairOutcome.Unverified; }
            return result;
        }
        finally { Gate.Release(); }
    }
    private static bool Allowed(string action) => action is "install-webview" or "install-broker" or "enable-child" or "repair-terminal" or "enable-hyperv" or "start-hyperv-services";
    private void Save(JournalEntry entry)
    {
        if (_journalDirectory is null) return;
        Directory.CreateDirectory(_journalDirectory);
        var path = Path.Combine(_journalDirectory, entry.Id.ToString("N") + ".json");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(entry)); File.Move(temporary, path, true);
            foreach (var old in Directory.EnumerateFiles(_journalDirectory, "*.json")
                .Where(file => Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _) &&
                    (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(File.GetLastWriteTimeUtc).Skip(32)) File.Delete(old);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private sealed record JournalEntry(Guid Id, string Action, RepairOutcome Outcome);
}
