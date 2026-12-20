using System.Windows;
using FloatDesk.App.ViewModels;
using FloatDesk.Core;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.App.Modules;

internal sealed class HotkeyModule(FileLogger logger) : IDisposable
{
    private HotkeyService? _service;

    public async Task StartAsync(
        AppSettings settings,
        Action<HotkeyAction> invoke,
        Action<string> showCaptureShortcut,
        Action<string, string> warn)
    {
        var service = new HotkeyService(settings.Hotkeys);
        _service = service;
        service.Pressed += invoke;
        if (service.EffectiveInitialBindings.TryGetValue(HotkeyAction.RegionCapture, out var capture))
            showCaptureShortcut(SettingsViewModel.FormatHotkey(capture));

        foreach (var (action, effective) in service.EffectiveInitialBindings)
        {
            if (!settings.Hotkeys.TryGetValue(action, out var requested) || requested == effective)
                continue;
            await logger.WriteAsync("hotkey.initial.fallback", new Dictionary<string, object?>
            {
                ["action"] = action.ToString(),
                ["requested"] = SettingsViewModel.FormatHotkey(requested),
                ["effective"] = SettingsViewModel.FormatHotkey(effective)
            });
            warn($"{ProductInfo.Name}快捷键已自动切换",
                $"{SettingsViewModel.FormatHotkey(requested)} 已被其他程序占用，" +
                $"现使用 {SettingsViewModel.FormatHotkey(effective)}。" +
                "也可从悬浮球快捷面板或托盘菜单启动框选截图。");
        }
        foreach (var action in service.FailedInitialBindings)
        {
            await logger.WriteAsync("hotkey.initial.failed", new Dictionary<string, object?>
            {
                ["action"] = action.ToString(),
                ["errorCode"] = "HotkeyConflict"
            });
            warn($"{ProductInfo.Name}快捷键不可用",
                $"{action} 的快捷键被其他程序占用；仍可从悬浮球快捷面板或托盘菜单使用该功能。");
        }
    }

    public void ApplySettings(AppSettings settings)
    {
        if (_service is not { } service) return;
        foreach (var action in Enum.GetValues<HotkeyAction>().Where(action =>
                     action >= HotkeyAction.BrightnessPanel && !settings.Hotkeys.ContainsKey(action)))
            service.Unbind(action);
        foreach (var (action, chord) in settings.Hotkeys)
        {
            var result = service.Rebind(action, chord);
            if (result.Success) continue;
            MessageBox.Show($"{action} 快捷键未更新：{result.Message}。原绑定已保留。",
                $"{ProductInfo.Name}快捷键", MessageBoxButton.OK, MessageBoxImage.Warning);
            _ = logger.WriteAsync("hotkey.rebind.failed", new Dictionary<string, object?>
            {
                ["action"] = action.ToString(),
                ["errorCode"] = result.ErrorCode
            });
        }
    }

    public void Dispose()
    {
        _service?.Dispose();
        _service = null;
    }
}
