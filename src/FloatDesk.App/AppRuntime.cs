using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using FloatDesk.App.Coordination;
using FloatDesk.App.DesktopSessions;
using FloatDesk.App.Launcher;
using FloatDesk.App.Modules;
using FloatDesk.App.Translation;
using FloatDesk.App.ViewModels;
using FloatDesk.App.Views;
using FloatDesk.Core;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Input;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Infrastructure.DesktopSessions;
using FloatDesk.Infrastructure.Settings;
using FloatDesk.Infrastructure.Translation;
using FloatDesk.Windows.Foreground;
using FloatDesk.Windows.DesktopSessions;
using FloatDesk.Windows.Input;
using FloatDesk.Windows.Launcher;
using FloatDesk.Windows.Translation;
using FloatDesk.Windows.Windows;

namespace FloatDesk.App;

internal sealed partial class AppRuntime : IDisposable
{
    private readonly AppDataPaths _paths;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly FileLogger _logger;
    private readonly SettingsCoordinator _settings;
    private readonly NotesModule _notes;
    private readonly ForegroundMonitor _foreground;
    private readonly InputLockEngine _input;
    private readonly WindowsAppLauncher _launcher = new();
    private readonly LauncherIconExtractor _launcherIconExtractor;
    private readonly LauncherIconCache _launcherIconCache;
    private readonly DpapiTranslationCredentialStore _translationCredentials;
    private readonly TranslationProviderFactory _translationProviders = new();
    private readonly WindowsScreenOcrService _ocr = new();
    private readonly TranslationOverlayWindow _translationOverlay;
    private readonly SelectedTextReader _selectedTextReader;
    private readonly TranslationRegionCaptureService _translationRegionCapture;
    private readonly TranslationRuntime _translationRuntime;
    private readonly DesktopTaskExecutionLedger _desktopTaskLedger;
    private readonly SessionExecutionLedger _desktopStartupLedger;
    private readonly ChildSessionAgentBootstrapStore?
        _desktopSessionBootstrapStore;
    private readonly DesktopSessionApplicationService _desktopSessions;
    private readonly DesktopSessionControlServer _desktopSessionControl;
    private readonly DesktopAutomationControlHandler _desktopAutomationControl;
    private readonly AutomationConnectionRegistry _automationConnections;
    private readonly AutomationTaskActivation _automationActivation;
    private readonly DispatcherTimer _desktopSessionTimer = new()
    {
        Interval = TimeSpan.FromSeconds(30)
    };
    private readonly CaptureSessionGate _captureSessionGate = new();
    private readonly RegionSelectionCoordinator _regionSelection = new();
    private readonly DispatcherTimer _inputTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _overlayTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CancellationTokenSource? _foregroundCts;
    private WindowCoordinator? _coordinator;
    private CaptureCoordinator? _captureCoordinator;
    private OrbWindow? _orb;
    private QuickPanelWindow? _panel;
    private TrayService? _tray;
    private ForegroundSnapshot _current = EmptySnapshot();
    private ForegroundSnapshot? _lastExternal;
    private ForegroundSnapshot? _wheelTranslationTarget;
    private bool _manualEnglish;
    private bool _emergencyPaused;
    private bool _sessionLocked;
    private bool _userVisible = true;
    private bool _captureActive;
    private bool _inputPollInProgress;
    private bool _disposed;

