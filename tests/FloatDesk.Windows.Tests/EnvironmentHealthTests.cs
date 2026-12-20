using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class EnvironmentHealthTests
{
    [Fact]
    public void CorruptAgentPayloadCannotBeReportedCompleteOrOfferedForInstallation()
    {
        var root=Path.Combine(Path.GetTempPath(),"YueYu-Payload-"+Guid.NewGuid().ToString("N"));
        try
        {
            var directory=Path.Combine(root,"desktop-sessions");
            foreach(var name in new[]{"agent","client","broker"})Directory.CreateDirectory(Path.Combine(directory,name));
            var agent=Path.Combine(directory,"agent","YueYuOrb.SessionAgent.exe");
            File.WriteAllText(agent,"non-executable-test-payload");
            File.WriteAllText(agent+".sha256",Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(agent)))+"  YueYuOrb.SessionAgent.exe");
            File.WriteAllText(Path.Combine(directory,"client","YueYuOrb.SessionClient.exe"),"test");
            File.WriteAllText(Path.Combine(directory,"broker","YueYuOrb.SessionBroker.exe"),"test");
            Assert.True(WindowsEnvironmentHealth.Inspect(root,false,false).PayloadComplete);
            File.AppendAllText(agent,"changed");
            var facts=WindowsEnvironmentHealth.Inspect(root,false,false);Assert.False(facts.PayloadComplete);
            Assert.Null(WindowsEnvironmentHealth.Evaluate(facts).Single(row=>row.Id=="local-broker").Action);
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
    [Fact]
    public void MissingServiceAndDisabledFeatureAreReportedSeparatelyWithoutClaimingReadiness()
    {
        var facts=new WindowsEnvironmentFacts(true,true,true,true,true,false,false,0,false,true,true);
        var rows=WindowsEnvironmentHealth.Evaluate(facts);
        Assert.False(rows.Single(row=>row.Id=="local-broker").Ready);
        Assert.Equal("install-broker",rows.Single(row=>row.Id=="local-broker").Action);
        Assert.Equal("enable-child",rows.Single(row=>row.Id=="child-sessions").Action);
        Assert.Contains("关闭",rows.Single(row=>row.Id=="animations").Detail);
    }
    [Fact]
    public void UnsupportedWindowsAndMissingPayloadDoNotOfferImpossibleAutomaticRepairs()
    {
        var rows=WindowsEnvironmentHealth.Evaluate(new(false,false,false,false,false,false,false,5,false,false,false));
        Assert.Null(rows.Single(row=>row.Id=="windows").Action);
        Assert.Null(rows.Single(row=>row.Id=="local-broker").Action);
        Assert.False(rows.Single(row=>row.Id=="child-sessions").Ready);
    }
}
