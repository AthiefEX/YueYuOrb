using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class HyperVVmDeletionNativeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealFilesAreRemovedWhileSharedParentIsoAndUnrelatedFilesStay(bool shared)
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "YueYuDeleteNative-" + Guid.NewGuid().ToString("N"));
        var name = "VM-one"; var root = Path.Combine(sandbox, name); var configuration = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(configuration, "Virtual Machines"));
        var id = Guid.NewGuid(); var checkpoint = Guid.NewGuid();
        var parent = Path.Combine(root, "system.vhdx"); var leaf = Path.Combine(root, "zz-checkpoint.avhdx");
        var state = Path.Combine(configuration, "Virtual Machines", id.ToString("D") + ".vmrs");
        var iso = Path.Combine(root, "Windows.iso"); var note = Path.Combine(root, "personal.txt");
        foreach (var path in new[] { parent, leaf, parent + ".rct", state, iso, note }) await File.WriteAllTextAsync(path, "test-file-content");
        try
        {
            var mocks = Mocks(new { id, checkpoint, name, configuration, parent, leaf, shared, marker = Path.Combine(sandbox, "unregistered") });
            var preview = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildPreviewScript(id));
            Assert.True(preview.Exit == 0, preview.Error);
            var plan = HyperVVmDeletion.ParsePlan(preview.Output);
            Assert.Equal(root, plan.StorageRoot);
            Assert.Contains(plan.Files, file => file.Path == leaf);
            if (shared) Assert.Contains(plan.Preserved, file => file.Path == parent);
            else Assert.Contains(plan.Files, file => file.Path == parent);
            var execution = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildDeleteScript(id, true, plan.Fingerprint));
            Assert.True(execution.Exit == 0, execution.Error);
            var result = HyperVVmDeletion.ParseResult(execution.Output);
            Assert.True(result.VmRemoved); Assert.Empty(result.Remaining); Assert.True(result.DeletedBytes > 0);
            Assert.False(File.Exists(leaf)); Assert.False(File.Exists(state));
            Assert.Equal(shared, File.Exists(parent)); Assert.Equal(shared, File.Exists(parent + ".rct"));
            Assert.True(File.Exists(iso)); Assert.True(File.Exists(note));
        }
        finally { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); }
    }

    [Fact]
    public async Task LockedFileLeavesRetryableRemainderWithoutFalseSuccess()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "YueYuDeleteLocked-" + Guid.NewGuid().ToString("N"));
        var name = "VM-one"; var root = Path.Combine(sandbox, name); var configuration = Path.Combine(root, name);
        Directory.CreateDirectory(configuration);
        var id = Guid.NewGuid(); var parent = Path.Combine(root, "system.vhdx"); var leaf = Path.Combine(root, "current.avhdx");
        await File.WriteAllTextAsync(parent, "parent"); await File.WriteAllTextAsync(leaf, "leaf");
        try
        {
            var mocks = Mocks(new { id, checkpoint = Guid.NewGuid(), name, configuration, parent, leaf, shared = false, marker = Path.Combine(sandbox, "unregistered") });
            var preview = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildPreviewScript(id));
            Assert.True(preview.Exit == 0, preview.Error);
            var plan = HyperVVmDeletion.ParsePlan(preview.Output);
            using (var locked = new FileStream(leaf, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var deletion = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildDeleteScript(id, true, plan.Fingerprint));
                Assert.True(deletion.Exit == 0, deletion.Error);
                Assert.Contains(leaf, HyperVVmDeletion.ParseResult(deletion.Output).Remaining);
                Assert.True(File.Exists(leaf));
            }
            var retry = await RunAsync(sandbox, mocks + "\n$script:exists=$false\n" + HyperVVmDeletion.BuildRetryScript(plan));
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Empty(HyperVVmDeletion.ParseResult(retry.Output).Remaining);
            Assert.False(File.Exists(leaf));
        }
        finally { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); }
    }

    [Fact]
    public async Task PlanChangeStopsBeforeUnregisterAndRetryRejectsReattachedDisk()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "YueYuDeleteChanged-" + Guid.NewGuid().ToString("N"));
        var name = "VM-one"; var root = Path.Combine(sandbox, name); var configuration = Path.Combine(root, name);
        Directory.CreateDirectory(configuration);
        var id = Guid.NewGuid(); var parent = Path.Combine(root, "system.vhdx"); var leaf = Path.Combine(root, "current.avhdx");
        await File.WriteAllTextAsync(parent, "parent"); await File.WriteAllTextAsync(leaf, "leaf");
        try
        {
            var mocks = Mocks(new { id, checkpoint = Guid.NewGuid(), name, configuration, parent, leaf, shared = false, marker = Path.Combine(sandbox, "unregistered") });
            var preview = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildPreviewScript(id));
            Assert.True(preview.Exit == 0, preview.Error);
            var plan = HyperVVmDeletion.ParsePlan(preview.Output);
            await File.AppendAllTextAsync(leaf, "changed");
            var execution = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildDeleteScript(id, true, plan.Fingerprint));
            Assert.NotEqual(0, execution.Exit); Assert.False(File.Exists(Path.Combine(sandbox, "unregistered")));
            Assert.True(File.Exists(parent)); Assert.True(File.Exists(leaf));
            var retry = await RunAsync(sandbox, mocks + HyperVVmDeletion.BuildRetryScript(plan));
            Assert.NotEqual(0, retry.Exit); Assert.True(File.Exists(parent));
        }
        finally { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); }
    }

    private static string Mocks(object fixture)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(fixture)));
        return $$"""
            [Console]::OutputEncoding=New-Object Text.UTF8Encoding($false)
            $fixture=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encoded}}')) | ConvertFrom-Json
            $script:exists=$true
            function Import-Module { param($Name,$ErrorAction) if ($Name -ne 'Hyper-V') { throw 'UnexpectedModuleInTest' } }
            function Get-VM {
                param($Id,$ErrorAction)
                if ($script:exists) { [pscustomobject]@{Id=[guid]$fixture.id;Name=$fixture.name;Path=$fixture.configuration;Notes='YueYuOrb:managed';State='Off'} }
                if ($fixture.shared -and -not $Id) { [pscustomobject]@{Id=[guid]'033bfcf0-0000-0000-0000-000000000001';Name='Other';State='Off'} }
            }
            function Get-VMSnapshot { param($VM,$ErrorAction) if ($VM.Id -eq [guid]$fixture.id) { [pscustomobject]@{Id=[guid]$fixture.checkpoint} } }
            function Get-VMHardDiskDrive {
                param($VM,$VMSnapshot,$ErrorAction)
                if ($VMSnapshot -or $VM.Id -ne [guid]$fixture.id) { [pscustomobject]@{Path=$fixture.parent} }
                else { [pscustomobject]@{Path=$fixture.leaf} }
            }
            function Get-VHD { param($Path,$ErrorAction) if ($Path -eq $fixture.leaf -and -not (Test-Path -LiteralPath $fixture.parent)) {throw 'MissingMockParent'}; [pscustomobject]@{ParentPath=$(if ($Path -eq $fixture.leaf) {$fixture.parent} else {$null});Attached=$false} }
            function Remove-VM { param($VM,[switch]$Force,$Confirm,$ErrorAction) if ($VM.Id -ne [guid]$fixture.id) {throw 'WrongMockVm'}; $script:exists=$false; [IO.File]::WriteAllText($fixture.marker,'mock-only') }

            """;
    }
    private static async Task<(int Exit, string Output, string Error)> RunAsync(string root, string script)
    {
        var host = new PowerShellHyperVHost(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        try { return (0, await host.RunScriptForManagementAsyncCore(script, timeout.Token), ""); }
        catch (InvalidOperationException error) { return (1, "", error.Message); }
    }
}