    public AppRuntime(AppDataPaths paths)
    {
        _paths = paths;
        _paths.EnsureCreated();
        _steamNetwork = new FloatDesk.Windows.Network.SteamNetworkController(paths.Root);
        _launcherIconExtractor = new LauncherIconExtractor();
        _launcherIconCache = new LauncherIconCache(
            paths.LauncherIcons,
            _launcherIconExtractor.ExtractPngAsync,
            LauncherEntryResolver.GetIconSources);
        _logger = new FileLogger(paths.Logs, incidents: new FloatDesk.Infrastructure.Diagnostics.IncidentArchive(Path.Combine(paths.Root, "incidents"), paths.Logs));
        _steamNetwork.Diagnostic += diagnostic => _ = _logger.WriteAsync(
            "network.upstream",
            new Dictionary<string, object?>
            {
                ["host"] = diagnostic.Host,
                ["ip"] = diagnostic.Address,
                ["source"] = diagnostic.Source,
                ["sniMode"] = diagnostic.SniMode,
                ["stage"] = diagnostic.Stage,
                ["elapsedMs"] = diagnostic.ElapsedMilliseconds,
                ["errorCode"] = diagnostic.ErrorCode,
                ["certificateValidated"] = diagnostic.CertificateValidated
            });
        _settings = new SettingsCoordinator(new JsonSettingsStore(paths.Root));
        _compatibilityService = new CompatibilityService(paths.Root, _settings, _logger);
        _desktopTaskLedger = new DesktopTaskExecutionLedger(
            Path.Combine(paths.Root, "desktop-sessions"));
        _desktopStartupLedger = new SessionExecutionLedger(
            Path.Combine(paths.Root, "desktop-sessions"));
        _desktopSessionBootstrapStore =
            HasDesktopSessionBrokerPayload()
                ? new ChildSessionAgentBootstrapStore()
                : null;
        var desktopSessionHost = new GlobalDesktopTaskHost(new DesktopSessionProductionHost(
            () => _settings.Current,
            CreateDesktopSessionBackendBundle,
            _desktopStartupLedger),_brightness);
        _desktopSessions = new DesktopSessionApplicationService(
            () => _settings.Current,
            _desktopTaskLedger,
            desktopSessionHost,
            log: (eventName, properties) =>
                _ = _logger.WriteAsync(eventName, properties),
            incidents: new FloatDesk.Infrastructure.Diagnostics.IncidentArchive(Path.Combine(paths.Root, "incidents"), Path.Combine(paths.Root, "logs")));
        _automationConnections=new AutomationConnectionRegistry(_settings);
        _automationConnections.ConfirmationRequested+=client=>
        {
            _=Application.Current.Dispatcher.InvokeAsync(async()=>
            {
                if(_lifetime.IsCancellationRequested)return;
                var owner=GetTool<SettingsWindow>();
                var accepted=await AutomationConnectionDialog.ShowAsync(client,owner?.IsVisible==true?owner:null);
                if(accepted&&!_lifetime.IsCancellationRequested)await _automationConnections.SetEnabledAsync(client.Id,true,_lifetime.Token);
            });
        };
        _automationActivation=new AutomationTaskActivation(_settings,_desktopSessions);
        _productOperations = new ProductOperationService((request, token) => ExecuteProductOperationAsync(request, token),
            (request, authorized, token) => ExecuteProductOperationAsync(request, token, authorized));
        _desktopAutomationControl = new DesktopAutomationControlHandler(_settings,_desktopSessions,_automationConnections,_productOperations);
        _desktopSessionControl = new DesktopSessionControlServer(_desktopAutomationControl);
        _notes = new NotesModule(paths.NotesDatabase);
        _translationCredentials = new DpapiTranslationCredentialStore(
            Path.Combine(paths.Root, "translation-secrets.dat"));
        _translationOverlay = new TranslationOverlayWindow();
        _selectedTextReader = new SelectedTextReader();
        _translationRegionCapture = new TranslationRegionCaptureService(
            _captureSessionGate,
            () => _coordinator,
            _regionSelection,
            (eventName, properties) =>
                _ = _logger.WriteAsync(eventName, properties));
        _foreground = new ForegroundMonitor();
        _translationRuntime = new TranslationRuntime(
            _translationOverlay,
            _selectedTextReader,
            _translationProviders,
            _translationCredentials,
            () => _foreground.Current,
            () => _lastExternal,
            ocr: _ocr,
            regionCapture: _translationRegionCapture,
            settingsCoordinator: _settings,
            diagnostics: (eventName, properties) =>
                _ = _logger.WriteAsync(eventName, properties),
            subtitleWarning: ShowSubtitleWarning);
        _translationRuntime.EnvironmentIssueReported += code => _ = ReportEnvironmentFailureAsync(FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Ocr, code);
        _input = new InputLockEngine(
            new WindowsInputBackend(),
            new WindowsKeyboardSwitchGuard());
        RegisterFeatures();
    }

