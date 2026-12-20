using System.IO;
using System.Windows;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static Task VerifyFloatingBrowserLayoutOnlyAsync()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "YueYu-FloatingBrowserLayout-" + Guid.NewGuid().ToString("N"));
        var paths = new AppDataPaths(root);
        paths.EnsureCreated();
        var settings = AppSettings.CreateDefault() with
        {
            BrowserReleaseOnClose = true,
            BrowserSites = []
        };
        using var browser = new AiBrowserWindow(paths, _ => Task.CompletedTask);
        browser.ApplySettings(settings);
        browser.Show();

        foreach (var width in new[] { 680d, 520d, 400d })
        {
            browser.Width = width;
            browser.Height = 460;
            browser.UpdateLayout();
            var title = (FrameworkElement)browser.FindName("AiTitleBar")!;
            double Right(string name)
            {
                var element = (FrameworkElement)browser.FindName(name)!;
                return element.TranslatePoint(
                    new System.Windows.Point(element.ActualWidth, 0),
                    title).X;
            }

            double Left(string name) =>
                ((FrameworkElement)browser.FindName(name)!).TranslatePoint(
                    new System.Windows.Point(),
                    title).X;

            if (Right("BrowserAddressInput") > Left("PinButton") + 1 ||
                Right("BrowserAppearanceButton") > Left("AiMinimizeButton") + 1 ||
                Right("AiMinimizeButton") > Left("BrowserBookmarksButton") + 1 ||
                Right("BrowserBookmarksButton") > Left("AiMaximizeRestoreButton") + 1)
            {
                throw new InvalidOperationException(
                    $"Floating browser controls overlap at width {width:0}.");
            }
        }

        browser.Dispose();
        browser.Close();
        Console.WriteLine("floatingBrowserCompactLayout=PASS;widths=680,520,400");
        return Task.CompletedTask;
    }
}
