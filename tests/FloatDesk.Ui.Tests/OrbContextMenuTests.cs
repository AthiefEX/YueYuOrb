using System.Windows.Controls;
using FloatDesk.App.ViewModels;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class OrbContextMenuTests
{
    [Fact]
    public void DefaultsOfferEveryOrbCommand()
    {
        var menu = AppSettings.CreateDefault().OrbMenu;
        Assert.True(menu.ShowQuickPanel);
        Assert.True(menu.ShowSettings);
        Assert.True(menu.ShowAiBrowser);
        Assert.True(menu.ShowNotes);
        Assert.True(menu.ShowCapture);
        Assert.True(menu.ShowToggleVisibility);
        Assert.True(menu.ShowExit);
    }

    [Fact]
    public void HidingACommandOnlyPersistsTheEditedSwitch()
    {
        var baseline = AppSettings.CreateDefault();
        var vm = SettingsViewModel.From(baseline);
        vm.OrbMenuNotes = false;
        vm.OrbMenuCapture = false;
        var saved = vm.BuildCandidate(baseline);
        Assert.False(saved.OrbMenu.ShowNotes);
        Assert.False(saved.OrbMenu.ShowCapture);
        Assert.True(saved.OrbMenu.ShowQuickPanel);
        Assert.True(saved.OrbMenu.ShowAiBrowser);
        Assert.True(saved.OrbMenu.ShowToggleVisibility);
    }

    [Fact]
    public void SettingsAndExitCannotBeHidden()
    {
        var baseline = AppSettings.CreateDefault();
        var vm = SettingsViewModel.From(baseline);
        vm.OrbMenuShowSettings = false;
        vm.OrbMenuExit = false;
        var saved = vm.BuildCandidate(baseline);
        // Locking these two keeps a route back into the app no matter what the page reports.
        Assert.True(saved.OrbMenu.ShowSettings);
        Assert.True(saved.OrbMenu.ShowExit);
    }

    [Fact]
    public void UntouchedMenuKeepsChangesMadeOutsideTheViewModel()
    {
        var baseline = AppSettings.CreateDefault();
        var vm = SettingsViewModel.From(baseline);
        var live = baseline with
        {
            OrbMenu = baseline.OrbMenu with { ShowToggleVisibility = false }
        };
        var saved = vm.BuildCandidate(live);
        Assert.False(saved.OrbMenu.ShowToggleVisibility);
    }

    [Fact]
    public void OrbWindowRebuildsItsMenuFromTheFilter()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var orb = new OrbWindow(() => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { });
            try
            {
                var settings = AppSettings.CreateDefault() with
                {
                    OrbMenu = new OrbContextMenuSettings(
                        ShowQuickPanel: true,
                        ShowAiBrowser: false,
                        ShowNotes: false,
                        ShowCapture: false,
                        ShowToggleVisibility: false)
                };
                orb.ApplySettings(settings);
                var menu = (ContextMenu)typeof(OrbWindow)
                    .GetField("_orbMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(orb)!;
                var labels = menu.Items.OfType<MenuItem>().Select(ItemLabel).ToArray();
                Assert.Equal(["打开快捷面板", "设置", "退出"], labels);
                // One rule separates the remaining commands from exit.
                Assert.Single(menu.Items.OfType<Separator>());

                orb.ApplySettings(settings with
                {
                    OrbMenu = new OrbContextMenuSettings(ShowAiBrowser: true)
                });
                var rebuilt = (ContextMenu)typeof(OrbWindow)
                    .GetField("_orbMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(orb)!;
                Assert.Contains(rebuilt.Items.OfType<MenuItem>(), item => ItemLabel(item) == "悬浮浏览器");
                Assert.Equal(2, rebuilt.Items.OfType<Separator>().Count());
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                orb.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static string ItemLabel(MenuItem item) =>
        item.Header is StackPanel header && header.Children.Count > 1
            ? ((TextBlock)header.Children[1]).Text
            : item.Header?.ToString() ?? string.Empty;
}
