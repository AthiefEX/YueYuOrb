using System.Diagnostics;

namespace FloatDesk.Windows.DesktopSessions;

public sealed record HyperVFeatureOperationResult(bool Succeeded, bool RestartRequired, int ExitCode);
public sealed record HyperVFeatureStatus(
    bool FeatureEnabled,
    bool HypervisorLaunchEnabled,
    bool HypervisorRunning,
    bool ManagementToolsAvailable,
    bool RestartRequired,
    string? Detail)
{
    public int FeatureQueryExitCode { get; init; }
    public int BootQueryExitCode { get; init; }
    public bool QueriesSucceeded => FeatureQueryExitCode == 0 && BootQueryExitCode == 0;
}

public static class HyperVFeatureManagement
{
    public static ProcessStartInfo CreateServiceStartCommand()
    {
        var command = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand" }) command.ArgumentList.Add(argument);
        command.ArgumentList.Add(Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "$ErrorActionPreference='Stop';try{$s=Get-Service vmms -ErrorAction Stop;if($s.Status -ne 'Running'){Start-Service vmms -ErrorAction Stop};$s=Get-Service vmms;if($s.Status -ne 'Running'){exit 1062};exit 0}catch{exit 51005}")));
        return command;
    }

    // A fixed script, with no user-supplied arguments, keeps all feature operations under one UAC.
    public static ProcessStartInfo CreatePreparationCommand(bool captureProgress = false)
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = !captureProgress,
            Verb = captureProgress ? "" : "runas",
            CreateNoWindow = captureProgress,
            RedirectStandardOutput = captureProgress,
            RedirectStandardError = captureProgress,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        command.ArgumentList.Add("-NoLogo");
        command.ArgumentList.Add("-NoProfile");
        command.ArgumentList.Add("-NonInteractive");
        command.ArgumentList.Add("-EncodedCommand");
        command.ArgumentList.Add(Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(PreparationScript)));
        if (captureProgress) command.StandardOutputEncoding = System.Text.Encoding.UTF8;
        return command;
    }

    internal const string PreparationScript = """
        $ErrorActionPreference='Stop'
        [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
        $failureCode=51001
        try {
            # Check feature support before changing this computer. Never emulate Hyper-V on Home.
            $role=Get-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -ErrorAction Stop
            if($null -eq $role){exit 50}
            $restart=$role.State -eq 'EnablePending'
            foreach($feature in @('Microsoft-Hyper-V-All','Microsoft-Hyper-V-Tools-All','Microsoft-Hyper-V-Management-PowerShell')) {
                $failureCode=51002
                $stage=switch($feature){'Microsoft-Hyper-V-All'{'Role'} 'Microsoft-Hyper-V-Tools-All'{'Tools'} default{'PowerShell'}}
                Write-Output "STAGE:$stage"
                & "$env:SystemRoot\System32\dism.exe" /English /Online /Enable-Feature "/FeatureName:$feature" /All /NoRestart | ForEach-Object {
                    if([string]$_ -match '(\d+(?:\.\d+)?)\s*%'){Write-Output "PROGRESS:${stage}:$($matches[1])"}
                }
                $result=$LASTEXITCODE
                if($result -eq 3010){$restart=$true}
                elseif($result -ne 0){exit $result}
                if((Get-WindowsOptionalFeature -Online -FeatureName $feature -ErrorAction Stop).State -eq 'EnablePending'){$restart=$true}
            }
            $failureCode=51003
            Write-Output 'STAGE:Boot'
            & "$env:SystemRoot\System32\bcdedit.exe" /set '{current}' hypervisorlaunchtype auto
            if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
            if($restart){exit 3010}
            $failureCode=51004
            Write-Output 'STAGE:Verify'
            Import-Module Hyper-V -ErrorAction Stop
            Get-Command Get-VM,Get-VMSwitch,New-VM -ErrorAction Stop | Out-Null
            # Do not change networks, existing VMs or unrelated Windows services.
            $failureCode=51005
            $service=Get-Service vmms -ErrorAction Stop
            if($service.Status -ne 'Running'){Start-Service vmms -ErrorAction Stop}
            exit 0
        } catch { exit $failureCode }
        """;

    public static ProcessStartInfo CreateCommand(bool enable)
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "dism.exe"),
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        command.ArgumentList.Add("/Online");
        command.ArgumentList.Add(enable ? "/Enable-Feature" : "/Disable-Feature");
        command.ArgumentList.Add("/FeatureName:Microsoft-Hyper-V-All");
        if (enable)
            command.ArgumentList.Add("/All");
        command.ArgumentList.Add("/NoRestart");
        return command;
    }

    public static ProcessStartInfo CreateManagementToolsCommand()
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "dism.exe"),
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        command.ArgumentList.Add("/Online");
        command.ArgumentList.Add("/Enable-Feature");
        command.ArgumentList.Add("/FeatureName:Microsoft-Hyper-V-Management-PowerShell");
        command.ArgumentList.Add("/All");
        command.ArgumentList.Add("/NoRestart");
        return command;
    }

    public static ProcessStartInfo CreateBootConfigurationCommand(bool enable)
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "bcdedit.exe"),
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        command.ArgumentList.Add("/set");
        command.ArgumentList.Add("{current}");
        command.ArgumentList.Add("hypervisorlaunchtype");
        command.ArgumentList.Add(enable ? "auto" : "off");
        return command;
    }

    public static ProcessStartInfo CreateFeatureQueryCommand()
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "dism.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        command.ArgumentList.Add("/Online");
        command.ArgumentList.Add("/English");
        command.ArgumentList.Add("/Get-FeatureInfo");
        command.ArgumentList.Add("/FeatureName:Microsoft-Hyper-V-All");
        return command;
    }

    public static ProcessStartInfo CreateBootQueryCommand()
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "bcdedit.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        command.ArgumentList.Add("/enum");
        command.ArgumentList.Add("{current}");
        return command;
    }

    public static ProcessStartInfo CreateSystemInfoCommand()
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "systeminfo.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        command.ArgumentList.Add("/FO");
        command.ArgumentList.Add("LIST");
        return command;
    }

    public static ProcessStartInfo CreateManagementToolsQueryCommand()
    {
        var command = new ProcessStartInfo
        {
            FileName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        command.ArgumentList.Add("-NoLogo");
        command.ArgumentList.Add("-NoProfile");
        command.ArgumentList.Add("-NonInteractive");
        command.ArgumentList.Add("-ExecutionPolicy");
        command.ArgumentList.Add("Bypass");
        command.ArgumentList.Add("-Command");
        command.ArgumentList.Add(
            "[pscustomobject]@{ available = $null -ne (Get-Command Get-VM -ErrorAction SilentlyContinue) } | ConvertTo-Json -Compress");
        return command;
    }

    public static bool ParseFeatureEnabled(string output) =>
        output.Contains("State : Enabled", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("状态 : 已启用", StringComparison.OrdinalIgnoreCase);

    public static bool ParseHypervisorLaunchEnabled(string output) =>
        output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Any(line => line.Contains("hypervisorlaunchtype", StringComparison.OrdinalIgnoreCase) &&
                line.Contains("auto", StringComparison.OrdinalIgnoreCase));

    public static bool ParseHypervisorPresent(string output) =>
        output.Contains("A hypervisor has been detected", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("已检测到虚拟机监控程序", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("检测到虚拟机监控程序", StringComparison.OrdinalIgnoreCase);

    public static bool ParseManagementToolsAvailable(string output) =>
        output.Contains("\"available\":true", StringComparison.OrdinalIgnoreCase);

    public static async Task<HyperVFeatureStatus> ReadStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var feature = await RunQueryAsync(
            CreateFeatureQueryCommand(),
            cancellationToken).ConfigureAwait(false);
        var boot = await RunQueryAsync(
            CreateBootQueryCommand(),
            cancellationToken).ConfigureAwait(false);
        var system = await RunQueryAsync(
            CreateSystemInfoCommand(),
            cancellationToken).ConfigureAwait(false);
        var managementTools = await RunQueryAsync(
            CreateManagementToolsQueryCommand(),
            cancellationToken).ConfigureAwait(false);
        var featureEnabled = feature.ExitCode == 0 && ParseFeatureEnabled(feature.Output);
        var bootEnabled = boot.ExitCode == 0 && ParseHypervisorLaunchEnabled(boot.Output);
        var restartRequired = feature.Output.Contains("Restart Needed : Yes", StringComparison.OrdinalIgnoreCase) ||
            feature.Output.Contains("需要重启", StringComparison.OrdinalIgnoreCase);
        var detail = feature.ExitCode != 0
            ? feature.Error
            : boot.ExitCode != 0
                ? boot.Error
                : null;
        return new(
            featureEnabled,
            bootEnabled,
            system.ExitCode == 0 && ParseHypervisorPresent(system.Output),
            managementTools.ExitCode == 0 &&
                ParseManagementToolsAvailable(managementTools.Output),
            restartRequired,
            detail) { FeatureQueryExitCode = feature.ExitCode, BootQueryExitCode = boot.ExitCode };
    }

    public static HyperVFeatureOperationResult ClassifyExitCode(int exitCode) =>
        new(exitCode is 0 or 3010, exitCode == 3010, exitCode);

    private static async Task<QueryResult> RunQueryAsync(
        ProcessStartInfo startInfo,
        CancellationToken cancellationToken)
    {
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法读取 Hyper-V 系统状态。");
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return new(
            process.ExitCode,
            await outputTask.ConfigureAwait(false),
            await errorTask.ConfigureAwait(false));
    }

    private sealed record QueryResult(int ExitCode, string Output, string Error);

}
