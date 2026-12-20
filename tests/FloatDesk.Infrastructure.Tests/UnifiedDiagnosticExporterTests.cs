using System.IO.Compression;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class UnifiedDiagnosticExporterTests
{
    [Fact]
    public async Task OneArchiveContainsSanitizedLogsAndLatestIncident()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuUnifiedDiagnostics-" + Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        try
        {
            using (var logger = new FileLogger(logs))
                await logger.WriteAsync("repair.failed", new Dictionary<string, object?>
                { ["errorCode"] = "BrokerChildSessionMismatch", ["message"] = "private-sentinel" });
            var incidents = new IncidentArchive(Path.Combine(root, "incidents"));
            await incidents.RecordAsync("BrokerChildSessionMismatch", "local-session", "Unknown",
                "private-sentinel", CancellationToken.None);
            var output = Path.Combine(root, "unified.zip");
            await UnifiedDiagnosticExporter.ExportAsync(logs, Path.Combine(root, "incidents"), output,
                new Dictionary<string, object?> { ["osVersion"] = "10.0.19045", ["apiKey"] = "private-sentinel" }, CancellationToken.None);
            using var zip = ZipFile.OpenRead(output);
            Assert.Contains(zip.Entries, entry => entry.FullName == "诊断日志/events.jsonl");
            Assert.Contains(zip.Entries, entry => entry.FullName == "故障档案/问题摘要.md");
            using var reader = new StreamReader(zip.GetEntry("故障档案/问题摘要.md")!.Open());
            Assert.Contains("BrokerChildSessionMismatch", await reader.ReadToEndAsync());
            foreach (var entry in zip.Entries)
            {
                using var text = new StreamReader(entry.Open());
                Assert.DoesNotContain("private-sentinel", await text.ReadToEndAsync());
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
