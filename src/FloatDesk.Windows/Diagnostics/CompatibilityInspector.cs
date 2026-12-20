using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace FloatDesk.Windows.Diagnostics;

public static class CompatibilityInspector
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    public static async Task<CompatibilityReport> InspectAsync(CancellationToken token = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(35));
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand"); start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("CompatibilityInspectorUnavailable");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var text = await output.ConfigureAwait(false); await errors.ConfigureAwait(false);
            if (process.ExitCode != 0 || text.Length > 512 * 1024) throw new InvalidOperationException("CompatibilityInspectorFailed");
            var facts = JsonSerializer.Deserialize<CompatibilityFacts>(text, Json) ?? throw new InvalidOperationException("CompatibilityInspectorEmpty");
            return CompatibilityPolicy.Evaluate(facts with
            {
                SupportedWindows = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19045) && RuntimeInformation.OSArchitecture == Architecture.X64,
                BootEpochMinutes = (DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64)).ToUnixTimeSeconds() / 60
            });
        }
        finally { if (!process.HasExited) process.Kill(); }
    }

    internal const string Script = """
        $ErrorActionPreference='Stop'
        [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
        $f=[ordered]@{IsElevated=$false;Edition='Unknown';FeatureEnabled=$null;FeatureQueryError=0;ManagementAvailable=$null;ManagementReadSucceeded=$false;ServicesQuerySucceeded=$false;VmmsInstalled=$false;BrokerServiceState='Missing';VmmsState='Missing';RestartRequired=$false;AntiCheatDetected=$false;AntiCheatServices=@();OtherVirtualizersDetected=$false;OtherVirtualizerServices=@();RecentBugchecks=0;UnexpectedRestarts=0;EventQuerySucceeded=$false;HardwareQuerySucceeded=$false;DriverQuerySucceeded=$false;DeviceProblems=@();Drivers=@();Events=@();FailedQueries=@()}
        $f.IsElevated=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        try{$f.Edition=[string](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').EditionID}catch{$f.FailedQueries+=@('Edition')}
        try{
            $system=Get-CimInstance Win32_ComputerSystem -ErrorAction Stop
            $f.IsVirtualMachine=([string]$system.Model -match 'Virtual|VMware|KVM|HVM|Hyper-V')
            $f.HypervisorPresent=[bool]$system.HypervisorPresent
            $cpu=Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1
            $f.FirmwareVirtualization=[bool]$cpu.VirtualizationFirmwareEnabled
            $os=Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
            $f.AvailableMemoryGiB=[math]::Round([double]$os.FreePhysicalMemory/1MB,2)
            $f.HardwareQuerySucceeded=$true
        }catch{$f.FailedQueries+=@('Hardware')}
        try{
            $feature=Get-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -ErrorAction Stop
            $f.FeatureEnabled=$feature.State -eq 'Enabled'
            if([string]$feature.State -match 'Pending'){$f.RestartRequired=$true}
        }catch{$f.FeatureQueryError=$_.Exception.HResult;$f.FailedQueries+=@('HyperVFeature')}
        $f.RestartRequired=$f.RestartRequired -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired')
        try{
            $module=Get-Module -ListAvailable Hyper-V | Where-Object {$_.Path.StartsWith((Join-Path $PSHOME 'Modules\Hyper-V\'),[StringComparison]::OrdinalIgnoreCase)} | Sort-Object Version -Descending | Select-Object -First 1
            if($null -eq $module){$f.ManagementAvailable=$false}else{Import-Module $module.Path -ErrorAction Stop;Get-Command Hyper-V\Get-VM,Hyper-V\Get-VMSwitch -ErrorAction Stop|Out-Null;$f.ManagementAvailable=$true;Hyper-V\Get-VM -ErrorAction Stop|Out-Null;$f.ManagementReadSucceeded=$true}
        }catch{$f.FailedQueries+=@('HyperVModule')}
        try{
            $services=@(Get-Service -ErrorAction Stop)
            $vmms=$services|Where-Object Name -eq 'vmms'|Select-Object -First 1
            if($vmms){$f.VmmsInstalled=$true;$f.VmmsState=[string]$vmms.Status}
            $broker=$services|Where-Object Name -eq 'YueYuOrbSessionBroker'|Select-Object -First 1
            if($broker){$f.BrokerServiceState=[string]$broker.Status}
            $f.AntiCheatServices=@($services|Where-Object Name -match '^(ACE(-|$)|AntiCheatExpert|EasyAntiCheat|BEService$|vg[ck]$)'|ForEach-Object {([string]$_.Name -replace '[^A-Za-z0-9_-]','')})
            $f.AntiCheatDetected=$f.AntiCheatServices.Count -gt 0
            $f.OtherVirtualizerServices=@($services|Where-Object Name -match '^(VMAuthdService|VMnetDHCP|VMware NAT Service|VBox.*)$'|ForEach-Object {([string]$_.Name -replace '[^A-Za-z0-9_-]','')})
            $f.OtherVirtualizersDetected=$f.OtherVirtualizerServices.Count -gt 0
            $f.ServicesQuerySucceeded=$true
        }catch{$f.FailedQueries+=@('Services')}
        try{$guard=Get-CimInstance -Namespace 'root\Microsoft\Windows\DeviceGuard' -ClassName Win32_DeviceGuard -ErrorAction Stop;$f.VbsRunning=$guard.VirtualizationBasedSecurityStatus -eq 2}catch{$f.FailedQueries+=@('DeviceGuard')}
        try{
            $f.DeviceProblems=@(Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' -ErrorAction Stop | Select-Object -First 32 | ForEach-Object {
                $id=[string]$_.PNPDeviceID
                $hash=''
                if($id.Length -gt 0){$sha=[Security.Cryptography.SHA256]::Create();try{$hash=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($id))).Replace('-','')}finally{$sha.Dispose()}}
                @{DeviceClass=([string]$_.PNPClass -replace '[^A-Za-z0-9_-]','');ErrorCode=[int]$_.ConfigManagerErrorCode;DeviceHash=$hash}
            })
            $f.Drivers=@(Get-CimInstance Win32_PnPSignedDriver -Filter "DeviceClass='NET' OR DeviceClass='MEDIA' OR DeviceClass='DISPLAY'" -ErrorAction Stop | Select-Object -First 64 | ForEach-Object {@{DeviceClass=[string]$_.DeviceClass;Provider=([string]$_.DriverProviderName).Substring(0,[math]::Min(100,([string]$_.DriverProviderName).Length));Version=[string]$_.DriverVersion;IsSigned=[bool]$_.IsSigned}})
            $f.DriverQuerySucceeded=$true
        }catch{$f.FailedQueries+=@('Drivers')}
        try{
            $events=@(Get-WinEvent -FilterHashtable @{LogName='System';StartTime=(Get-Date).AddDays(-7);Id=@(41,1001,6008,7000,7001,7026,219)} -MaxEvents 256 -ErrorAction Stop)
            $f.Events=@($events | Where-Object {$_.ProviderName -in @('Microsoft-Windows-Kernel-Power','Microsoft-Windows-WER-SystemErrorReporting','EventLog','Service Control Manager','Microsoft-Windows-Kernel-PnP')} | Select-Object -First 64 | ForEach-Object {
                $code=$null;$xml=[xml]$_.ToXml()
                foreach($data in @($xml.Event.EventData.Data)){
                    if($data.Name -eq 'BugcheckCode' -and [string]$data.'#text' -match '^\d+$'){$code=[uint32]$data.'#text'}
                    elseif($_.Id -eq 1001 -and [string]$data.'#text' -match '^0x([A-Fa-f0-9]{1,8})\b'){$code=[Convert]::ToUInt32($matches[1],16)}
                }
                @{Time=$_.TimeCreated.ToUniversalTime().ToString('o');Provider=$_.ProviderName;EventId=$_.Id;BugcheckCode=$code}
            })
            $f.RecentBugchecks=@($f.Events|Where-Object {$_.EventId -eq 1001 -and $_.Provider -eq 'Microsoft-Windows-WER-SystemErrorReporting'}).Count
            $f.UnexpectedRestarts=@($f.Events|Where-Object EventId -eq 41).Count
            $f.EventQuerySucceeded=$true
        }catch{
            if($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*'){$f.EventQuerySucceeded=$true}else{$f.FailedQueries+=@('SystemEvents')}
        }
        $f|ConvertTo-Json -Depth 6 -Compress
        """;
}
