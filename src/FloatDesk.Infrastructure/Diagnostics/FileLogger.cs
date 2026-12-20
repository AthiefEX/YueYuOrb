using System.Text.Json;
using System.Text;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace FloatDesk.Infrastructure.Diagnostics;

public sealed class FileLogger : IDisposable
{
    private readonly string _directory;
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate;
    private readonly int _maxFilesPerDay;
    private readonly long _maxFileBytes;
    private readonly IncidentArchive? _incidents;
    private bool _disposed;
    private bool _pruned;

    public FileLogger(string directory, long maxFileBytes = 2 * 1024 * 1024, int maxFilesPerDay = 5, IncidentArchive? incidents = null)
    {
        if(maxFileBytes is <512 or >16*1024*1024 || maxFilesPerDay is <1 or >10) throw new ArgumentOutOfRangeException(nameof(maxFileBytes));
        _directory=Path.GetFullPath(directory);_maxFileBytes=maxFileBytes;_maxFilesPerDay=maxFilesPerDay;_gate=Gates.GetOrAdd(_directory,_=>new(1,1));_incidents=incidents;
    }

    public async Task WriteExceptionAsync(string eventName, Exception error, string operation)
    {
        var cause = error.GetBaseException();
        var frames = new StackTrace(cause, false).GetFrames()?.Select(frame => frame.GetMethod()).Where(method => method is not null).Select(method => method!.DeclaringType?.FullName + "." + method.Name).Take(12).ToArray() ?? [];
        await WriteAsync(eventName,new Dictionary<string,object?> { ["errorType"]=error.GetType().FullName,["hresult"]=error.HResult,["innerErrorType"]=cause.GetType().FullName,["innerHresult"]=cause.HResult,["win32Error"]=cause is System.ComponentModel.Win32Exception native?native.NativeErrorCode:null,["operation"]=operation,["stack"]=frames }).ConfigureAwait(false);
        if (_incidents is null) return;
        try
        {
            var id = await _incidents.RecordAsync(DiagnosticLogPolicy.EventName(eventName), DiagnosticLogPolicy.EventName(operation), "Unknown", null, CancellationToken.None).ConfigureAwait(false);
            await _incidents.AppendAsync(id, "ExceptionType", DiagnosticLogPolicy.EventName(error.GetType().Name), "Observed", null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception archiveError) when (archiveError is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { }
    }

    public async Task WriteAsync(
        string eventName,
        IReadOnlyDictionary<string, object?>? properties = null)
    {
        try
        {
            if(_disposed)return;
            var line = JsonSerializer.Serialize(new
            {
                timestampUtc = DateTime.UtcNow,
                eventName = DiagnosticLogPolicy.EventName(eventName),
                properties = DiagnosticLogPolicy.Sanitize(properties)
            });
            var bytes=Encoding.UTF8.GetBytes(line+Environment.NewLine);if(bytes.LongLength>_maxFileBytes)return;
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                Directory.CreateDirectory(_directory);
                if((File.GetAttributes(_directory)&FileAttributes.ReparsePoint)!=0)return;
                if(!_pruned) { foreach(var old in Directory.EnumerateFiles(_directory,"app-*.log").Where(DiagnosticLogPolicy.IsLogFile).Take(512)) if((File.GetAttributes(old)&FileAttributes.ReparsePoint)==0 && File.GetLastWriteTimeUtc(old)<DateTime.UtcNow.AddDays(-7))File.Delete(old);_pruned=true; }
                var prefix="app-"+DateTime.UtcNow.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
                var paths=Enumerable.Range(0,_maxFilesPerDay).Select(index=>Path.Combine(_directory,prefix+(index==0?"":"-"+index.ToString("000",System.Globalization.CultureInfo.InvariantCulture))+".log")).ToArray();
                var path=paths.FirstOrDefault(candidate=>!File.Exists(candidate)||new FileInfo(candidate).Length+bytes.Length<=_maxFileBytes);
                var reset=path is null;path??=paths.OrderBy(File.GetLastWriteTimeUtc).First();
                if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
                using var stream=new FileStream(path,reset?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.Read,4096,FileOptions.Asynchronous);
                await stream.WriteAsync(bytes).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch
        {
            // Diagnostics must not take down the app.
        }
    }

    public void Dispose() { _disposed=true;GC.SuppressFinalize(this); }
}
