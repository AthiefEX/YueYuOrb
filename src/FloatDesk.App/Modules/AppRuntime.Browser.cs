using System.Windows;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private AiBrowserWindow CreateAiWindow()
    {
        var window = new AiBrowserWindow(_paths, PersistSelectedSiteAsync);
        window.InitializationFailed+=OnBrowserInitializationFailed;
        window.ConfigureFloating(
            async update =>
            {
                var result = await _settings.UpdateAsync(current => current with { FloatingBrowser = update(current.FloatingBrowser) }, _lifetime.Token);
                if (!result.Success) throw new IOException("浏览器窗口设置未保存。");
            },
            async (title, uri) =>
            {
                var result = await _settings.UpdateAsync(current =>
                {
                    if (current.BrowserSites.Any(site => site.Url == uri)) return current;
                    var name = string.IsNullOrWhiteSpace(title) ? uri.Host : title;
                    name = name[..Math.Min(name.Length, 40)];
                    return current with { BrowserSites = current.BrowserSites.Append(new BrowserSite(Guid.NewGuid(), name, uri, current.BrowserSites.Count)).ToArray() };
                }, _lifetime.Token);
                if (!result.Success) throw new IOException("收藏未保存。");
            });
        window.ApplySettings(_settings.Current);
        return window;
    }

    private void ApplyToolSettings(Window window)
    {
        if (window is AiBrowserWindow browser)
            browser.ApplySettings(_settings.Current);
    }

    private async Task EnsureAiShownAsync()
    {
        if (GetTool<AiBrowserWindow>() is { } browser)
        {
            browser.ApplySettings(_settings.Current);
            await browser.ShowAndEnsureAsync(_lifetime.Token);
        }
    }

    private async Task PersistSelectedSiteAsync(BrowserSite site)
    {
        var result = await _settings.UpdateAsync(
            current => current with { SelectedBrowserSiteId = site.Id },
            _lifetime.Token);
        if (!result.Success)
            await _logger.WriteAsync(
                "browser.selectSite.failed",
                new Dictionary<string, object?>
                {
                    ["errorCode"] = result.ErrorCode
                });
    }
}
