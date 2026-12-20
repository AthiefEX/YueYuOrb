using System.IO.Compression;

namespace FloatDesk.Infrastructure.Diagnostics;

/// <summary>Combines two independently sanitized exporters without copying raw source files.</summary>
public static class UnifiedDiagnosticExporter
{
    private static readonly HashSet<string> LogEntries = ["environment.json", "events.jsonl", "README.txt"];
    private static readonly HashSet<string> IncidentEntries =
    [
        "问题摘要.md", "检查结果.json", "环境概要.json", "事件时间线.jsonl", "修复尝试.json",
        "规则与版本.json", "相关日志片段/events.jsonl", "第三方分析说明.md", "manifest.json"
    ];

    public static async Task ExportAsync(string logDirectory, string incidentDirectory, string destination,
        IReadOnlyDictionary<string, object?> environment, CancellationToken token)
    {
        var temporaryRoot = Path.Combine(Path.GetTempPath(), "YueYuUnified-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryRoot);
        var output = Path.GetFullPath(destination);
        var temporaryOutput = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var logPath = Path.Combine(temporaryRoot, "logs.zip");
            await DiagnosticLogExporter.ExportAsync(logDirectory, logPath, environment, token).ConfigureAwait(false);
            var incident = new IncidentArchive(incidentDirectory);
            var incidentId = await incident.LatestAsync(token).ConfigureAwait(false);
            string? incidentPath = null;
            if (incidentId is { } id)
            {
                incidentPath = Path.Combine(temporaryRoot, "incident.zip");
                await incident.ExportAsync(id, incidentPath, token).ConfigureAwait(false);
            }
            using (var file = new FileStream(temporaryOutput, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                await CopyEntriesAsync(logPath, zip, "诊断日志/", LogEntries, token).ConfigureAwait(false);
                if (incidentPath is not null)
                    await CopyEntriesAsync(incidentPath, zip, "故障档案/", IncidentEntries, token).ConfigureAwait(false);
                using var writer = new StreamWriter(zip.CreateEntry("README.txt").Open());
                await writer.WriteAsync("月语悬浮球诊断包。包含脱敏技术事件、环境概要和最近的故障档案；没有故障档案时仅包含诊断日志。不会自动上传。".AsMemory(), token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporaryOutput, output, true);
        }
        finally
        {
            if (File.Exists(temporaryOutput)) File.Delete(temporaryOutput);
            Directory.Delete(temporaryRoot, true);
        }
    }

    private static async Task CopyEntriesAsync(string source, ZipArchive destination, string prefix,
        HashSet<string> allowed, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(source);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!allowed.Contains(entry.FullName) || entry.Length > 2 * 1024 * 1024 ||
                (total += entry.Length) > 5 * 1024 * 1024)
                throw new InvalidDataException("DiagnosticEntryRejected");
            await using var input = entry.Open();
            await using var output = destination.CreateEntry(prefix + entry.FullName).Open();
            await input.CopyToAsync(output, token).ConfigureAwait(false);
        }
    }
}
