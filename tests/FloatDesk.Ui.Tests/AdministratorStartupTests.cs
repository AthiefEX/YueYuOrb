using FloatDesk.App;
using FloatDesk.App.ViewModels;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

public sealed class AdministratorStartupTests
{
    [Fact]
    public void AdministratorPreferenceDefaultsOffAndMergesWithoutOverwritingOtherSettings()
    {
        var settings = AppSettings.CreateDefault();
        Assert.False(settings.General.RunAsAdministrator);
        var model = SettingsViewModel.From(settings); model.RunAsAdministrator = true;
        var latest = settings with { General = settings.General with { Theme = AppTheme.Dark } };
        var result = model.BuildCandidate(latest);
        Assert.True(result.General.RunAsAdministrator); Assert.Equal(AppTheme.Dark, result.General.Theme);
    }

    [Fact]
    public void ElevationUsesWindowsConsentAndPreservesBackgroundStartupArgument()
    {
        var start = AdministratorStartup.BuildStartInfo(@"D:\Test Folder\YueYuOrb.exe", ["--startup"]);
        Assert.Equal("runas", start.Verb); Assert.True(start.UseShellExecute);
        Assert.Equal(@"D:\Test Folder\YueYuOrb.exe", start.FileName);
        Assert.Contains("--startup", start.ArgumentList);
        Assert.Contains("--admin-relaunch", start.ArgumentList);
        Assert.False(StartupService.ShouldNotifyExistingInstance(start.ArgumentList));
        Assert.False(AdministratorStartup.ShouldRelaunch(true, true));
        Assert.True(AdministratorStartup.ShouldRelaunch(true, false));
        Assert.False(AdministratorStartup.ShouldRelaunch(false, false));
    }
}