    public async Task InitializeAsync()
    {
        await _logger.WriteAsync("startup.begin");
        try { var recovered=FloatDesk.Windows.DesktopSessions.HyperVSharedDriveLease.RecoverOrphans();if(recovered>0)await _logger.WriteAsync("sharing.orphans.recovered",new Dictionary<string,object?>{["count"]=recovered}); }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){await _logger.WriteExceptionAsync("sharing.recovery.failed",error,"RecoverSharedDrives");}
        try { await FloatDesk.Infrastructure.Settings.UserDataArchive.ApplyPendingAsync(_paths.Root, _lifetime.Token); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException)
        {
            await _logger.WriteAsync("userdata.pending.failed", new Dictionary<string, object?> { ["errorType"] = error.GetType().Name });
        }
        await _settings.InitializeAsync(_lifetime.Token);
        ThemeService.Apply(_settings.Current.General.Theme, _settings.Current.General.UiStyle);
        ThemeService.ApplyCustomBackground(_settings.Current, _paths.Assets);
        await RecoverNetworkModuleAsync();
        _desktopSessionControl.Start();
        if (_settings.Current.General.StartWithWindows)
        {
            try { StartupService.SetEnabled(true); }
            catch (Exception exception)
            {
                await _logger.WriteAsync("startup.registration.failed",
                    new Dictionary<string, object?> { ["errorType"] = exception.GetType().Name });
            }
        }
        await _features.PrepareAsync();
        var factories = _features.CreateWindowFactories();
        _orb = new OrbWindow(
            OpenQuickPanel,
            OnOrbPositionChanged,
            ShowSettings,
            OpenAi,
            OpenNotes,
            () => _ = StartCaptureAsync(CaptureMode.Region),
            ToggleOrbVisibility,
            RequestExit,
            panelToggle: ToggleQuickPanel,
            panelOpenState: () => _panel?.IsPanelOpen == true);
        _orb.AdditionalCollapseBlock = () => _audioWindow?.IsVisible == true || _brightnessWindow?.IsVisible == true;
        _panel = new QuickPanelWindow(_launcherIconCache);
        _panel.PanelOpenChanged += open => _orb?.SetPanelOpenVisual(open);
        _panel.LaunchRequested += OnLaunchRequested;
        _panel.SettingsRequested += ShowSettings;
        _features.AttachWheel(_panel);

        _coordinator = new WindowCoordinator(factories, _orb, _panel);
        _features.AttachShell();
        _coordinator.WindowCreated += ApplyToolSettings;
        _settings.Changed += OnSettingsChanged;
        _input.StatusChanged += OnInputStatusChanged;
        _foreground.Changed += OnForegroundChanged;

