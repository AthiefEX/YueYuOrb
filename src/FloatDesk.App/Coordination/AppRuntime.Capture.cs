using System.Windows;
using FloatDesk.App.Coordination;
using FloatDesk.Core;
using FloatDesk.Core.Models;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private void ReleaseCaptureResources()
    {
        _captureCoordinator?.Dispose();
        var regionShutdown = ShutdownRegionSelectionForApplication(
            _regionSelection,
            System.Windows.Application.Current?.Dispatcher.CheckAccess() == true);
        if (!regionShutdown.Drained)
        {
            _logger.WriteAsync(
                "capture.region.shutdown.undrained",
                new Dictionary<string, object?>
                {
                    ["pendingCleanupCount"] =
                        regionShutdown.PendingCleanupCount
                }).GetAwaiter().GetResult();
        }
        _captureSessionGate.Dispose();
    }

    private void AttachCaptureModule()
    {
        _captureCoordinator = new CaptureCoordinator(
            _coordinator!,
            _input,
            () => _settings.Current,
            () => _lastExternal?.TopLevelHwnd ?? 0,
            active =>
            {
                _captureActive = active;
                if (active)
                    _translationRuntime.PauseForCapture();
                else
                    _translationRuntime.ResumeAfterCapture();
                UpdateInputPollingCadence();
            },
            (eventName, properties) =>
                _ = _logger.WriteAsync(eventName, properties),
            sessionGate: _captureSessionGate,
            regionSelection: _regionSelection);
    }

    private async Task StartCaptureAsync(CaptureMode mode)
    {
        if (_captureCoordinator is null)
            return;
        var capturePaused =
            await _translationRuntime.PauseForCaptureAsync();
        try
        {
            _panel?.PrepareForScreenCapture();
            var result = await _captureCoordinator.StartAsync(
                mode,
                _lifetime.Token);
            if (!result.Success &&
                result.ErrorCode is not ("CaptureCancelled" or "CaptureBusy"))
            {
                MessageBox.Show(
                    result.Message ?? "截图失败。",
                    $"{ProductInfo.Name}截图",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            ApplyOverlay(_foreground.Current);
        }
        finally
        {
            if (capturePaused)
                _translationRuntime.ResumeAfterCapture();
        }
    }
}
