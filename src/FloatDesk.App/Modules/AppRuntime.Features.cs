using FloatDesk.App.Modules;
using FloatDesk.App.Views;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private readonly FeatureCatalog _features = new();
    private HotkeyModule? _hotkeyModule;

    private void RegisterFeatures()
    {
        _features.Add(new("shell")
        {
            Window = ToolWindow.Settings,
            CreateWindow = CreateSettingsWindow,
            Hotkeys = new() { [HotkeyAction.Panel] = OpenQuickPanel }
        });
        _features.Add(new("desktop-sessions")
        {
            AttachWheel = panel => panel.DesktopSessionsRequested += OnDesktopSessionsRequested,
            Stop = DisposeDesktopModules
        });
        _features.Add(new("automation")
        {
            AttachWheel = panel => panel.DesktopTaskRequested += OnDesktopTaskRequested
        });
        _features.Add(new("network")
        {
            AttachWheel = panel => panel.NetworkRequested += ToggleSteamNetwork,
            ApplySettings = ApplyNetworkModuleSettings,
            Stop = DisposeNetworkModule
        });
        _features.Add(new("capture")
        {
            AttachWheel = panel => panel.CaptureRequested += mode => _ = StartCaptureAsync(mode),
            AttachShell = AttachCaptureModule,
            Hotkeys = new()
            {
                [HotkeyAction.RegionCapture] = () => _ = StartCaptureAsync(CaptureMode.Region),
                [HotkeyAction.WindowCapture] = () => _ = StartCaptureAsync(CaptureMode.ActiveWindow),
                [HotkeyAction.MonitorCapture] = () => _ = StartCaptureAsync(CaptureMode.CurrentMonitor)
            }
        });
        _features.Add(new("translation")
        {
            AttachWheel = AttachTranslationWheel,
            AttachShell = AttachTranslationModule,
            ApplySettings = _translationRuntime.ApplySettings,
            Hotkeys = new()
            {
                [HotkeyAction.TranslateSelection] = () => _ = TranslateSelectionAsync(SelectTranslationTarget()),
                [HotkeyAction.TranslateRegion] = () => _ = TranslateRegionAsync(),
                [HotkeyAction.ToggleSubtitles] = () => _ = ToggleSubtitlesAsync(),
                [HotkeyAction.ExtractRegionText] = () => _ = ExtractRegionTextAsync()
            }
        });
        _features.Add(new("input-lock")
        {
            AttachWheel = panel => panel.InputLockToggleRequested += ToggleManualEnglish,
            Hotkeys = new() { [HotkeyAction.PauseInput] = ToggleEmergencyPause }
        });
        _features.Add(new("audio") { AttachWheel = AttachAudioWheel, Stop = DisposeAudioModule });
        _features.Add(new("resource-usage") { AttachSettings = window => window.BindResourceUsageModule() });
        _features.Add(new("brightness")
        {
            AttachWheel = AttachBrightnessWheel,
            AttachShell = InitializeBrightness,
            Stop = DisposeBrightnessModule,
            ApplySettings = settings => _nightMode?.SetDimmingPercent(_nightDimmingPreference?.Resolve() ?? settings.Brightness.NightDimmingPercent),
            Hotkeys = new()
            {
                [HotkeyAction.BrightnessPanel] = OpenBrightnessControls,
                [HotkeyAction.BrightnessPreset] = () => _ = ChangeBrightnessAsync(_settings.Current.Brightness.TargetPercent, false),
                [HotkeyAction.BrightnessUp] = () => _ = ChangeBrightnessAsync(_settings.Current.Brightness.StepPercent, true),
                [HotkeyAction.BrightnessDown] = () => _ = ChangeBrightnessAsync(-_settings.Current.Brightness.StepPercent, true),
                [HotkeyAction.ToggleNightMode] = ToggleNightMode,
                [HotkeyAction.RecoverBrightness] = RecoverBrightness
            }
        });
        _features.Add(new("diagnostics") { Ready = () => _ = CheckFirstRunEnvironmentAsync() });
        _features.Add(new("browser")
        {
            Window = ToolWindow.AiBrowser,
            CreateWindow = CreateAiWindow,
            WindowShown = OnBrowserShown,
            AttachWheel = panel => panel.AiRequested += OpenAi,
            Hotkeys = new() { [HotkeyAction.AiBrowser] = OpenAi, [HotkeyAction.ToggleBrowserInteraction] = ToggleBrowserInteraction },
            ApplySettings = settings => GetTool<AiBrowserWindow>()?.ApplySettings(settings),
            Ready = () => { if (_settings.Current.FloatingBrowser.OpenOnStartup) ShowTool(ToolWindow.AiBrowser, false); },
            Stop = () => GetTool<AiBrowserWindow>()?.Dispose()
        });
        _features.Add(new("notes")
        {
            Window = ToolWindow.Notes,
            CreateWindow = _notes.CreateWindow,
            WindowShown = _ => OnNotesShown(),
            Prepare = () => _notes.PrepareAsync(_lifetime.Token),
            AttachWheel = panel => panel.NotesRequested += OpenNotes,
            Hotkeys = new() { [HotkeyAction.Notes] = OpenNotes },
            Stop = DisposeNotesModule
        });
        _features.Add(new("assistant")
        {
            Window = ToolWindow.Assistant,
            CreateWindow = CreateAssistantWindow,
            Prepare = InitializeAssistantModuleAsync,
            AttachWheel = panel => panel.AssistantRequested += OpenAssistant,
            Hotkeys = new() { [HotkeyAction.Assistant] = OpenAssistant },
            ApplySettings = ApplyAssistantSettings,
            Stop = DisposeAssistant
        });
        _features.Add(new("hotkeys")
        {
            Start = StartHotkeyModuleAsync,
            ApplySettings = settings => _hotkeyModule?.ApplySettings(settings),
            Stop = () => _hotkeyModule?.Dispose()
        });
    }

    private void OnNotesShown()
    {
        if (GetTool<NotesWindow>() is { } notes) _ = notes.ShowAndActivateAsync();
    }

    private void DisposeNotesModule()
    {
        if (GetTool<NotesWindow>() is not { } notes) return;
        try { notes.FlushAsync(CancellationToken.None).GetAwaiter().GetResult(); }
        finally { notes.Dispose(); }
    }

    private void AttachTranslationWheel(QuickPanelWindow panel)
    {
        panel.TranslateSelectionRequested += OnTranslateSelectionRequested;
        panel.TranslateRegionRequested += OnTranslateRegionRequested;
        panel.TranslateSubtitlesRequested += OnTranslateSubtitlesRequested;
        panel.ExtractRegionTextRequested += OnExtractRegionTextRequested;
    }

    private void AttachAudioWheel(QuickPanelWindow panel)
    {
        panel.AudioRequested += OpenAudioControls;
        panel.AudioGroupRequested += group => _ = CycleAudioGroupAsync(group);
    }

    private void AttachBrightnessWheel(QuickPanelWindow panel)
    {
        panel.BrightnessRequested += OpenBrightnessControls;
        panel.NightModeRequested += ToggleNightMode;
    }

    private void ApplyNetworkModuleSettings(AppSettings settings)
    {
        if (_steamNetwork.IsRunning && _steamNetwork.ActiveSettings is { } network &&
            (network with { ShowInWheel = settings.SteamNetwork.ShowInWheel }) != settings.SteamNetwork)
            _ = StopSteamNetworkForSettingsAsync();
    }

    private void OnBrowserShown(bool userInitiated)
    {
        GetTool<AiBrowserWindow>()?.PrepareForOpen(userInitiated);
        _ = _logger.WriteAsync("browser.open", new Dictionary<string, object?> { ["interactive"] = userInitiated });
        _ = EnsureAiShownAsync();
    }

    private void ToggleBrowserInteraction()
    {
        if (GetTool<AiBrowserWindow>() is not { IsVisible: true } browser) return;
        browser.ToggleInteraction();
        _ = _logger.WriteAsync("browser.interaction.changed", new Dictionary<string, object?> { ["interactive"] = !browser.IsClickThrough });
    }

    private Task InitializeAssistantModuleAsync()
    {
        InitializeAssistant();
        return Task.CompletedTask;
    }

    private Task StartHotkeyModuleAsync()
    {
        _hotkeyModule = new HotkeyModule(_logger);
        return _hotkeyModule.StartAsync(
            _settings.Current,
            OnHotkeyPressed,
            caption => _panel?.SetRegionCaptureHotkey(caption),
            (title, message) => _tray?.ShowWarning(title, message));
    }
}
