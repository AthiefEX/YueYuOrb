using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace FloatDesk.Infrastructure.Diagnostics;

public static class DiagnosticLogExporter
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented=true };
    public static async Task ExportAsync(string logDirectory,string destination,IReadOnlyDictionary<string,object?> environment,CancellationToken token)
    {
        var full=Path.GetFullPath(destination);var temporary=full+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.Asynchronous))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create,leaveOpen:false))
            {
                await WriteAsync(zip,"environment.json",JsonSerializer.Serialize(DiagnosticLogPolicy.Sanitize(environment),Indented),token).ConfigureAwait(false);
                var events=zip.CreateEntry("events.jsonl");using var output=new StreamWriter(events.Open(),new UTF8Encoding(false));long count=0;
                if(Directory.Exists(logDirectory)&&(File.GetAttributes(logDirectory)&FileAttributes.ReparsePoint)==0)
                foreach(var path in Directory.EnumerateFiles(logDirectory,"app-*.log").Where(path=>DiagnosticLogPolicy.IsLogFile(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0&&File.GetLastWriteTimeUtc(path)>=DateTime.UtcNow.AddDays(-7)).OrderByDescending(File.GetLastWriteTimeUtc).Take(12))
                {
                    token.ThrowIfCancellationRequested(); using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);var tail=input.Length>512*1024;if(tail)input.Seek(-512*1024,SeekOrigin.End);using var reader=new StreamReader(input);if(tail)_=await reader.ReadLineAsync(token).ConfigureAwait(false);
                    while(await reader.ReadLineAsync(token).ConfigureAwait(false) is {} line)
                    {
                        token.ThrowIfCancellationRequested();if(line.Length>16384)continue;
                        try
                        {
                            using var json=JsonDocument.Parse(line,new(){MaxDepth=16});var root=json.RootElement;
                            if(!root.TryGetProperty("timestampUtc",out var time)||!DateTimeOffset.TryParse(time.GetString(),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var timestamp)||timestamp<DateTimeOffset.UtcNow.AddDays(-7))continue;
                            if(!root.TryGetProperty("eventName",out var name)||name.ValueKind!=JsonValueKind.String)continue;
                            var properties=root.TryGetProperty("properties",out var props)&&props.ValueKind==JsonValueKind.Object?props.EnumerateObject().ToDictionary(item=>item.Name,item=>(object?)item.Value.Clone()):null;
                            var safe=JsonSerializer.Serialize(new{timestampUtc=timestamp,eventName=DiagnosticLogPolicy.EventName(name.GetString()??""),properties=DiagnosticLogPolicy.Sanitize(properties)});
                            count+=Encoding.UTF8.GetByteCount(safe)+1;if(count>2*1024*1024)break;await output.WriteLineAsync(safe.AsMemory(),token).ConfigureAwait(false);
                        }
                        catch(Exception error)when(error is JsonException or InvalidOperationException or FormatException or ArgumentException){ }
                    }
                    if(count>2*1024*1024)break;
                }
                await output.FlushAsync(token).ConfigureAwait(false);
                output.Dispose();
                await WriteAsync(zip,"README.txt","月语悬浮球诊断包。仅包含最近7天的受限技术事件及环境概要；旧日志重新过滤，不包含原始异常消息、完整路径、密钥、聊天/笔记、浏览器状态、证书或虚拟机。时间戳为UTC。最多12个日志文件尾部片段，总事件输出最多2MiB。",token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();File.Move(temporary,full,true);
        }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
    }
    private static async Task WriteAsync(ZipArchive zip,string name,string value,CancellationToken token)
    { using var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));await writer.WriteAsync(value.AsMemory(),token).ConfigureAwait(false); }
}
