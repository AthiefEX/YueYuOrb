using System.Diagnostics;
using System.Text;

namespace FloatDesk.Windows.Diagnostics;

/// <summary>Downloads only Microsoft's bootstrapper, verifies Windows trust before executing it.</summary>
public sealed class OfficialWebViewInstaller(HttpClient client,Func<string,CancellationToken,Task<bool>>? verifySignature=null)
{
    private static readonly Uri DownloadUri=new("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
    private readonly Func<string,CancellationToken,Task<bool>> _verify=verifySignature??VerifyMicrosoftSignatureAsync;

    public async Task<int> InstallAsync(CancellationToken token)
    {
        var directory=Path.Combine(Path.GetTempPath(),"YueYu-WebView-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path=Path.Combine(directory,"MicrosoftEdgeWebview2Setup.exe");
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(60));
            using(var response=await client.GetAsync(DownloadUri,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var actual=response.RequestMessage?.RequestUri??DownloadUri;
                if(actual.Scheme!=Uri.UriSchemeHttps||!(actual.Host.Equals("microsoft.com",StringComparison.OrdinalIgnoreCase)||actual.Host.EndsWith(".microsoft.com",StringComparison.OrdinalIgnoreCase)||actual.Host.EndsWith(".msedge.net",StringComparison.OrdinalIgnoreCase)))throw new EnvironmentRepairException("InstallerDownloadOriginRejected");
                if(response.Content.Headers.ContentLength is >16*1024*1024)throw new EnvironmentRepairException("InstallerTooLarge");
                await using var destination=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous);
                await using var source=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                var buffer=new byte[65536];long total=0;int read;
                while((read=await source.ReadAsync(buffer,timeout.Token).ConfigureAwait(false))!=0)
                {total+=read;if(total>16*1024*1024)throw new EnvironmentRepairException("InstallerTooLarge");await destination.WriteAsync(buffer.AsMemory(0,read),timeout.Token).ConfigureAwait(false);}
                if(total<2)throw new EnvironmentRepairException("InstallerEmpty");
            }
            // Hold the file against replacement while Windows checks its Authenticode
            // signature and while the verified image is launched.
            using var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!await _verify(path,timeout.Token).ConfigureAwait(false))throw new EnvironmentRepairException("InstallerSignatureRejected");
            token.ThrowIfCancellationRequested();
            var start=new ProcessStartInfo(path){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden};start.ArgumentList.Add("/silent");start.ArgumentList.Add("/install");
            using var process=Process.Start(start)??throw new InvalidOperationException("InstallerNotStarted");
            using var wait=new CancellationTokenSource(TimeSpan.FromMinutes(5));
            await process.WaitForExitAsync(wait.Token).ConfigureAwait(false);
            return process.ExitCode;
        }
        finally
        {
            try { if(File.Exists(path))File.Delete(path);if(!Directory.EnumerateFileSystemEntries(directory).Any())Directory.Delete(directory); }
            catch(Exception error)when(error is IOException or UnauthorizedAccessException){ }
        }
    }
    private static async Task<bool> VerifyMicrosoftSignatureAsync(string path,CancellationToken token)
    {
        var escaped=path.Replace("'","''",StringComparison.Ordinal);
        var script="$ErrorActionPreference='Stop'; $s=Get-AuthenticodeSignature -LiteralPath '"+escaped+"'; if($s.Status -ne 'Valid' -or $s.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -ne 'Microsoft Corporation'){exit 1}; exit 0";
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.ArgumentList.Add("-NoProfile");start.ArgumentList.Add("-NonInteractive");start.ArgumentList.Add("-EncodedCommand");start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        using var process=Process.Start(start)??throw new InvalidOperationException("SignatureVerifierUnavailable");
        var output=process.StandardOutput.ReadToEndAsync(token);var errors=process.StandardError.ReadToEndAsync(token);
        try { await process.WaitForExitAsync(token).ConfigureAwait(false);await Task.WhenAll(output,errors).ConfigureAwait(false);return process.ExitCode==0; }
        finally { if(!process.HasExited)process.Kill(); }
    }
}
