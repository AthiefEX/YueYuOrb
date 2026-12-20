using System.Diagnostics;
using System.IO;
using System.Text;
using FloatDesk.Windows.DesktopSessions;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static void VerifyHyperVNetworkPlans()
    {
        var scripts=new[] {HyperVNetworkSetup.ReadStateScript,HyperVNetworkSetup.BuildCreateScript(Guid.NewGuid(),"月语联网-01234567")};
        foreach(var script in scripts)
        {
            var encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
            var command="$text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('"+encoded+"'));$t=$null;$e=$null;[void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$t,[ref]$e);if($e.Count -ne 0){Write-Output 'ScriptParseFailed';exit 1};exit 0";
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){UseShellExecute=false,CreateNoWindow=true};
            start.ArgumentList.Add("-NoProfile");start.ArgumentList.Add("-NonInteractive");start.ArgumentList.Add("-EncodedCommand");start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(command)));
            using var parser=Process.Start(start)!;
            if(!parser.WaitForExit(15000)||parser.ExitCode!=0)throw new InvalidOperationException("Network setup script parse failed.");
        }
        var host=new PowerShellHyperVHost();
        var setup=new HyperVNetworkSetup((script,token)=>
        {
            if(script!=HyperVNetworkSetup.ReadStateScript)throw new InvalidOperationException("Network changes are prohibited by this probe.");
            var readOnly=script.Replace("Start-Service vmms -ErrorAction Stop","throw 'ReadOnlyProbeRequiresRunningService'",StringComparison.Ordinal);
            if(readOnly.Contains("Start-Service",StringComparison.Ordinal))throw new InvalidOperationException("Unexpected mutable service command.");
            return host.RunScriptForManagementAsyncCore(readOnly,token);
        });
        var result=setup.PrepareAsync(null,CancellationToken.None).GetAwaiter().GetResult();
        if(result.Code!="Reused")throw new InvalidOperationException("Expected existing host network for non-mutating verification.");
        Console.WriteLine("hyperv.networkScriptsParse=PASS;realExistingNetworkReuse=PASS;networkCreationExecution=BLOCKED;systemNetworkChanged=NO");
    }
}
