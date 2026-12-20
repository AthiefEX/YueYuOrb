using System.Text.Json;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

public sealed class SharedFolderPreferencesTests
{
    [Fact]
    public async Task RefreshDoesNotReopenAConsoleWhoseProcessAlreadyExited()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
            Arguments = "/d /c exit 0", UseShellExecute = false, CreateNoWindow = true
        })!;
        await process.WaitForExitAsync();
        using var controller = new FloatDesk.App.DesktopSessions.HyperVConsoleController();
        var type = controller.GetType();
        var entryType = type.GetNestedType("ConsoleEntry", System.Reflection.BindingFlags.NonPublic)!;
        var calls = 0;
        Func<IReadOnlyList<string>, CancellationToken, Task> reopen = (_, _) => { calls++; return Task.CompletedTask; };
        // The old console may already have released its resources; a refresh must not touch them.
        var entry = Activator.CreateInstance(entryType, process, null, null, null, Array.Empty<string>(), reopen)!;
        var entries = (System.Collections.IDictionary)type.GetField("_windows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(controller)!;
        var id = Guid.NewGuid(); entries.Add(id, entry);
        try
        {
            await controller.RefreshSharingAsync(id, [@"F:\"], CancellationToken.None);
            Assert.Equal(0, calls);
        }
        finally { entries.Clear(); }
    }

    [Fact]
    public void ImmediateSaveMergesOnlySharingAndRejectsRemovedOrReplacedEnvironment()
    {
        var profile = EnvironmentProfile.CreateDefault() with { Id = Guid.NewGuid(), Name = "saved", Backend = DesktopSessionBackendKind.HyperV, BackendProfileId = Guid.NewGuid().ToString() };
        var settings = AppSettings.CreateDefault().DesktopSessions with { Environments = [profile] };
        var draft = profile with { Name = "unsaved", DesktopWidth = 1920, HostSharingEnabled = true, HostSharedPaths = [@"F:\"] };
        var updated = DesktopSessionSharing.UpdatePreferences(settings, draft);
        var saved = Assert.Single(updated.Environments);
        Assert.Equal("saved", saved.Name); Assert.Equal(profile.DesktopWidth, saved.DesktopWidth);
        Assert.True(saved.HostSharingEnabled); Assert.Equal(@"F:\", Assert.Single(saved.HostSharedPaths));
        Assert.Throws<InvalidOperationException>(() => DesktopSessionSharing.UpdatePreferences(settings with { Environments = [] }, draft));
        Assert.Throws<InvalidOperationException>(() => DesktopSessionSharing.UpdatePreferences(settings, draft with { BackendProfileId = Guid.NewGuid().ToString() }));
    }

    [Fact]
    public async Task RefreshingAnUnopenedViewDoesNotStartOrProbeAVirtualMachine()
    {
        using var controller = new FloatDesk.App.DesktopSessions.HyperVConsoleController();
        await controller.RefreshSharingAsync(Guid.NewGuid(), [@"F:\"], CancellationToken.None);
    }

    [Fact]
    public void LegacySharesStayEnabledAndDisabledSelectionSurvivesRoundTrip()
    {
        var profile = EnvironmentProfile.CreateDefault() with { HostSharingEnabled = true, HostSharedPaths = [@"E:\Games", @"F:\"] };
        Assert.Equal(2, DesktopSessionSharing.ActivePaths(profile).Count);
        profile = profile with { DisabledHostSharedPaths = [@"e:\games"] };
        var restored = JsonSerializer.Deserialize<EnvironmentProfile>(JsonSerializer.Serialize(profile))!;
        Assert.Equal(@"F:\", Assert.Single(DesktopSessionSharing.ActivePaths(restored)));
        Assert.Empty(DesktopSessionSharing.ActivePaths(restored with { HostSharingEnabled = false }));
    }
}
