using FloatDesk.Core.Input;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Foreground;

namespace FloatDesk.App;

internal sealed partial class AppRuntime
{
    private void ToggleManualEnglish()
    {
        _manualEnglish = !_manualEnglish;
        _ = _logger.WriteAsync(
            "input.manual.toggle",
            new Dictionary<string, object?>
            {
                ["enabled"] = _manualEnglish,
                ["foregroundHwnd"] = _current.TopLevelHwnd.ToInt64(),
                ["foregroundPid"] = _current.ProcessId,
                ["foregroundPath"] = _current.ExePath,
                ["foregroundOwn"] = _current.IsOwnInteractive,
                ["lastExternalHwnd"] = _lastExternal?.TopLevelHwnd.ToInt64(),
                ["lastExternalPid"] = _lastExternal?.ProcessId,
                ["lastExternalPath"] = _lastExternal?.ExePath
            });
        _ = ReEvaluateCurrentAsync();
    }

    private void ToggleEmergencyPause()
    {
        _emergencyPaused = !_emergencyPaused;
        _translationRuntime.SetEmergencyPaused(_emergencyPaused);
        _panel?.Apply(
            _settings.Current,
            _manualEnglish,
            _emergencyPaused ? "紧急暂停已开启" : _input.Status.Reason);
        _ = ReEvaluateCurrentAsync();
    }

    private async Task PollInputAsync()
    {
        if (_inputPollInProgress)
            return;
        _inputPollInProgress = true;
        try
        {
            if (_disposed || _captureActive || _sessionLocked)
            {
                UpdateInputPollingCadence();
                return;
            }
            var rules = _settings.Current.InputLock.Rules;
            var decision = InputPolicy.Decide(
                _current,
                new InputContext(
                    _sessionLocked,
                    _emergencyPaused,
                    _captureActive,
                    _manualEnglish,
                    _settings.Current.InputLock.AutoEnabled),
                rules);
            if (decision.Action != InputAction.LockEnglish &&
                !_input.HasPendingRestore)
                return;
            var refreshed = await _foreground.RefreshAsync(_lifetime.Token);
            await ProcessForegroundAsync(refreshed, _lifetime.Token, debounce: false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            await _logger.WriteAsync(
                "input.poll.failed",
                new Dictionary<string, object?>
                {
                    ["type"] = exception.GetType().Name
                });
        }
        finally
        {
            _inputPollInProgress = false;
        }
    }

    private void OnInputStatusChanged(InputStatus status)
    {
        _ = _logger.WriteAsync(
            "input.status",
            new Dictionary<string, object?>
            {
                ["state"] = status.State.ToString(),
                ["epoch"] = status.Epoch,
                ["reason"] = status.Reason,
                ["active"] = _input.IsActive,
                ["pendingRestore"] = _input.HasPendingRestore
            });
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (_panel is null)
                return;
            _panel.UpdateInputStatus(
                _manualEnglish,
                _emergencyPaused ? "紧急暂停已开启" : status.Reason);
            UpdateInputPollingCadence();
        });
    }

    private void UpdateInputPollingCadence()
    {
        var interval = _input.IsActive && !_captureActive && !_sessionLocked
            ? TimeSpan.FromMilliseconds(50)
            : TimeSpan.FromMilliseconds(250);
        if (_inputTimer.Interval != interval)
            _inputTimer.Interval = interval;
    }
}
