using FloatDesk.App.ViewModels;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.App;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class FloatingBrowserPreferenceTests
{
    [Fact]
    public async Task ToolbarCanReturnToInteractionAfterEnteringWatchMode()
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var browser = new AiBrowserWindow(new AppDataPaths(), _ => Task.CompletedTask);
                browser.Resources["BrowserWindowBackgroundBrush"] = Brushes.White;
                browser.Topmost = true;
                browser.SetInteraction(true);
                browser.Show();
                try
                {
                    browser.UpdateLayout();
                    var pin = Assert.IsType<Button>(browser.FindName("PinButton"));
                    var owner = new WindowInteropHelper(browser).Handle;
                    pin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.True(browser.IsClickThrough);
                    var center = pin.PointToScreen(new Point(pin.ActualWidth / 2, pin.ActualHeight / 2));
                    var hit = WindowFromPoint(new ScreenPoint((int)center.X, (int)center.Y));
                    Assert.NotEqual(nint.Zero, hit);
                    Assert.Equal(owner, GetWindow(hit, 4)); // GW_OWNER
                    var viewport = Assert.IsAssignableFrom<FrameworkElement>(browser.FindName("BrowserViewport"));
                    var page = viewport.PointToScreen(new Point(viewport.ActualWidth / 2, viewport.ActualHeight / 2));
                    Assert.DoesNotContain(WindowFromPoint(new ScreenPoint((int)page.X, (int)page.Y)), new[] { owner, hit });
                    var entryWindow = Assert.Single(browser.OwnedWindows.Cast<Window>());
                    var entry = Assert.IsType<Button>(entryWindow.Content);
                    entry.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.False(browser.IsClickThrough);
                    Assert.Empty(browser.OwnedWindows);
                    browser.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var interactiveCenter = pin.PointToScreen(new Point(pin.ActualWidth / 2, pin.ActualHeight / 2));
                    Assert.Equal(owner, WindowFromPoint(new ScreenPoint((int)interactiveCenter.X, (int)interactiveCenter.Y)));
                }
                finally { browser.Dispose(); browser.Close(); }
                finished.SetResult();
            }
            catch (Exception exception) { finished.SetException(exception); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ScreenPoint(int X, int Y);

    [DllImport("user32.dll")] private static extern nint WindowFromPoint(ScreenPoint point);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);

    [Fact]
    public void SettingsApplyPreservesLiveBoundsBookmarksAndOpacity()
    {
        var baseline = AppSettings.CreateDefault();
        var vm = SettingsViewModel.From(baseline);
        vm.BrowserOpenOnStartup = true;
        vm.CustomBackgroundOpacityPercent = 67;
        var bounds = new BrowserWindowBounds(50, 60, 900, 720);
        var latest = baseline with { FloatingBrowser = baseline.FloatingBrowser with { Bounds = bounds, Opacity = .45 },
            BrowserSites = [.. baseline.BrowserSites, new(Guid.NewGuid(), "bookmark", new Uri("https://example.test/"), 50)] };
        var saved = vm.BuildCandidate(latest);
        Assert.Equal(bounds, saved.FloatingBrowser.Bounds);
        Assert.Equal(.45, saved.FloatingBrowser.Opacity);
        Assert.True(saved.FloatingBrowser.OpenOnStartup);
        Assert.Equal(.67, saved.CustomBackground.Opacity);
        Assert.Contains(saved.BrowserSites, site => site.Name == "bookmark");
    }

    [Fact]
    public void WatchingDoesNotActivateAndInteractionKeepsUnrelatedStyles()
    {
        const int unrelated = 0x00080080;
        var watching = AiBrowserWindow.InteractionStyle(unrelated, true);
        Assert.Equal(unrelated, watching & unrelated);
        Assert.NotEqual(0, watching & 0x20);
        Assert.NotEqual(0, watching & 0x08000000);
        Assert.Equal(unrelated, AiBrowserWindow.InteractionStyle(watching, false));
        Assert.False(AppSettings.CreateDefault().FloatingBrowser.OpenOnStartup);
    }
}