        _tray = new TrayService(
            OpenQuickPanel,
            ShowSettings,
            OpenNotes,
            OpenAi,
            () => _ = StartCaptureAsync(CaptureMode.Region),
            ToggleEmergencyPause,
            RequestExit,
            ToggleOrbVisibility,
            toggleSubtitlePause: OnToggleSubtitlePauseRequested,
            reselectSubtitleRegion: OnReselectSubtitleRegionRequested,
            stopSubtitles: OnStopSubtitlesRequested,
            extractRegionText: OnExtractRegionTextRequested,
            toggleNightMode: ToggleNightMode,
            recoverBrightness: RecoverBrightness,
            notificationsEnabled: () => _settings.Current.General.ShowSystemNotifications);
        UpdateSubtitleTrayState();

        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            ApplySettings(_settings.Current);
            _orb.Show();
            ApplyOrbPlacement(_settings.Current, usePrimaryMonitor: true);
            _panel.Apply(
                _settings.Current,
                _manualEnglish,
                _input.Status.Reason);
        });

        await _features.StartAsync();

        _foreground.Start();
        var initial = await _foreground.RefreshAsync(_lifetime.Token);
        await ProcessForegroundAsync(initial, _lifetime.Token);

        _inputTimer.Tick += async (_, _) => await PollInputAsync();
        _overlayTimer.Tick += (_, _) => ApplyOverlay(_foreground.Current);
        _inputTimer.Start();
        _overlayTimer.Start();
        _desktopSessionTimer.Tick += OnDesktopSessionTimerTick;
        _desktopSessionTimer.Start();

        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged +=
            OnUserPreferenceChanged;
        await _logger.WriteAsync("startup.complete");
        if (_compatibilityService.History.LastReport is not null) _ = RecheckCompatibilityAfterStartupAsync();
        await _logger.WriteAsync("environment.snapshot",CaptureSupportInfo());
        _features.Ready();
        _= _desktopSessions.ProcessEnvironmentReadyAsync(GlobalTaskTarget.Id,_lifetime.Token);
    }

    public void ShowTool(ToolWindow tool)
        => ShowTool(tool,true);

    private void ShowTool(ToolWindow tool,bool userInitiated)
    {
        if (_disposed) return;
        if (tool == ToolWindow.AiBrowser) _browserOpenWasUserInitiated = userInitiated;
        if (tool == ToolWindow.QuickPanel)
        {
            OpenQuickPanel();
            return;
        }
        var showing=System.Diagnostics.Stopwatch.StartNew();
        try { _coordinator?.ShowTool(tool);_ = _logger.WriteAsync("window.shown",new Dictionary<string,object?>{["windowType"]=tool.ToString(),["elapsedMs"]=showing.ElapsedMilliseconds}); }
        catch(Exception error) when(error is DllNotFoundException or BadImageFormatException or System.Runtime.InteropServices.COMException)
        {
            _ = _logger.WriteExceptionAsync("window.show.failed",error,tool.ToString());
            if (userInitiated) _ = ReportEnvironmentFailureAsync(tool == ToolWindow.AiBrowser ? FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.Browser : FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope.General,
                tool == ToolWindow.AiBrowser ? error.GetType().Name : "NativeDependencyMissing");
            return;
        }
        catch(Exception error){_ = _logger.WriteExceptionAsync("window.show.failed",error,tool.ToString());throw;}
        _features.OnWindowShown(tool, userInitiated);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            _lifetime.Cancel();
            _inputTimer.Stop();
            _overlayTimer.Stop();
            _desktopSessionTimer.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -=
                OnUserPreferenceChanged;
            _settings.Changed -= OnSettingsChanged;
            _input.StatusChanged -= OnInputStatusChanged;
            _foreground.Changed -= OnForegroundChanged;
            _features.Stop((id, error) =>
                _logger.WriteExceptionAsync("module.stop.failed", error, id).GetAwaiter().GetResult());
            DisposeTranslationOverlay();

            ReleaseCaptureResources();
            _ocr.Dispose();
            _launcherIconExtractor.Dispose();
            _foreground.Dispose();
            _tray?.Dispose();
            _tray = null;
            _input.DisposeAsync().AsTask().GetAwaiter().GetResult();
            FlushPopupPositionSaves();
            _settings.Dispose();
            _translationProviders.Dispose();
            _translationCredentials.Dispose();
            _lifetime.Dispose();
            _logger.WriteAsync("shutdown.complete").GetAwaiter().GetResult();
            _logger.Dispose();
        }
        finally
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -=
                OnUserPreferenceChanged;
        }
    }

    internal static RegionSelectionShutdownResult
        ShutdownRegionSelectionForApplication(
            RegionSelectionCoordinator coordinator,
            bool isOwnerThread)
    {
        return isOwnerThread
            ? coordinator.ShutdownOnOwnerThread()
            : coordinator.ShutdownAsync().GetAwaiter().GetResult();
    }

    private readonly HyperVConsoleController _settingsConsole = new();
    private readonly HyperVConsoleController _settingsNativeConsole = new();

    private SettingsWindow CreateSettingsWindow()
    {
        var window = new SettingsWindow(
            _settings,
            _paths,
            () => _current.IsOwnInteractive ? _lastExternal?.ExePath : _current.ExePath,
            _translationCredentials,
            _translationProviders,
            () => _ocr.AvailableLanguages,
            _launcherIconCache,
            audioService: _audio,
            desktopSessionActions: _desktopSessions,
            steamNetwork: _steamNetwork,
            assistantStore: _assistantStore,
            assistantCredentials: _assistantCredentials,
            openAssistant: OpenAssistant,
            diagnosticLogger: _logger,
            supportInfo: CaptureSupportInfo,
            openBrowser: OpenAi,
            reportEnvironmentFailure: ReportEnvironmentFailureAsync,
            compatibilityService: _compatibilityService,
            refreshSharedDrives: async (id, token) =>
            {
                var profile = _settings.Current.DesktopSessions.Environments.FirstOrDefault(item => item.Id == id);
                if (profile is not null && profile.Backend == DesktopSessionBackendKind.HyperV && Guid.TryParse(profile.BackendProfileId, out var vmId))
                    await _hyperVConsoleController.RefreshSharingAsync(vmId, DesktopSessionSharing.ActivePaths(profile), token);
            });
        window.UseSharedConsoleControllers(_settingsConsole, _settingsNativeConsole, OpenDesktopSettingsFromConsole);
        _features.AttachSettings(window);
        return window;
    }

    private void OpenDesktopSettingsFromConsole()
    {
        ShowSettings();
        GetTool<SettingsWindow>()?.SelectDesktopSessionsPage();
    }

    private void OpenQuickPanel()
    {
        if (_panel is null || _orb is null || !_userVisible)
            return;
        _wheelTranslationTarget = SelectTranslationTarget();
        _panel.Apply(_settings.Current, _manualEnglish, _input.Status.Reason);
        _panel.ShowNear(_orb, GetPhysicalBounds(_orb));
    }

    private void ToggleQuickPanel(bool panelWasOpenAtPress)
    {
        if (_panel is null || _orb is null || !_userVisible)
            return;
        if (!panelWasOpenAtPress && !_panel.IsPanelOpen)
        {
            _wheelTranslationTarget = SelectTranslationTarget();
            _panel.Apply(_settings.Current, _manualEnglish, _input.Status.Reason);
        }
        _panel.ToggleNear(
            _orb,
            GetPhysicalBounds(_orb),
            panelWasOpenAtPress);
    }

    private void ShowSettings() => ShowTool(ToolWindow.Settings);

    private void OpenAi() => ShowTool(ToolWindow.AiBrowser);

    private void OpenNotes() => ShowTool(ToolWindow.Notes);

    private async void OnLaunchRequested(LauncherItem item)
    {
        _panel?.HideAnimated();
        var result = await _launcher.LaunchAsync(item, _lifetime.Token);
        if (!result.Success)
        {
            MessageBox.Show(
                result.Message ?? "无法启动应用。",
                $"{ProductInfo.Name}快捷应用",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnHotkeyPressed(HotkeyAction action) => _features.TryInvoke(action);

    private void ToggleOrbVisibility()
    {
        _userVisible = !_userVisible;
        ApplyOverlay(_foreground.Current);
        if (!_userVisible)
            _panel?.HideAnimated();
    }

    private async Task ReEvaluateCurrentAsync()
    {
        try
        {
            var snapshot = await _foreground.RefreshAsync(_lifetime.Token);
            await ProcessForegroundAsync(snapshot, _lifetime.Token, debounce: false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
    }

    private void OnForegroundChanged(ForegroundSnapshot snapshot) =>
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(
            () => ScheduleForeground(snapshot));

    private void ScheduleForeground(ForegroundSnapshot snapshot)
    {
        _foregroundCts?.Cancel();
        _foregroundCts?.Dispose();
        _foregroundCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _foregroundCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(50, token);
                var current = await _foreground.RefreshAsync(token);
                await ProcessForegroundAsync(current, token, debounce: false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await _logger.WriteAsync(
                    "foreground.processing.failed",
                    new Dictionary<string, object?>
                    {
                        ["type"] = exception.GetType().Name
                    });
            }
        }, token);
    }

    private async Task ProcessForegroundAsync(
        ForegroundSnapshot snapshot,
        CancellationToken cancellationToken,
        bool debounce = true)
    {
        if (debounce)
            await Task.Delay(50, cancellationToken);
        var foregroundChanged =
            !ForegroundMonitor.HasSameIdentity(_current, snapshot);
        _current = snapshot;
        if (snapshot.TopLevelHwnd != 0 && !snapshot.IsOwnInteractive)
            _lastExternal = snapshot;

        var rules = _settings.Current.InputLock.Rules;
        var context = new InputContext(
            _sessionLocked,
            _emergencyPaused,
            _captureActive,
            _manualEnglish,
            _settings.Current.InputLock.AutoEnabled);
        if (foregroundChanged)
        {
            var decision = InputPolicy.Decide(snapshot, context, rules);
            _ = _logger.WriteAsync(
                "input.foreground.decision",
                new Dictionary<string, object?>
                {
                    ["epoch"] = snapshot.Epoch,
                    ["foregroundHwnd"] = snapshot.TopLevelHwnd.ToInt64(),
                    ["focusHwnd"] = snapshot.FocusHwnd.ToInt64(),
                    ["foregroundPid"] = snapshot.ProcessId,
                    ["threadId"] = snapshot.ThreadId,
                    ["foregroundPath"] = snapshot.ExePath,
                    ["foregroundOwn"] = snapshot.IsOwnInteractive,
                    ["manualEnabled"] = _manualEnglish,
                    ["autoEnabled"] = _settings.Current.InputLock.AutoEnabled,
                    ["action"] = decision.Action.ToString(),
                    ["reason"] = decision.Reason
                });
        }
        await _input.UpdateAsync(
            snapshot,
            context,
            rules,
            new InputLockOptions(_settings.Current.InputLock.TargetKlid),
            cancellationToken);
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(
            () =>
            {
                if (foregroundChanged)
                    ApplyOverlay(snapshot);
                UpdateInputPollingCadence();
            });
    }

    private void ApplyOverlay(ForegroundSnapshot snapshot)
    {
        if (_orb is null || _disposed)
            return;
        var isFullscreen = snapshot.TopLevelHwnd != 0 &&
                           !snapshot.IsOwnInteractive &&
                           DisplayTopology.IsLikelyFullscreen(snapshot.TopLevelHwnd);
        var decision = OverlayPolicy.Evaluate(
            _userVisible,
            isFullscreen,
            _captureActive,
            _settings.Current.Overlay.AlwaysOnTop,
            _settings.Current.Overlay.FullscreenPolicy);
        _orb.ApplyOverlay(decision.Visible, decision.Topmost);
        if (!decision.Visible)
            _panel?.HideAnimated();
    }

    private void OnSettingsChanged(AppSettings settings) =>
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            ApplySettings(settings);
            ApplyOverlay(_foreground.Current);
        });

    private void ApplySettings(AppSettings settings)
    {
        ThemeService.Apply(settings.General.Theme, settings.General.UiStyle);
        ThemeService.ApplyCustomBackground(settings, _paths.Assets);
        _orb?.ApplySettings(settings);
        KeepOrbOnCurrentMonitor();
        _launcherIconCache.ScheduleMaintenance(settings.Launchers);
        _panel?.Apply(
            settings,
            _manualEnglish,
            _emergencyPaused ? "紧急暂停已开启" : _input.Status.Reason);
        _features.Apply(settings);
    }

    private void OnOrbPositionChanged(PixelRect bounds)
    {
        if (_settings.Current.Orb.PositionLocked)
            return;
        var monitor = DisplayTopology.FromPoint(bounds.Location);
        if (monitor is null)
            return;
        var width = Math.Max(1, monitor.WorkArea.Width - bounds.Width);
        var height = Math.Max(1, monitor.WorkArea.Height - bounds.Height);
        var relativeX = Math.Clamp((bounds.Left - monitor.WorkArea.Left) / (double)width, 0, 1);
        var relativeY = Math.Clamp((bounds.Top - monitor.WorkArea.Top) / (double)height, 0, 1);
        _ = _settings.UpdateAsync(
            current => current with
            {
                Windows =
                [
                    .. current.Windows.Where(placement => placement.Id != "orb"),
                    new WindowPlacement(
                        "orb",
                        monitor.DeviceName,
                        relativeX,
                        relativeY,
                        bounds.Width,
                        bounds.Height)
                ]
            },
            _lifetime.Token);
    }

    private void ApplyOrbPlacement(
        AppSettings settings,
        bool usePrimaryMonitor = false)
    {
        if (_orb is null)
            return;
        var placement = settings.Windows.FirstOrDefault(item => item.Id == "orb");
        var monitors = DisplayTopology.GetMonitors();
        var monitor = usePrimaryMonitor
            ? DisplayTopology.SelectPrimaryMonitor(monitors)
            : monitors.FirstOrDefault(
                item => item.DeviceName == placement?.MonitorId)
                ?? DisplayTopology.SelectPrimaryMonitor(monitors);
        if (monitor is null)
            return;
        var bounds = GetPhysicalBounds(_orb);
        PixelPoint point;
        if (placement is null)
        {
            point = new PixelPoint(
                monitor.WorkArea.Right - bounds.Width - 12,
                monitor.WorkArea.Top + (monitor.WorkArea.Height - bounds.Height) / 2);
        }
        else
        {
            var x = monitor.WorkArea.Left +
                    (int)Math.Round(placement.RelativeX * Math.Max(0, monitor.WorkArea.Width - bounds.Width));
            var y = monitor.WorkArea.Top +
                    (int)Math.Round(placement.RelativeY * Math.Max(0, monitor.WorkArea.Height - bounds.Height));
            point = new PixelPoint(x, y);
        }
        var clamped = OrbPlacement.Clamp(
            new PixelRect(point.X, point.Y, bounds.Width, bounds.Height),
            monitor.WorkArea);
        _orb.SetPosition(clamped);
    }

    private void KeepOrbOnCurrentMonitor()
    {
        if (_orb is null || !_orb.IsVisible)
            return;
        var bounds = GetPhysicalBounds(_orb);
        var monitor = DisplayTopology.FromPoint(
            new PixelPoint(
                bounds.Left + (bounds.Width / 2),
                bounds.Top + (bounds.Height / 2)));
        if (monitor is null)
            return;
        var clamped = OrbPlacement.Clamp(bounds, monitor.WorkArea);
        if (clamped != bounds)
            _orb.SetPosition(clamped);
    }

    private void OnSessionSwitch(
        object sender,
        Microsoft.Win32.SessionSwitchEventArgs e)
    {
        _sessionLocked = e.Reason is
            Microsoft.Win32.SessionSwitchReason.SessionLock or
            Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect;
        _translationRuntime.SetSessionLocked(_sessionLocked);
        if (_sessionLocked) { _assistantRuntime?.RevokePermissions(); StopAssistantAudio(); }
        UpdateInputPollingCadence();
        if (!_sessionLocked)
            _ = ReEvaluateCurrentAsync();
    }

    private void OnPowerModeChanged(
        object sender,
        Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume)
        {
            _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(
                async () =>
                {
                    var snapshot = await _foreground.RefreshAsync(_lifetime.Token);
                    await ProcessForegroundAsync(snapshot, _lifetime.Token);
                });
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_orb is null)
            return;
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            _orb.ApplySettings(_settings.Current);
            ApplyOrbPlacement(_settings.Current);
            _translationRuntime.HandleDisplayTopologyChanged();
            ApplyOverlay(_foreground.Current);
        });
    }

    private void OnUserPreferenceChanged(
        object sender,
        Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (_disposed)
            return;
        _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
                return;
            var current = _settings.Current;
            var app = System.Windows.Application.Current;
            var wasEndfield = app.TryFindResource("IsEndfieldStyle") is true;
            var previousSurface = (app.TryFindResource("SurfaceBrush") as System.Windows.Media.SolidColorBrush)?.Color;
            ThemeService.Apply(current.General.Theme, current.General.UiStyle);
            ThemeService.ApplyCustomBackground(current, _paths.Assets);
            var isEndfield = app.TryFindResource("IsEndfieldStyle") is true;
            var nextSurface = (app.TryFindResource("SurfaceBrush") as System.Windows.Media.SolidColorBrush)?.Color;
            if (wasEndfield != isEndfield || (isEndfield && previousSurface != nextSurface))
            {
                _orb?.ApplySettings(current);
                KeepOrbOnCurrentMonitor();
                _panel?.Apply(current, _manualEnglish, _emergencyPaused ? "紧急暂停已开启" : _input.Status.Reason);
            }
            if (GetTool<AiBrowserWindow>() is { } browser)
                browser.ApplySettings(_settings.Current);
            GetTool<AssistantWindow>()?.ApplySettings(_settings.Current);
        });
    }

    private async void RequestExit()
    {
        var notes = GetTool<NotesWindow>();
        if (notes?.HasUnsavedChanges == true)
        {
            await notes.FlushAsync(_lifetime.Token);
            if (notes.HasUnsavedChanges)
            {
                MessageBox.Show(
                    "笔记保存失败，内容仍保留在记事本窗口。请重试、另存为文本或明确取消退出。",
                    "退出已取消",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                await notes.ShowAndActivateAsync();
                return;
            }
        }
        await _desktopSessions.ShutdownAsync(_lifetime.Token);
        if (await PreparePopupShutdownAsync())
            System.Windows.Application.Current.Shutdown();
    }

    private T? GetTool<T>() where T : Window =>
        _coordinator?.ToolWindows.OfType<T>().FirstOrDefault();

    private static PixelRect GetPhysicalBounds(Window window)
    {
        var native = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (native != 0 &&
            GetWindowRect(native, out var rect))
        {
            return new PixelRect(
                rect.Left,
                rect.Top,
                Math.Max(0, rect.Right - rect.Left),
                Math.Max(0, rect.Bottom - rect.Top));
        }
        return new PixelRect(
            (int)Math.Round(window.Left),
            (int)Math.Round(window.Top),
            Math.Max(1, (int)Math.Round(window.ActualWidth)),
            Math.Max(1, (int)Math.Round(window.ActualHeight)));
    }

    private static ForegroundSnapshot EmptySnapshot() =>
        new(0, 0, 0, 0, 0, null, null, false);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(
        System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetWindowRect(
        nint hwnd,
        out WindowRect rect);

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WindowRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }
}
