using System.IO.Compression;
using System.Text.Json;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class SupportLogTests
{
    [Fact]
    public async Task LogsAndExportExcludeSecretsBodiesPathsAndUnknownFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYu-Logs-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using (var logger = new FileLogger(root))
                await logger.WriteAsync("test.failure", new Dictionary<string, object?> { ["errorType"] = "InvalidOperationException", ["win32Error"] = 5, ["apiKey"] = "private-key-sentinel", ["message"] = "private-chat-sentinel", ["path"] = @"C:\Users\private-user\secret.txt" });
            var raw = await File.ReadAllTextAsync(Directory.GetFiles(root, "app-*.log").Single()); Assert.DoesNotContain("private-key-sentinel", raw); Assert.DoesNotContain("private-chat-sentinel", raw);
            await File.AppendAllTextAsync(Directory.GetFiles(root, "app-*.log").Single(), JsonSerializer.Serialize(new { timestampUtc = DateTimeOffset.UtcNow, eventName = "legacy.failure", properties = new { errorType = "IOException", message = "legacy-secret-sentinel", apiKey = "legacy-api-sentinel" } }) + "\n");
            await File.WriteAllTextAsync(Path.Combine(root,"secrets.dat"), "do-not-export-sentinel");
            var destination = Path.Combine(root, "support.zip");
            await DiagnosticLogExporter.ExportAsync(root, destination, new Dictionary<string, object?> { ["appVersion"] = "1.4.48", ["apiKey"] = "environment-secret-sentinel" }, CancellationToken.None);
            using var zip = ZipFile.OpenRead(destination); Assert.Equal(3, zip.Entries.Count);
            foreach (var entry in zip.Entries) { using var reader = new StreamReader(entry.Open()); var text = await reader.ReadToEndAsync(); Assert.DoesNotContain("sentinel", text); Assert.DoesNotContain("private-user", text); }
            using var events = new StreamReader(zip.GetEntry("events.jsonl")!.Open()); var exported = await events.ReadToEndAsync(); Assert.Contains("IOException", exported); Assert.Contains("win32Error", exported);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public async Task RotationIsBoundedAndExceptionsDoNotPersistTheirMessage()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYu-LogRotation-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var unrelated=Path.Combine(root,"app-user-custom.log");await File.WriteAllTextAsync(unrelated,"leave-this-file");File.SetLastWriteTimeUtc(unrelated,DateTime.UtcNow.AddDays(-30));
            using var logger = new FileLogger(root, maxFileBytes: 1024, maxFilesPerDay: 3);
            for(var index=0;index<80;index++) await logger.WriteAsync("rotation.test",new Dictionary<string,object?> { ["sequence"] = index });
            await logger.WriteExceptionAsync("error.test",new IOException("secret-message-sentinel"),"ShowSettings");
            Assert.True(File.Exists(unrelated));
            var files = Directory.GetFiles(root,"app-*.log").Where(file=>file!=unrelated).ToArray(); Assert.InRange(files.Length,1,3); Assert.All(files,file=>Assert.InRange(new FileInfo(file).Length,1,1024));
            var output=string.Join('\n',await Task.WhenAll(files.Select(file=>File.ReadAllTextAsync(file)))); Assert.DoesNotContain("sentinel",output); Assert.Contains("IOException",output); Assert.Contains("hresult",output);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public async Task ExportSkipsMalformedEventsRetainsSafeCauseAndHonorsCancellation()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYu-Export-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var logger = new FileLogger(root);
            Exception cause;
            try { throw new System.ComponentModel.Win32Exception(5, "private-message-sentinel"); }
            catch(Exception error) { cause=error; }
            await logger.WriteExceptionAsync("window.failed",new InvalidOperationException("wrapper-sentinel",cause),"ShowSettings");
            var log=Directory.GetFiles(root,"app-*.log").Single();
            await File.AppendAllTextAsync(log,"{\"timestampUtc\":\""+DateTime.UtcNow.ToString("O",System.Globalization.CultureInfo.InvariantCulture)+"\",\"eventName\":\"bad.event\",\"properties\":{\"count\":1,\"count\":2}}\nnot-json\n");
            var old=Path.Combine(root,"app-20000101.log");await File.WriteAllTextAsync(old,"old-event-sentinel");File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-10));
            var zipPath=Path.Combine(root,"diagnostics.zip");await DiagnosticLogExporter.ExportAsync(root,zipPath,new Dictionary<string,object?>(),CancellationToken.None);
            using(var zip=ZipFile.OpenRead(zipPath))
            {
                using var reader=new StreamReader(zip.GetEntry("events.jsonl")!.Open());var text=await reader.ReadToEndAsync();
                Assert.Contains("Win32Exception",text);Assert.Contains("win32Error",text);Assert.Contains(nameof(ExportSkipsMalformedEventsRetainsSafeCauseAndHonorsCancellation),text);Assert.DoesNotContain("sentinel",text);
            }
            using var cancel=new CancellationTokenSource();cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>DiagnosticLogExporter.ExportAsync(root,zipPath,new Dictionary<string,object?>(),cancel.Token));
            Assert.Empty(Directory.GetFiles(root,"*.tmp"));Assert.True(File.Exists(zipPath));
        }
        finally { Directory.Delete(root,true); }
    }
}
