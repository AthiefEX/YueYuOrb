using System.Windows;
using FloatDesk.App.Views;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Modules;

internal sealed record FeatureRegistration(string Id)
{
    public Dictionary<HotkeyAction, Action> Hotkeys { get; init; } = [];
    public ToolWindow? Window { get; init; }
    public Func<Window>? CreateWindow { get; init; }
    public Action<bool>? WindowShown { get; init; }
    public Func<Task>? Prepare { get; init; }
    public Action<QuickPanelWindow>? AttachWheel { get; init; }
    public Action<SettingsWindow>? AttachSettings { get; init; }
    public Action? AttachShell { get; init; }
    public Func<Task>? Start { get; init; }
    public Action? Ready { get; init; }
    public Action<AppSettings>? ApplySettings { get; init; }
    public Action? Stop { get; init; }
}

internal sealed class FeatureCatalog
{
    private readonly List<FeatureRegistration> _features = [];
    private readonly Dictionary<HotkeyAction, Action> _hotkeys = [];
    private readonly Dictionary<ToolWindow, FeatureRegistration> _windows = [];
    private bool _stopped;

    public void Add(FeatureRegistration feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature.Id);
        if (_stopped || _features.Any(item => item.Id == feature.Id) ||
            feature.Hotkeys.Keys.Any(_hotkeys.ContainsKey) ||
            feature.Window.HasValue != (feature.CreateWindow is not null) ||
            (feature.Window is { } window && _windows.ContainsKey(window)))
            throw new InvalidOperationException($"Invalid or duplicate feature registration: {feature.Id}.");

        _features.Add(feature);
        foreach (var (key, action) in feature.Hotkeys)
            _hotkeys.Add(key, action);
        if (feature.Window is { } keyWindow)
            _windows.Add(keyWindow, feature);
    }

    public Dictionary<ToolWindow, Func<Window>> CreateWindowFactories() =>
        _windows.ToDictionary(entry => entry.Key, entry => entry.Value.CreateWindow!);

    public bool TryInvoke(HotkeyAction hotkey)
    {
        if (_stopped || !_hotkeys.TryGetValue(hotkey, out var action)) return false;
        action();
        return true;
    }

    public void OnWindowShown(ToolWindow tool, bool userInitiated)
    {
        if (!_stopped && _windows.TryGetValue(tool, out var feature))
            feature.WindowShown?.Invoke(userInitiated);
    }

    public async Task PrepareAsync()
    {
        foreach (var feature in _features)
            if (feature.Prepare is { } prepare) await prepare();
    }

    public void AttachWheel(QuickPanelWindow panel)
    {
        foreach (var feature in _features) feature.AttachWheel?.Invoke(panel);
    }

    public void AttachShell()
    {
        foreach (var feature in _features) feature.AttachShell?.Invoke();
    }

    public void AttachSettings(SettingsWindow window)
    {
        foreach (var feature in _features) feature.AttachSettings?.Invoke(window);
    }

    public async Task StartAsync()
    {
        foreach (var feature in _features)
            if (feature.Start is { } start) await start();
    }

    public void Ready()
    {
        foreach (var feature in _features) feature.Ready?.Invoke();
    }

    public void Apply(AppSettings settings)
    {
        if (_stopped) return;
        foreach (var feature in _features) feature.ApplySettings?.Invoke(settings);
    }

    public void Stop(Action<string, Exception> report)
    {
        if (_stopped) return;
        _stopped = true;
        for (var index = _features.Count - 1; index >= 0; index--)
        {
            var feature = _features[index];
            try { feature.Stop?.Invoke(); }
            catch (Exception error) { report(feature.Id, error); }
        }
        _features.Clear();
        _hotkeys.Clear();
        _windows.Clear();
    }
}
