using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private readonly FloatDesk.Windows.Audio.WindowsAudioService _audio = new();
    private AudioControlWindow? _audioWindow;

    private void DisposeAudioModule()
    {
        try { _audioWindow?.Close(); }
        finally { _audio.Dispose(); }
    }

    private void OpenAudioControls()
    {
        if (_popupShutdownInProgress) return;
        if (_audioWindow is { IsVisible: true }) { _audioWindow.Activate(); return; }
        var window = new AudioControlWindow(_audio);
        RememberPopupPosition(window, "audio-panel");
        _audioWindow = window;
        _coordinator?.RegisterCaptureHiddenWindow(window);
        window.Closed += (_, _) =>
        {
            _coordinator?.UnregisterCaptureHiddenWindow(window);
            if (ReferenceEquals(_audioWindow, window)) _audioWindow = null;
        };
        window.Show();
        window.PositionNearCursor();
    }

    private bool _audioCycling;
    private async Task CycleAudioGroupAsync(AudioCycleGroup group)
    {
        if (_audioCycling) return;
        _audioCycling = true;
        try
        {
            var snapshot = await _audio.GetSnapshotAsync(_lifetime.Token);
            var target = FloatDesk.Core.Audio.AudioCycleSelector.ChooseNext(group, snapshot);
            if (target is null) { _tray?.ShowWarning("播放设备", "组内没有其他可用的播放设备。"); return; }
            await _audio.SetDefaultDeviceAsync(target, _lifetime.Token);
            _tray?.ShowWarning("播放设备已切换", snapshot.Devices.First(d => d.Id == target).Name);
        }
        catch (OperationCanceledException) { }
        catch { _tray?.ShowWarning("播放设备", "无法切换播放设备，请检查设备连接后重试。"); }
        finally { _audioCycling = false; }
    }
}
