using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class StartupApplicationGuardTests
{
    [Fact]
    public void HostOrTargetDuplicateBlocksLaunchIntoChild()
    {
        var executable = Path.GetFullPath(@"D:\Apps\Steam\steam.exe");

        Assert.False(StartupApplicationGuard.ShouldLaunchIntoSession(
            targetSession: 7,
            hostSession: 1,
            executable,
            [new StartupProcessIdentity(1, executable)]));
        Assert.False(StartupApplicationGuard.ShouldLaunchIntoSession(
            targetSession: 7,
            hostSession: 1,
            executable,
            [new StartupProcessIdentity(7, executable)]));
    }

    [Fact]
    public void UnrelatedProcessDoesNotBlockLaunchIntoChild()
    {
        Assert.True(StartupApplicationGuard.ShouldLaunchIntoSession(
            targetSession: 7,
            hostSession: 1,
            @"D:\Apps\Steam\steam.exe",
            [new StartupProcessIdentity(1, @"D:\Apps\Other\other.exe")]));
    }

    [Fact]
    public void LocalStartupChecksFullPathOfRunningProcess()
    {
        var executable = Environment.ProcessPath!;
        var otherPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), Path.GetFileName(executable));

        Assert.True(StartupApplicationGuard.IsRunningInLocalSession(executable, uint.MaxValue));
        Assert.False(StartupApplicationGuard.IsRunningInLocalSession(otherPath, uint.MaxValue));
    }

    [Fact]
    public void ChildSessionNeverStartsGuardedApplication()
    {
        Assert.False(StartupApplicationGuard.ShouldLaunch(2, 1, @"D:\Apps\clash.exe", []));
        Assert.False(StartupApplicationGuard.ShouldLaunch(1, uint.MaxValue, @"D:\Apps\clash.exe", []));
    }

    [Fact]
    public void ExistingConsoleInstanceIsNotLaunchedAgain()
    {
        Assert.False(StartupApplicationGuard.ShouldLaunch(1, 1, @"D:\Apps\clash.exe",
            [new StartupProcessIdentity(1, @"d:\apps\CLASH.exe")]));
        Assert.True(StartupApplicationGuard.ShouldLaunch(1, 1, @"D:\Apps\clash.exe", []));
        Assert.True(StartupApplicationGuard.ShouldLaunch(1, 1, @"D:\Apps\clash.exe",
            [new StartupProcessIdentity(1, @"D:\Other\clash.exe")]));
    }
}
