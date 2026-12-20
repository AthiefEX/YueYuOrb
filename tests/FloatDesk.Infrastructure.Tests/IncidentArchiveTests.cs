using System.IO.Compression;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class IncidentArchiveTests
{
    [Fact]
    public async Task UnknownFailureExportsEvidenceWithoutSecretOrRawPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(root);
            var id = await archive.RecordAsync("BrokerChildSessionMismatch", "local-session", "Unknown",
                "C:\\Users\\Alice\\secret.txt sk-12345678901234567890", CancellationToken.None);
            var destination = Path.Combine(root, "case.zip");
            Assert.Equal(id, await archive.LatestAsync(CancellationToken.None));
            await archive.ExportAsync(id, destination, CancellationToken.None);
            using var zip = ZipFile.OpenRead(destination);
            Assert.Contains(zip.Entries, entry => entry.FullName == "问题摘要.md");
            Assert.DoesNotContain(zip.Entries, entry => entry.FullName.Contains("secret", StringComparison.OrdinalIgnoreCase));
            using var reader = new StreamReader(zip.GetEntry("问题摘要.md")!.Open());
            var summary = await reader.ReadToEndAsync();
            Assert.Contains("BrokerChildSessionMismatch", summary);
            Assert.DoesNotContain("Alice", summary);
            Assert.DoesNotContain("sk-", summary);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task RecentArchiveSurvivesMalformedPreviousRecord()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, Guid.NewGuid().ToString("N") + ".json"), "not json");
            var archive = new IncidentArchive(root);
            var id = await archive.RecordAsync("CompatibilityScanFailed", "compatibility.scan", "Unknown", null, CancellationToken.None);
            Assert.Equal(id, await new IncidentArchive(root).LatestAsync(CancellationToken.None));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ExportIncludesBoundedTimelineWithoutRawDetails()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(root);
            var id = await archive.RecordAsync("RepairExit5", "compatibility.repair", "Unknown", null, CancellationToken.None);
            await archive.AppendAsync(id, "RepairAttempt", "enable-hyperv", "Failed", "C:\\Users\\Alice\\secret.txt", CancellationToken.None);
            var output = Path.Combine(root, "case.zip");
            await archive.ExportAsync(id, output, CancellationToken.None);
            using var zip = ZipFile.OpenRead(output);
            Assert.Contains(zip.Entries, entry => entry.FullName == "事件时间线.jsonl");
            Assert.Contains(zip.Entries, entry => entry.FullName == "修复尝试.json");
            using var reader = new StreamReader(zip.GetEntry("事件时间线.jsonl")!.Open());
            var text = await reader.ReadToEndAsync();
            Assert.Contains("enable-hyperv", text);
            Assert.DoesNotContain("Alice", text);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ExportRejectsTamperedEventContent()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(root);
            var id = await archive.RecordAsync("RepairExit5", "compatibility.repair", "Unknown", null, CancellationToken.None);
            await archive.AppendAsync(id, "RepairAttempt", "enable-hyperv", "Failed", null, CancellationToken.None);
            var path = Path.Combine(root, id.ToString("N") + ".json");
            var original = await File.ReadAllTextAsync(path);
            await File.WriteAllTextAsync(path, original.Replace("enable-hyperv", "C:\\\\Users\\\\Alice\\\\secret.txt", StringComparison.Ordinal));
            await Assert.ThrowsAsync<InvalidDataException>(() => archive.ExportAsync(id, Path.Combine(root, "bad.zip"), CancellationToken.None));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ArchiveKeepsAtMostOneHundredRecentRecords()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(root);
            for (var index = 0; index < 102; index++)
                _ = await archive.RecordAsync("CompatibilityScanFailed", "compatibility.scan", "Unknown", null, CancellationToken.None);
            Assert.InRange(Directory.EnumerateFiles(root, "*.json").Count(), 1, 100);
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task ExportBundlesSanitizedRecentEvents()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        try
        {
            var line = System.Text.Json.JsonSerializer.Serialize(new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                eventName = "desktop-session.start.failed",
                properties = new { errorCode = "BrokerChildSessionMismatch", message = "C:\\Users\\Alice\\secret sk-12345678901234567890" }
            });
            await File.WriteAllTextAsync(Path.Combine(logs, "app-" + DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".log"), line + "\n");
            var archive = new IncidentArchive(Path.Combine(root, "incidents"), logs);
            var id = await archive.RecordAsync("BrokerChildSessionMismatch", "local-session", "Unknown", null, CancellationToken.None);
            var output = Path.Combine(root, "bundle.zip");
            await archive.ExportAsync(id, output, CancellationToken.None);
            using var zip = ZipFile.OpenRead(output);
            using var reader = new StreamReader(zip.GetEntry("相关日志片段/events.jsonl")!.Open());
            var sanitized = await reader.ReadToEndAsync();
            Assert.Contains("BrokerChildSessionMismatch", sanitized);
            Assert.DoesNotContain("Alice", sanitized);
            Assert.DoesNotContain("sk-", sanitized);
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task LoggedFeatureExceptionCreatesTechnicalIncidentWithoutExceptionMessage()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(Path.Combine(root, "incidents"));
            using var logger = new FileLogger(Path.Combine(root, "logs"), incidents: archive);
            await logger.WriteExceptionAsync("brightness.failed", new InvalidOperationException("secret sk-12345678901234567890"), "SetBrightness");
            var id = await archive.LatestAsync(CancellationToken.None);
            Assert.NotNull(id);
            var output = Path.Combine(root, "case.zip");
            await archive.ExportAsync(id.Value, output, CancellationToken.None);
            using var zip = ZipFile.OpenRead(output);
            using var reader = new StreamReader(zip.GetEntry("问题摘要.md")!.Open());
            Assert.DoesNotContain("secret", await reader.ReadToEndAsync());
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task LatestSummaryReturnsOnlyTechnicalFields()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuIncidentTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var archive = new IncidentArchive(root);
            _ = await archive.RecordAsync("BrokerChildSessionMismatch", "local-session", "Unknown", "secret", CancellationToken.None);
            var summary = await archive.LatestSummaryAsync(CancellationToken.None);
            Assert.Equal("BrokerChildSessionMismatch", summary?.Code);
            Assert.Equal("local-session", summary?.Stage);
        }
        finally { Directory.Delete(root, true); }
    }
}
