using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace FloatDesk.Infrastructure.Diagnostics;

public sealed record IncidentSummary(Guid Id, DateTimeOffset OccurredAt, string Code, string Stage, string Conclusion);

/// <summary>Stores bounded technical incident metadata, without user supplied descriptions.</summary>
public sealed partial class IncidentArchive(string directory, string? logDirectory = null)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly string _directory = Path.GetFullPath(directory);
    private readonly string? _logDirectory = logDirectory is null ? null : Path.GetFullPath(logDirectory);

    public async Task<Guid> RecordAsync(string code, string stage, string conclusion, string? untrustedDetail, CancellationToken token)
    {
        // Raw exception messages and paths are never retained, even temporarily in an incident file.
        _ = untrustedDetail;
        if (!Technical().IsMatch(code) || !Technical().IsMatch(stage) || conclusion is not ("Confirmed" or "Suspected" or "Unknown"))
            throw new ArgumentException("InvalidIncidentMetadata");
        var item = new IncidentRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, code, stage, conclusion);
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, item.Id.ToString("N") + ".json");
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(item, Json), token).ConfigureAwait(false);
                File.Move(temporary, path);
                try { PruneCompletedRecords(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { Gate.Release(); }
        return item.Id;
    }

    public async Task ExportAsync(Guid id, string destination, CancellationToken token)
    {
        if (id == Guid.Empty) throw new ArgumentException("InvalidIncidentId", nameof(id));
        var path = Path.Combine(_directory, id.ToString("N") + ".json");
        if (new FileInfo(path).Length > 16 * 1024) throw new InvalidDataException("IncidentTooLarge");
        var item = JsonSerializer.Deserialize<IncidentRecord>(await File.ReadAllTextAsync(path, token).ConfigureAwait(false))
            ?? throw new InvalidDataException("IncidentUnreadable");
        if (!Valid(item, id)) throw new InvalidDataException("IncidentInvalid");
        var full = Path.GetFullPath(destination);
        var temporary = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string? safeEvents = null;
        if (_logDirectory is not null)
        {
            var logBundle = Path.Combine(Path.GetTempPath(), "YueYuIncidentLogs-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                await DiagnosticLogExporter.ExportAsync(_logDirectory, logBundle, new Dictionary<string, object?>(), token).ConfigureAwait(false);
                using var logZip = ZipFile.OpenRead(logBundle);
                if (logZip.GetEntry("events.jsonl") is { Length: <= 2 * 1024 * 1024 } entry)
                { using var reader = new StreamReader(entry.Open()); safeEvents = await reader.ReadToEndAsync(token).ConfigureAwait(false); }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
            finally { if (File.Exists(logBundle)) File.Delete(logBundle); }
        }
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                await WriteAsync(zip, "问题摘要.md", $"# 月语故障档案\n\n错误码：{item.Code}\n阶段：{item.Stage}\n结论：{item.Conclusion}\n时间（UTC）：{item.OccurredAt:O}\n\n本档案只包含已核验的技术元数据；未知原因需进一步检查。\n", token).ConfigureAwait(false);
                await WriteAsync(zip, "检查结果.json", JsonSerializer.Serialize(item, Json), token).ConfigureAwait(false);
                await WriteAsync(zip, "环境概要.json", JsonSerializer.Serialize(new
                { os = Environment.OSVersion.Version.ToString(), architecture = RuntimeInformation.OSArchitecture.ToString(), runtime = Environment.Version.ToString() }, Json), token).ConfigureAwait(false);
                var timeline = string.Join("\n", item.Events.Take(100).Select(entry => JsonSerializer.Serialize(entry)));
                await WriteAsync(zip, "事件时间线.jsonl", timeline, token).ConfigureAwait(false);
                await WriteAsync(zip, "修复尝试.json", JsonSerializer.Serialize(item.Events.Where(entry => entry.Kind == "RepairAttempt").ToArray(), Json), token).ConfigureAwait(false);
                await WriteAsync(zip, "规则与版本.json", "{\"catalog\":\"bundled-v1\"}", token).ConfigureAwait(false);
                await WriteAsync(zip, "相关日志片段/events.jsonl", safeEvents ?? string.Empty, token).ConfigureAwait(false);
                await WriteAsync(zip, "第三方分析说明.md", "请根据错误码与阶段继续排查。未附原始异常、用户路径、密钥或系统转储。", token).ConfigureAwait(false);
                await WriteAsync(zip, "manifest.json", "{\"schemaVersion\":1,\"containsCredentials\":false,\"containsVirtualMachines\":false}", token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, full, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public async Task AppendAsync(Guid id, string kind, string action, string status, string? untrustedDetail, CancellationToken token)
    {
        _ = untrustedDetail;
        if (id == Guid.Empty || !Technical().IsMatch(kind) || !Technical().IsMatch(action) || !Technical().IsMatch(status))
            throw new ArgumentException("InvalidIncidentEvent");
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var path = Path.Combine(_directory, id.ToString("N") + ".json");
            if (new FileInfo(path).Length > 16 * 1024) throw new InvalidDataException("IncidentTooLarge");
            var item = JsonSerializer.Deserialize<IncidentRecord>(await File.ReadAllTextAsync(path, token).ConfigureAwait(false))
                ?? throw new InvalidDataException("IncidentUnreadable");
            if (!Valid(item, id) || item.Events.Count >= 100) throw new InvalidDataException("IncidentEventLimit");
            var updated = item with { Events = [.. item.Events, new(DateTimeOffset.UtcNow, kind, action, status)] };
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(updated, Json), token).ConfigureAwait(false);
                File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { Gate.Release(); }
    }

    public async Task<Guid?> LatestAsync(CancellationToken token)
    {
        if (!Directory.Exists(_directory)) return null;
        foreach (var path in Directory.EnumerateFiles(_directory, "*.json")
            .Where(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            .OrderByDescending(File.GetLastWriteTimeUtc).Take(100))
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) || new FileInfo(path).Length > 16 * 1024) continue;
            try
            {
                var item = JsonSerializer.Deserialize<IncidentRecord>(await File.ReadAllTextAsync(path, token).ConfigureAwait(false));
                if (item is not null && Valid(item, id)) return id;
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        }
        return null;
    }
    public async Task<IncidentSummary?> LatestSummaryAsync(CancellationToken token)
    {
        var id = await LatestAsync(token).ConfigureAwait(false);
        if (id is null) return null;
        var path = Path.Combine(_directory, id.Value.ToString("N") + ".json");
        try
        {
            if (new FileInfo(path).Length > 16 * 1024) return null;
            var item = JsonSerializer.Deserialize<IncidentRecord>(await File.ReadAllTextAsync(path, token).ConfigureAwait(false));
            return item is not null && Valid(item, id.Value)
                ? new(id.Value, item.OccurredAt, item.Code, item.Stage, item.Conclusion) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static async Task WriteAsync(ZipArchive zip, string name, string body, CancellationToken token)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        await writer.WriteAsync(body.AsMemory(), token).ConfigureAwait(false);
    }
    private void PruneCompletedRecords()
    {
        var records = Directory.EnumerateFiles(_directory, "*.json")
            .Where(path => Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        for (var index = 0; index < records.Length; index++)
            if (index >= 100 || File.GetLastWriteTimeUtc(records[index]) < DateTime.UtcNow.AddDays(-30)) File.Delete(records[index]);
    }

    private static bool Valid(IncidentRecord item, Guid id) => item.Id == id &&
        item.OccurredAt <= DateTimeOffset.UtcNow.AddMinutes(1) &&
        item.Code is not null && item.Stage is not null && Technical().IsMatch(item.Code) && Technical().IsMatch(item.Stage) &&
        item.Conclusion is "Confirmed" or "Suspected" or "Unknown" &&
        item.Events is { Count: <= 100 } && item.Events.All(entry =>
            entry is not null && entry.Kind is not null && entry.Action is not null && entry.Status is not null &&
            entry.Time <= DateTimeOffset.UtcNow.AddMinutes(1) && Technical().IsMatch(entry.Kind) &&
            Technical().IsMatch(entry.Action) && Technical().IsMatch(entry.Status));

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,96}$", RegexOptions.CultureInvariant)] private static partial Regex Technical();
    private sealed record IncidentRecord(Guid Id, DateTimeOffset OccurredAt, string Code, string Stage, string Conclusion)
    { public List<IncidentEvent> Events { get; init; } = []; }
    private sealed record IncidentEvent(DateTimeOffset Time, string Kind, string Action, string Status);
}
