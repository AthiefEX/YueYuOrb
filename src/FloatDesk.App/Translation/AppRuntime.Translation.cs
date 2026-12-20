using FloatDesk.App.Translation;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Foreground;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private void AttachTranslationModule()
    {
        _translationOverlay.PauseResumeRequested +=
            OnToggleSubtitlePauseRequested;
        _translationOverlay.ReselectRegionRequested +=
            OnReselectSubtitleRegionRequested;
        _translationOverlay.StopSubtitleRequested +=
            OnStopSubtitlesRequested;
        _translationOverlay.InteractiveOperationDismissed +=
            _translationRuntime.OnInteractiveOperationDismissed;
        _translationOverlay.TranslateExtractedTextRequested += OnTranslateExtractedTextRequested;
        _translationRuntime.SubtitleStateChanged +=
            UpdateSubtitleTrayState;
        _coordinator!.RegisterCaptureHiddenWindow(_translationOverlay);
    }

    private void DisposeTranslationOverlay()
    {
        _translationOverlay.PauseResumeRequested -=
            OnToggleSubtitlePauseRequested;
        _translationOverlay.ReselectRegionRequested -=
            OnReselectSubtitleRegionRequested;
        _translationOverlay.StopSubtitleRequested -=
            OnStopSubtitlesRequested;
        _translationOverlay.InteractiveOperationDismissed -=
            _translationRuntime.OnInteractiveOperationDismissed;
        _translationOverlay.TranslateExtractedTextRequested -= OnTranslateExtractedTextRequested;
        _translationRuntime.SubtitleStateChanged -=
            UpdateSubtitleTrayState;
        _translationRuntime.Dispose();
        _translationRegionCapture.Dispose();
        _selectedTextReader.Dispose();
        _coordinator?.UnregisterCaptureHiddenWindow(
            _translationOverlay);
        if (_translationOverlay.IsLoaded)
            _translationOverlay.Close();
    }

    private void OnTranslateSelectionRequested()
    {
        var target = _wheelTranslationTarget ?? SelectTranslationTarget();
        _wheelTranslationTarget = target;
        _panel?.HideAnimated();
        _ = TranslateWheelSelectionAsync(target);
    }

    private async Task TranslateWheelSelectionAsync(
        ForegroundSnapshot target)
    {
        try
        {
            await TranslateSelectionAsync(target, useCapturedTarget: true);
        }
        finally
        {
            if (_wheelTranslationTarget == target)
                _wheelTranslationTarget = null;
        }
    }

    private async Task TranslateSelectionAsync(
        ForegroundSnapshot target,
        bool useCapturedTarget = false)
    {
        try
        {
            await _translationRuntime.TranslateSelectionAsync(
                target,
                _lifetime.Token,
                useCapturedTarget);
        }
        catch (OperationCanceledException) when (
            _lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void OnTranslateRegionRequested()
    {
        _panel?.HideAnimated();
        _ = TranslateRegionAsync();
    }

    private async Task TranslateRegionAsync()
    {
        try
        {
            if (_ocr.AvailableLanguages.Count == 0) { await ReportEnvironmentFailureAsync(FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Ocr, "OcrLanguageUnavailable"); return; }
            await _translationRuntime.TranslateRegionAsync(
                _lifetime.Token);
        }
        catch (OperationCanceledException) when (
            _lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void OnExtractRegionTextRequested()
    {
        _panel?.HideAnimated();
        _ = ExtractRegionTextAsync();
    }

    private void OnTranslateExtractedTextRequested(TranslationRouteHandle operation, string text) =>
        _ = _translationRuntime.TranslateExtractedTextAsync(operation, text, _lifetime.Token);

    private async Task ExtractRegionTextAsync()
    {
        try
        {
            if (_ocr.AvailableLanguages.Count == 0) { await ReportEnvironmentFailureAsync(FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Ocr, "OcrLanguageUnavailable"); return; }
            await _translationRuntime.ExtractRegionTextAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void OnTranslateSubtitlesRequested()
    {
        _panel?.HideAnimated();
        _ = ToggleSubtitlesAsync();
    }

    private async Task ToggleSubtitlesAsync()
    {
        try
        {
            if (!_translationRuntime.IsSubtitleRunning && _ocr.AvailableLanguages.Count == 0) { await ReportEnvironmentFailureAsync(FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Ocr, "OcrLanguageUnavailable"); return; }
            await _translationRuntime.ToggleSubtitlesAsync(
                _lifetime.Token,
                selectRegionOnStart: true);
        }
        catch (OperationCanceledException) when (
            _lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void OnToggleSubtitlePauseRequested()
    {
        _translationRuntime.ToggleSubtitlePause();
        UpdateSubtitleTrayState();
    }

    private void OnReselectSubtitleRegionRequested() =>
        _ = ReselectSubtitleRegionAsync();

    private async Task ReselectSubtitleRegionAsync()
    {
        try
        {
            await _translationRuntime.ReselectSubtitleRegionAsync(
                _lifetime.Token);
        }
        catch (OperationCanceledException) when (
            _lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void OnStopSubtitlesRequested() =>
        _ = StopSubtitlesAsync();

    private async Task StopSubtitlesAsync()
    {
        try
        {
            await _translationRuntime.StopSubtitlesAsync();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            UpdateSubtitleTrayState();
        }
    }

    private void UpdateSubtitleTrayState() =>
        _tray?.UpdateSubtitleSession(
            _translationRuntime.IsSubtitleRunning,
            _translationRuntime.IsSubtitlePaused);

    private void ShowSubtitleWarning(string message) =>
        _tray?.ShowWarning("字幕翻译需要处理", message);

    private ForegroundSnapshot SelectTranslationTarget()
    {
        var observed = _foreground.Current;
        if (observed.TopLevelHwnd != 0 && !observed.IsOwnInteractive)
            return observed;
        if (_current.TopLevelHwnd != 0 &&
            !_current.IsOwnInteractive)
        {
            return _current;
        }
        return _lastExternal ?? _current;
    }
}
