using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class HyperVNetworkSetupTests
{
    [Fact]
    public async Task AutomaticCreationUsesOnlyChosenIdentityAndReportsRollbackFailure()
    {
        var id=Guid.NewGuid(); var calls=0;
        var state=System.Text.Json.JsonSerializer.Serialize(new { code="Ready",switches=Array.Empty<object>(),adapters=new[] { new { id,name="Ethernet",description="LAN",physical=true,up=true,metric=10 } } });
        var setup=new HyperVNetworkSetup((script,_)=>
        {
            calls++;
            if(calls==1)return Task.FromResult(state);
            Assert.Contains(id.ToString("D"),script);
            return Task.FromResult("{\"code\":\"CreationFailed\",\"rollbackFailed\":true}");
        });
        var result=await setup.PrepareAsync(null,CancellationToken.None);
        Assert.Equal(2,calls);Assert.False(result.Success);Assert.True(result.RollbackFailed);
        Assert.Contains("回退",result.Description);
    }

    [Fact]
    public async Task StaticAddressIsNotAutomaticallyRebound()
    {
        var state=System.Text.Json.JsonSerializer.Serialize(new { code="Ready",switches=Array.Empty<object>(),adapters=new[] { new { id=Guid.NewGuid(),name="Ethernet",description="LAN",physical=true,up=true,metric=10,manualAddress=true } } });
        var calls=0;
        var setup=new HyperVNetworkSetup((_,_)=> { calls++;return Task.FromResult(state); });
        var result=await setup.PrepareAsync(null,CancellationToken.None);
        Assert.Equal("ManualNetworkRequired",result.Code);Assert.Equal(1,calls);
    }

    [Fact]
    public async Task HelperRejectsInvalidIdentityBeforeAnyNetworkAction()
    {
        Assert.Equal(87,await HyperVNetworkSetupElevation.RunHelperAsync(["--hyperv-network-helper","invalid","1","1","-"]));
        using var process=System.Diagnostics.Process.GetCurrentProcess();
        var started=process.StartTime.ToUniversalTime().Ticks;
        Assert.True(HyperVNetworkSetupElevation.ValidateParent(process,started,Environment.ProcessPath!));
        Assert.False(HyperVNetworkSetupElevation.ValidateParent(process,started+1,Environment.ProcessPath!));
        Assert.False(HyperVNetworkSetupElevation.ValidateParent(process,started,@"C:\different.exe"));
    }

    [Fact]
    public void AutoSelectionPrefersUniqueDefaultRouteAndRejectsAmbiguityOrVirtualAdapters()
    {
        var a = new HyperVNetworkAdapterOption(Guid.NewGuid(), "Ethernet", "Physical", true, true, 15);
        var b = new HyperVNetworkAdapterOption(Guid.NewGuid(), "Wi-Fi", "Physical", true, true, 35);
        Assert.Equal(a.Id, HyperVNetworkSetup.SelectAdapter([a,b], null)?.Id);
        Assert.Null(HyperVNetworkSetup.SelectAdapter([a,b with { DefaultMetric=15 }], null));
        Assert.Equal(b.Id, HyperVNetworkSetup.SelectAdapter([a,b], b.Id)?.Id);
        Assert.Null(HyperVNetworkSetup.SelectAdapter([a with { Physical=false }], null));
    }

    [Fact]
    public async Task ExistingDefaultSwitchIsReusedWithoutRunningCreate()
    {
        var calls=0;
        var setup=new HyperVNetworkSetup((_,_)=>{calls++;return Task.FromResult("{\"code\":\"Ready\",\"switches\":[{\"name\":\"Default Switch\",\"type\":\"Internal\"}],\"adapters\":[]}");});
        var result=await setup.PrepareAsync(null,CancellationToken.None);
        Assert.True(result.Success);Assert.Equal("Reused",result.Code);Assert.Equal(1,calls);
    }

    [Fact]
    public void CreateScriptPreservesHostConnectivityAndRestrictsRollbackToItsOwnIdentity()
    {
        var script=HyperVNetworkSetup.BuildCreateScript(Guid.NewGuid(),"月语联网-01234567");
        Assert.Contains("-AllowManagementOS $true",script);
        Assert.Contains("$created.Id",script);Assert.Contains("Get-VMNetworkAdapter",script);
        Assert.Contains("$inUse.Count -eq 0",script);Assert.Contains("$current.Name -eq $ownedName",script);
        Assert.DoesNotContain("Remove-NetNat",script);Assert.DoesNotContain("Set-DnsClientServerAddress",script);
    }
}
