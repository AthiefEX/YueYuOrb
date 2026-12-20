using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FloatDesk.App.Launcher;
using FloatDesk.App.Translation;
using FloatDesk.App.ViewModels;
using FloatDesk.Core;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Launcher;
using FloatDesk.Core.Models;
using FloatDesk.Core.Translation;
using FloatDesk.Infrastructure.Settings;
using FloatDesk.Windows.Launcher;

namespace FloatDesk.App.Views;

public partial class SettingsWindow : Window
{
    private static readonly JsonSerializerOptions SettingsJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ISettingsCoordinator _settings;
    private readonly AppDataPaths _paths;
    private readonly Func<string?>? _currentAppPath;
    private readonly ITranslationCredentialStore _translationCredentials;
    private readonly TranslationSettingsApplier _translationApplier;
    private readonly TranslationConnectionTester _translationConnectionTester;
    private readonly Func<IReadOnlyList<OcrLanguageOption>> _getOcrLanguages;
    private readonly TranslationCredentialIntentState _translationCredentialIntent = new();
    private readonly TranslationConnectionTestState _translationTestState = new();
    private readonly TranslationConnectionTestStatusState _translationTestStatus;
    private readonly SettingsReloadCoordinator _reloadCoordinator;
    private readonly SettingsPreferenceWorkflow _preferenceWorkflow;
    private readonly LauncherEntryResolver _launcherEntryResolver = new();
    private readonly LauncherDropOperationGate _launcherDropGate = new();
    private readonly ILauncherIconProvider? _launcherIconProvider;
    private readonly DesktopSessions.IDesktopSessionSettingsActions?
        _desktopSessionActions;
    private SettingsViewModel _viewModel;
    private bool _applyInProgress;
    private (AppTheme Theme, bool Dark) _appliedWheelPillTheme;

    public event Action<AppSettings>? Applied;

    public void SelectDesktopSessionsPage() =>
        SettingsTabControl.SelectedItem = DesktopSessionsSettingsTab;

    public SettingsWindow(
        ISettingsCoordinator settings,
        AppDataPaths paths,
        Func<string?>? currentAppPath,
        ITranslationCredentialStore translationCredentials,
        ITranslationProviderFactory translationProviders,
        Func<IReadOnlyList<OcrLanguageOption>> getOcrLanguages,
        ILauncherIconProvider? launcherIconProvider = null,
        IAudioService? audioService = null,
        DesktopSessions.IDesktopSessionSettingsActions?
            desktopSessionActions = null,
        FloatDesk.Windows.Network.SteamNetworkController? steamNetwork = null,
        FloatDesk.Core.Assistant.IAssistantStore? assistantStore = null,
        FloatDesk.Core.Assistant.IAssistantCredentialStore? assistantCredentials = null,
        Action? openAssistant = null,
        FloatDesk.Infrastructure.Diagnostics.FileLogger? diagnosticLogger = null,
        Func<IReadOnlyDictionary<string,object?>>? supportInfo = null,
        Action? openBrowser = null,
        Func<Guid, CancellationToken, Task>? refreshSharedDrives = null,
        Func<FloatDesk.Windows.Diagnostics.EnvironmentFeatureScope, string?, Task>? reportEnvironmentFailure = null,
        CompatibilityService? compatibilityService = null)
    {
        InitializeComponent();
        SourceInitialized += OnSettingsWindowSourceInitialized;
        GlassWindowFrame.Prepare(this);
        _settings = settings;
        _refreshSharedDrives = refreshSharedDrives;
        _reportEnvironmentFailure = reportEnvironmentFailure;
        SettingsWheelRouting.Enable(this);
        _audioService = audioService;
        _paths = paths;
        _currentAppPath = currentAppPath;
        _translationCredentials = translationCredentials ??
            throw new ArgumentNullException(nameof(translationCredentials));
        _getOcrLanguages = getOcrLanguages ??
            throw new ArgumentNullException(nameof(getOcrLanguages));
        _launcherIconProvider = launcherIconProvider;
        _desktopSessionActions = desktopSessionActions;
        _translationApplier = new TranslationSettingsApplier(
            settings,
            translationCredentials);
        _translationConnectionTester = new TranslationConnectionTester(
            translationCredentials,
            translationProviders ??
                throw new ArgumentNullException(nameof(translationProviders)));
        _translationTestStatus = new TranslationConnectionTestStatusState(
            _translationTestState);
        _reloadCoordinator = new SettingsReloadCoordinator(
            () => _settings.Current,
            _translationCredentials,
            _getOcrLanguages,
            ApplyReloadedViewModel);
        _preferenceWorkflow = new SettingsPreferenceWorkflow(
            _settings,
            _reloadCoordinator,
            StartupService.SetEnabled,
            settings => Applied?.Invoke(settings));
        _viewModel = SettingsViewModel.From(
            settings.Current,
            ocrLanguages: getOcrLanguages());
        _viewModel.LauncherIconProvider = _launcherIconProvider;
        DataContext = _viewModel;
        var theme = (AppTheme)_viewModel.ThemeIndex;
        _appliedWheelPillTheme = (theme, ThemeService.IsDarkActive(theme));
        UpdateWheelPillThemeTabs(_appliedWheelPillTheme.Dark);
        ApplyTranslationProviderLayout();
        Loaded += OnSettingsWindowLoaded;
        DataContextChanged += OnAudioDataContextChanged;
        PermissionBadgeText.Text = AdministratorStartup.IsElevated() ? "管理员权限" : "普通权限";
        InitializeFeaturePages(steamNetwork, assistantStore, assistantCredentials, openAssistant,
            openBrowser, diagnosticLogger, supportInfo, compatibilityService);
        ObserveEditableSettings(_viewModel, true);
        ThemeService.ThemeApplied += OnWheelPillThemeApplied;
        Closed += (_, _) =>
        {
            ThemeService.ThemeApplied -= OnWheelPillThemeApplied;
            ObserveEditableSettings(_viewModel, false);
        };
        Closing += (_, _) =>
        {
            CancelLauncherDrop();
            CancelTranslationTest();
            ResetTranslationCredentialIntent();
        };
    }

    private async void OnSettingsWindowLoaded(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshTranslationKeyStatusAsync();
        await RefreshAudioDevicesAsync();
    }

    private void OnSettingsWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is HwndSource source)
            source.AddHook(WindowProcedure);
    }

    private nint WindowProcedure(
        nint hwnd,
        int message,
        nint wParam,
        nint lParam,
        ref bool handled)
    {
        const int WmNcHitTest = 0x0084;
        const int WmNcMouseMove = 0x00A0;
        const int WmNcMouseLeave = 0x02A2;
        const int HtMaxButton = 9;
        if (message == WmNcMouseMove || message == WmNcMouseLeave)
            GlassWindowFrame.SetIsSnapHover(MaximizeSettingsButton, message == WmNcMouseMove && wParam == HtMaxButton);
        if (message != WmNcHitTest || !MaximizeSettingsButton.IsVisible)
            return nint.Zero;

        var packed = lParam.ToInt64();
        var screenPoint = new Point(
            unchecked((short)(packed & 0xFFFF)),
            unchecked((short)((packed >> 16) & 0xFFFF)));
        var clientPoint = PointFromScreen(screenPoint);
        var buttonStart = MaximizeSettingsButton.TranslatePoint(
            new Point(0, 0),
            this);
        var buttonEnd = new Point(
            buttonStart.X + MaximizeSettingsButton.ActualWidth,
            buttonStart.Y + MaximizeSettingsButton.ActualHeight);
        if (clientPoint.X >= buttonStart.X &&
            clientPoint.X <= buttonEnd.X &&
            clientPoint.Y >= buttonStart.Y &&
            clientPoint.Y <= buttonEnd.Y)
        {
            handled = true;
            return HtMaxButton;
        }

        return nint.Zero;
    }

    private void OnTitleBarMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // The mouse button may have been released between the event and drag.
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        ToggleMaximize();

    private void OnCloseSettingsClick(object sender, RoutedEventArgs e) =>
        Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnSettingsTabSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (SettingsTabControl is null || !ReferenceEquals(e.Source, SettingsTabControl))
            return;
        if (SettingsTabControl.SelectedItem is TabItem selectedTab)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(selectedTab.BringIntoView));
        if (!SystemParameters.ClientAreaAnimation ||
            SystemParameters.HighContrast)
        {
            return;
        }

        SettingsTabControl.ApplyTemplate();
        if (SettingsTabControl.Template?.FindName(
                "PART_SelectedContentHost",
                SettingsTabControl) is not ContentPresenter contentHost)
        {
            return;
        }

        contentHost.RenderTransform = new TranslateTransform(0, 6);
        contentHost.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new QuadraticEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            });
        ((TranslateTransform)contentHost.RenderTransform).BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new QuadraticEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            });
    }

    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (_applyInProgress || _networkBusy)
            return;
        try
        {
            ResetTranslationCredentialIntentIfIdentityChanged();
            if (!_viewModel.TryBuildCandidate(
                    _settings.Current,
                    out _,
                    out var validationError))
            {
                SaveStatusText.Text = validationError;
                SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SettingsWarningBrush");
                return;
            }
            CancelLauncherDrop();
            _applyInProgress = true;
            SaveStatusText.Text = "正在保存设置…";
            EnsureTranslationCredentialIntentTarget();
            AppSettings? savedSnapshot = null;
            var stagedApiKey = TranslationApiKeyBox.Password;
            var result = await _translationApplier.ApplyAsync(
                current =>
                {
                    if (_viewModel.TryBuildCandidate(
                            current,
                            out var candidate,
                            out _))
                    {
                        savedSnapshot = candidate;
                        return candidate;
                    }
                    return current;
                },
                stagedApiKey,
                _viewModel.ClearSavedTranslationKey,
                _translationCredentialIntent.Target,
                CancellationToken.None);
            SaveStatusText.Text = result.Success
                ? result.Message ?? "已保存。"
                : result.Message ?? "保存失败。";
            SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty,
                result.Success ? "SettingsSuccessBrush" : "SettingsDangerBrush");
            var settingsSaved = result.Success ||
                result.ErrorCode is
                    "TranslationKeySaveFailed" or
                    "TranslationKeyDeleteFailed" or
                    "TranslationCredentialTargetChanged";
            if (!settingsSaved)
                return;
            if (savedSnapshot is not null)
            {
                StartupService.SetEnabled(
                    savedSnapshot.General.StartWithWindows);
                Applied?.Invoke(savedSnapshot);
            }
            if (result.Success ||
                result.ErrorCode == "TranslationCredentialTargetChanged")
            {
                ResetTranslationCredentialIntent();
            }
            await ReloadViewModelAsync(savedSnapshot);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            SaveStatusText.Text = $"保存失败：{exception.GetType().Name}";
            SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SettingsDangerBrush");
        }
        finally
        {
            _applyInProgress = false;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnTranslationProviderSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        ResetTranslationCredentialIntentIfIdentityChanged();
        ApplyTranslationProviderLayout();
        if (IsLoaded)
            _ = RefreshTranslationKeyStatusAsync();
    }

    private void OnTranslationEndpointLostKeyboardFocus(
        object sender,
        KeyboardFocusChangedEventArgs e)
    {
        ResetTranslationCredentialIntentIfIdentityChanged();
        if (IsLoaded)
            _ = RefreshTranslationKeyStatusAsync();
    }

    private void OnTranslationApiKeyPasswordChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (!IsLoaded || TranslationKeyStatusText is null)
            return;
        if (TranslationApiKeyBox.Password.Length > 0)
        {
            _translationCredentialIntent.Mark(
                CurrentTranslationCredentialTarget());
        }
        else if (!_viewModel.ClearSavedTranslationKey)
        {
            _translationCredentialIntent.Clear();
        }
        TranslationKeyStatusText.Text =
            TranslationApiKeyBox.Password.Length > 0
                ? "已输入新密钥，点击“应用”后加密保存。"
                : _viewModel.HasSavedTranslationKey
                    ? "已保存（Windows DPAPI 加密）。"
                    : "未保存 API 密钥。";
    }

    private void OnClearSavedTranslationKeyChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (!IsLoaded)
            return;
        if (_viewModel.ClearSavedTranslationKey &&
            TranslationApiKeyBox.Password.Length == 0)
        {
            _translationCredentialIntent.Mark(
                CurrentTranslationCredentialTarget());
            TranslationKeyStatusText.Text =
                "已保存密钥将在点击“应用”后清除。";
            return;
        }
        if (!_viewModel.ClearSavedTranslationKey &&
            TranslationApiKeyBox.Password.Length == 0)
        {
            _translationCredentialIntent.Clear();
        }
        _ = RefreshTranslationKeyStatusAsync();
    }

    private async void OnTestTranslationConnectionClick(
        object sender,
        RoutedEventArgs e)
    {
        CancelTranslationTest();
        ResetTranslationCredentialIntentIfIdentityChanged();
        EnsureTranslationCredentialIntentTarget();
        if (!_viewModel.TryBuildCandidate(
                _settings.Current,
                out var candidate,
                out var validationError))
        {
            TranslationTestStatusText.Text = validationError;
            return;
        }
        var validation = SettingsValidator.Validate(candidate);
        if (validation.Count > 0)
        {
            TranslationTestStatusText.Text = string.Join(" ", validation);
            return;
        }
        if (!CurrentTranslationCredentialTarget().Matches(
                candidate.Translation))
        {
            TranslationTestStatusText.Text =
                "翻译服务或接口已变化，请重新确认密钥后再测试连接。";
            return;
        }

        var testTarget = TranslationCredentialTarget.From(
            candidate.Translation);
        var operation = _translationTestState.Start(testTarget);
        TestTranslationConnectionButton.IsEnabled = false;
        SetTranslationTestStatus(operation, "正在测试连接…");
        try
        {
            var result = await _translationConnectionTester.TestAsync(
                candidate.Translation,
                TranslationApiKeyBox.Password,
                operation.Token);
            SetTranslationTestStatus(
                operation,
                result.Message ?? (result.Success ? "连接成功。" : "连接失败。"));
        }
        catch (OperationCanceledException) when (
            operation.Token.IsCancellationRequested)
        {
            SetTranslationTestStatus(operation, "连接测试已取消。");
        }
        catch (Exception exception)
        {
            SetTranslationTestStatus(
                operation,
                $"连接测试失败：{exception.GetType().Name}");
        }
        finally
        {
            var completion = _translationTestState.Complete(
                operation,
                CurrentTranslationCredentialTarget());
            if (completion.ShouldReenableControls)
                EnableTranslationTestButton();
        }
    }

    private void SetTranslationTestStatus(
        TranslationConnectionTestOperation operation,
        string status)
    {
        _translationTestStatus.Show(
            operation,
            CurrentTranslationCredentialTarget(),
            status);
        if (TranslationTestStatusText is not null)
        {
            TranslationTestStatusText.Text = _translationTestStatus.Text;
        }
    }

    private async Task ReloadViewModelAsync(AppSettings? savedSnapshot = null)
    {
        await _reloadCoordinator.ReloadAsync(savedSnapshot);
        await RefreshTranslationKeyStatusAsync();
    }

    private void ApplyReloadedViewModel(SettingsViewModel viewModel)
    {
        CancelLauncherDrop();
        ObserveEditableSettings(_viewModel, false);
        _viewModel = viewModel;
        _viewModel.SetResourceGpuDevices(_resourceGpuDevices);
        _viewModel.LauncherIconProvider = _launcherIconProvider;
        DataContext = _viewModel;
        UpdateWheelPillThemeTabs(ThemeService.IsDarkActive((AppTheme)_viewModel.ThemeIndex));
        ApplyTranslationProviderLayout();
        RefreshDesktopSessionsPage();
        ObserveEditableSettings(_viewModel, true);
    }

    private void ObserveEditableSettings(SettingsViewModel model, bool observe)
    {
        foreach (var collection in new System.Collections.Specialized.INotifyCollectionChanged[] { model.Launchers, model.InputRules, model.BrowserSites })
        {
            if (observe) collection.CollectionChanged += OnEditableCollectionChanged;
            else collection.CollectionChanged -= OnEditableCollectionChanged;
        }
        if (observe) model.PropertyChanged += OnEditableSettingChanged;
        else model.PropertyChanged -= OnEditableSettingChanged;
    }

    private void OnEditableCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        ShowPendingSettings();

    private void OnEditableSettingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.ThemeIndex))
            UpdateWheelPillThemeTabs(ThemeService.IsDarkActive((AppTheme)_viewModel.ThemeIndex));

        if (e.PropertyName is not (nameof(SettingsViewModel.HasSavedTranslationKey)
            or nameof(SettingsViewModel.LauncherIconProvider)
            or nameof(SettingsViewModel.AudioDeviceStatus)
            or nameof(SettingsViewModel.SelectedAudioGroup)
            or nameof(SettingsViewModel.SelectedAudioGroupDevice)))
            ShowPendingSettings();
    }

    private void OnWheelPillThemeApplied(AppTheme theme, bool dark)
    {
        if (_appliedWheelPillTheme == (theme, dark))
            return;

        _appliedWheelPillTheme = (theme, dark);
        UpdateWheelPillThemeTabs(dark);
    }

    private void UpdateWheelPillThemeTabs(bool dark)
    {
        WheelPillLightTab.Header = dark ? "浅色模式" : "浅色模式（当前）";
        WheelPillDarkTab.Header = dark ? "深色模式（当前）" : "深色模式";
        WheelPillThemeTabs.SelectedItem = dark ? WheelPillDarkTab : WheelPillLightTab;
    }

    private void ShowPendingSettings()
    {
        if (_applyInProgress) return;
        SaveStatusText.Text = "有未保存的修改";
        SaveStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SettingsWarningBrush");
    }

    private async Task RefreshTranslationKeyStatusAsync()
    {
        if (TranslationKeyStatusText is null ||
            TranslationEndpointTextBox is null ||
            TranslationProviderComboBox is null)
        {
            return;
        }
        var target = CurrentTranslationCredentialTarget();
        if (target.Provider == TranslationProviderKind.MyMemory)
        {
            _viewModel.HasSavedTranslationKey = false;
            TranslationKeyStatusText.Text = "MyMemory 免费服务无需 API 密钥。";
            return;
        }

        try
        {
            var hasSavedKey = await _translationCredentials.HasAsync(
                target.Provider,
                target.Endpoint,
                CancellationToken.None);
            if (!string.Equals(
                    CurrentTranslationCredentialTarget().Identity,
                    target.Identity,
                    StringComparison.Ordinal))
            {
                return;
            }
            _viewModel.HasSavedTranslationKey = hasSavedKey;
            TranslationKeyStatusText.Text =
                TranslationApiKeyBox.Password.Length > 0
                    ? "已输入新密钥，点击“应用”后加密保存。"
                    : hasSavedKey
                        ? "已保存（Windows DPAPI 加密）。"
                        : "未保存 API 密钥。";
        }
        catch (Exception exception)
        {
            if (!string.Equals(
                    CurrentTranslationCredentialTarget().Identity,
                    target.Identity,
                    StringComparison.Ordinal))
            {
                return;
            }
            _viewModel.HasSavedTranslationKey = false;
            TranslationKeyStatusText.Text =
                $"无法读取密钥状态：{exception.GetType().Name}";
        }
    }

    private void ApplyTranslationProviderLayout()
    {
        if (TranslationProviderComboBox is null ||
            TranslationEndpointField is null ||
            TranslationApiKeyField is null ||
            TranslationModelField is null ||
            TranslationAzureRegionField is null ||
            TranslationProviderHintText is null)
        {
            return;
        }
        var provider = SelectedTranslationProvider();
        var custom = provider != TranslationProviderKind.MyMemory;
        TranslationEndpointField.Visibility = Visible(custom);
        TranslationApiKeyField.Visibility = Visible(custom);
        TranslationModelField.Visibility = Visible(
            provider == TranslationProviderKind.OpenAiCompatible);
        TranslationAzureRegionField.Visibility = Visible(
            provider == TranslationProviderKind.AzureTranslator);
        TranslationProviderHintText.Text = provider switch
        {
            TranslationProviderKind.MyMemory =>
                "MyMemory 是无需密钥的公共免费服务，受每日与单次请求额度限制。",
            TranslationProviderKind.AzureTranslator =>
                "Azure Translator 需要 API 密钥；区域可留空以使用单区域资源。",
            TranslationProviderKind.DeepL =>
                "DeepL 需要 API 密钥；可填写 Free 或 Pro 兼容接口地址。",
            TranslationProviderKind.LibreTranslate =>
                "LibreTranslate 需要接口地址；自托管服务可按需填写 API 密钥。",
            TranslationProviderKind.OpenAiCompatible =>
                "OpenAI 兼容接口需要 HTTPS Chat Completions 地址、API 密钥与模型名称。",
            _ => string.Empty
        };
    }

    private static Visibility Visible(bool visible) =>
        visible ? Visibility.Visible : Visibility.Collapsed;

    private TranslationProviderKind SelectedTranslationProvider() =>
        TranslationProviderComboBox.SelectedIndex switch
        {
            1 => TranslationProviderKind.AzureTranslator,
            2 => TranslationProviderKind.DeepL,
            3 => TranslationProviderKind.LibreTranslate,
            4 => TranslationProviderKind.OpenAiCompatible,
            _ => TranslationProviderKind.MyMemory
        };

    private TranslationCredentialTarget CurrentTranslationCredentialTarget() =>
        TranslationCredentialTarget.From(
            SelectedTranslationProvider(),
            TranslationEndpointTextBox?.Text ?? "");

    private void EnsureTranslationCredentialIntentTarget()
    {
        if (TranslationApiKeyBox.Password.Length == 0 &&
            !_viewModel.ClearSavedTranslationKey)
        {
            return;
        }
        _translationCredentialIntent.Mark(
            CurrentTranslationCredentialTarget());
    }

    private void ResetTranslationCredentialIntentIfIdentityChanged()
    {
        if (TranslationProviderComboBox is null ||
            TranslationEndpointTextBox is null)
        {
            return;
        }
        var currentTarget = CurrentTranslationCredentialTarget();
        if (_translationTestStatus.ResetForIdentityChange(currentTarget))
        {
            if (TranslationTestStatusText is not null)
                TranslationTestStatusText.Text = _translationTestStatus.Text;
            EnableTranslationTestButton();
        }
        if (_translationCredentialIntent.ResetIfIdentityChanged(
                currentTarget))
        {
            ResetTranslationCredentialIntent();
        }
    }

    private void ResetTranslationCredentialIntent()
    {
        _translationCredentialIntent.Clear();
        TranslationApiKeyBox?.Clear();
        if (_viewModel is not null)
            _viewModel.ClearSavedTranslationKey = false;
    }

    private void CancelTranslationTest()
    {
        _translationTestState.Cancel();
        EnableTranslationTestButton();
    }

    private void EnableTranslationTestButton()
    {
        if (TestTranslationConnectionButton is not null)
            TestTranslationConnectionButton.IsEnabled = true;
    }

    private void OnChooseOrbImageClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var cropWindow = new OrbImageCropWindow(dialog.FileName)
            {
                Owner = this
            };
            if (cropWindow.ShowDialog() != true)
                return;
            OrbImageImporter.Import(
                dialog.FileName,
                _paths.Assets,
                cropWindow.CropArea);
            SaveStatusText.Text = "图片已导入，点击应用使设置生效。";
        }
        catch (Exception exception)
        {
            SaveStatusText.Text = exception.Message;
        }
    }

    private void OnResetOrbImageClick(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(_paths.Assets, "orb.png");
        if (File.Exists(path))
            File.Delete(path);
        SaveStatusText.Text = "已恢复默认悬浮球，点击应用使设置生效。";
    }

    private void OnAddExeClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "应用程序|*.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        AddLauncher(dialog.FileName, LauncherKind.Exe);
    }

    private void OnAddShortcutClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "快捷方式|*.lnk",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        AddLauncher(dialog.FileName, LauncherKind.Shortcut);
    }

    private void OnAddFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog();
        if (dialog.ShowDialog(this) != true)
            return;
        AddLauncher(dialog.FolderName, LauncherKind.Folder);
    }

    private void AddLauncher(string path, LauncherKind kind)
    {
        var name = kind == LauncherKind.Folder
            ? new DirectoryInfo(path).Name
            : Path.GetFileNameWithoutExtension(path);
        _viewModel.Launchers.Add(new LauncherItem(
            Guid.NewGuid(),
            name,
            kind,
            path,
            [],
            kind == LauncherKind.Exe ? Path.GetDirectoryName(path) : null,
            _viewModel.Launchers.Count));
    }

    private void OnLauncherDragOver(object sender, DragEventArgs e)
    {
        var acceptsFiles =
            !_launcherDropGate.IsActive &&
            e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = acceptsFiles
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        LauncherDropHint.Visibility = acceptsFiles
            ? Visibility.Visible
            : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnLauncherDragLeave(object sender, DragEventArgs e)
    {
        LauncherDropHint.Visibility = Visibility.Collapsed;
        e.Handled = true;
    }

    private async void OnLauncherDrop(object sender, DragEventArgs e)
    {
        LauncherDropHint.Visibility = Visibility.Collapsed;
        e.Handled = true;
        if (_launcherDropGate.IsActive ||
            !e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] droppedPaths)
        {
            return;
        }

        var targetViewModel = _viewModel;
        var operation = _launcherDropGate.TryStart(targetViewModel);
        if (operation is null)
            return;
        SaveStatusText.Text = "正在识别拖入的应用…";
        try
        {
            var paths = droppedPaths.ToArray();
            var result = await Task.Run(() =>
                LauncherDropParser.Parse(
                    paths,
                    [],
                    _launcherEntryResolver),
                operation.Cancellation.Token);
            if (!_launcherDropGate.IsCurrent(
                    operation,
                    targetViewModel))
            {
                return;
            }

            result = LauncherDropParser.ReconcileWithCurrent(
                result,
                targetViewModel.Launchers);
            foreach (var item in result.Added)
                targetViewModel.Launchers.Add(item);
            if (result.Added.Count > 0)
                LauncherGrid.SelectedItem = result.Added[^1];
            SaveStatusText.Text = result.Summary;
        }
        catch (OperationCanceledException)
            when (operation.Cancellation.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (_launcherDropGate.IsCurrent(
                    operation,
                    targetViewModel))
            {
                SaveStatusText.Text = "拖放识别失败，请重试。";
            }
        }
        finally
        {
            _launcherDropGate.Complete(operation);
        }
    }

    private void CancelLauncherDrop() => _launcherDropGate.Cancel();

    private void OnRemoveLauncherClick(object sender, RoutedEventArgs e)
    {
        if (LauncherGrid.SelectedItem is LauncherItem item)
            _viewModel.Launchers.Remove(item);
    }

    private void OnLauncherAddMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }
    }

    private void OnLauncherWheelToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: LauncherItem selected, IsChecked: bool showInWheel } ||
            selected.ShowInWheel == showInWheel) return;
        var index = _viewModel.Launchers.IndexOf(selected);
        if (index < 0)
            return;
        _viewModel.Launchers[index] = selected with
        {
            ShowInWheel = showInWheel
        };
        LauncherGrid.SelectedIndex = index;
        SaveStatusText.Text = showInWheel
            ? "已加入轮盘，点击“应用”后生效。"
            : "已移出轮盘，点击“应用”后生效。";
    }

    private void OnAddInputRuleClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "应用程序|*.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
            AddRule(dialog.FileName);
    }

    private void OnAddCurrentAppClick(object sender, RoutedEventArgs e)
    {
        var path = _currentAppPath?.Invoke();
        if (string.IsNullOrWhiteSpace(path))
        {
            SaveStatusText.Text = "无法读取当前前台应用路径。";
            return;
        }
        AddRule(path);
    }

    private void AddRule(string path)
    {
        if (_viewModel.InputRules.Any(rule =>
                string.Equals(rule.ExePath, path, StringComparison.OrdinalIgnoreCase)))
            return;
        _viewModel.InputRules.Add(new AppRule(
            Guid.NewGuid(),
            path,
            InputAction.LockEnglish,
            true));
    }

    private void OnRemoveInputRuleClick(object sender, RoutedEventArgs e)
    {
        if (InputRuleGrid.SelectedItem is AppRule selected)
            _viewModel.InputRules.Remove(selected);
    }

    private void OnAddSiteClick(object sender, RoutedEventArgs e)
    {
        var prompt = new PromptWindow(
            "添加 AI 网页",
            "名称",
            "例如：另一个 AI",
            "HTTPS 地址",
            "https://");
        if (prompt.ShowDialog() != true)
            return;
        if (!Uri.TryCreate(prompt.SecondValue, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            SaveStatusText.Text = "请输入有效的 HTTPS 地址。";
            return;
        }
        if (_viewModel.BrowserSites.Count >= 200)
        {
            SaveStatusText.Text = "最多保存 200 个收藏书签。";
            return;
        }
        _viewModel.BrowserSites.Add(new BrowserSite(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(prompt.FirstValue) ? uri.Host : prompt.FirstValue.Trim(),
            uri,
            _viewModel.BrowserSites.Count));
    }

    private void OnRemoveSiteClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.BrowserSites.Count <= 1)
        {
            SaveStatusText.Text = "至少保留一个 AI 网页。";
            return;
        }
        if (BrowserSitesGrid.SelectedItem is BrowserSite selected)
            _viewModel.BrowserSites.Remove(selected);
    }

    private void OnEditSiteClick(object sender, RoutedEventArgs e)
    {
        if (BrowserSitesGrid.SelectedItem is not BrowserSite selected)
            return;
        var dialog = new PromptWindow(
            "编辑 AI 网页",
            "名称（1–40 字）",
            selected.Name,
            "HTTPS 地址",
            selected.Url.AbsoluteUri);
        if (dialog.ShowDialog() != true)
            return;
        var name = dialog.FirstValue.Trim();
        if (name.Length is < 1 or > 40 ||
            !Uri.TryCreate(dialog.SecondValue, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            SaveStatusText.Text = "网页名称必须为 1–40 字，地址必须使用 HTTPS。";
            return;
        }
        var index = _viewModel.BrowserSites.IndexOf(selected);
        _viewModel.BrowserSites[index] = selected with { Name = name, Url = uri };
    }

    private void OnEditLauncherClick(object sender, RoutedEventArgs e)
    {
        if (LauncherGrid.SelectedItem is not LauncherItem selected)
            return;
        var dialog = new LauncherEditWindow(selected)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
            return;
        var index = _viewModel.Launchers.IndexOf(selected);
        _viewModel.Launchers[index] = selected with
        {
            Name = dialog.ItemName,
            Arguments = dialog.Arguments,
            WorkingDirectory = dialog.WorkingDirectory
        };
    }

    private void OnMoveLauncherUpClick(object sender, RoutedEventArgs e)
    {
        if (LauncherGrid.SelectedItem is not LauncherItem selected)
            return;
        var index = _viewModel.Launchers.IndexOf(selected);
        if (index > 0)
            _viewModel.Launchers.Move(index, index - 1);
    }

    private void OnMoveLauncherDownClick(object sender, RoutedEventArgs e)
    {
        if (LauncherGrid.SelectedItem is not LauncherItem selected)
            return;
        var index = _viewModel.Launchers.IndexOf(selected);
        if (index >= 0 && index < _viewModel.Launchers.Count - 1)
            _viewModel.Launchers.Move(index, index + 1);
    }

    private void OnChooseCaptureDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog();
        if (dialog.ShowDialog(this) == true)
            _viewModel.CaptureSaveDirectory = dialog.FolderName;
    }

    private void OnProjectRepositoryClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ProductInfo.RepositoryUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            SaveStatusText.Text = $"无法打开项目主页：{exception.Message}";
        }
    }

    private void OnExportSettingsClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "月语悬浮球设置|*.json",
            FileName = "YueYuOrb-settings.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            File.WriteAllText(
                dialog.FileName,
                JsonSerializer.Serialize(UserDataPolicy.Exportable(_settings.Current), SettingsJsonOptions));
            SaveStatusText.Text = $"设置已导出：{dialog.FileName}";
        }
        catch (Exception exception)
        {
            SaveStatusText.Text = $"导出失败：{exception.Message}";
        }
    }

    private async void OnImportSettingsClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "月语悬浮球设置|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var json = File.ReadAllText(dialog.FileName);
            var imported = SettingsMigrator.Deserialize(
                json,
                SettingsJsonOptions);
            var preview = MessageBox.Show(
                this,
                $"将导入 {imported.Launchers.Count} 个快捷项、{imported.BrowserSites.Count} 个网页和 {imported.InputLock.Rules.Count} 条输入规则。导入不会运行任何目标。继续吗？",
                "导入月语悬浮球设置",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (preview != MessageBoxResult.Yes)
                return;
            var result = await _preferenceWorkflow.ImportAsync(
                UserDataPolicy.MergeOrdinary(imported, _settings.Current),
                CancellationToken.None);
            if (!result.Success)
            {
                SaveStatusText.Text = result.Message ?? "导入失败。";
                return;
            }
            await RefreshTranslationKeyStatusAsync();
            SaveStatusText.Text = result.Message ?? "设置已导入并保存。";
        }
        catch (Exception exception)
        {
            SaveStatusText.Text = $"导入被拒绝：{exception.Message}";
        }
    }

    private async void OnResetPreferencesClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(
                this,
                "恢复默认偏好会重置悬浮球、规则、快捷项、网页与截图设置；不会删除笔记或已保存截图。继续吗？",
                "恢复默认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        var defaults = AppSettings.CreateDefault(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        var result = await _preferenceWorkflow.ResetAsync(
            UserDataPolicy.MergeOrdinary(defaults, _settings.Current),
            CancellationToken.None);
        if (!result.Success)
        {
            SaveStatusText.Text = result.Message ?? "恢复失败。";
            return;
        }
        await RefreshTranslationKeyStatusAsync();
        SaveStatusText.Text = result.Message ?? "已恢复默认偏好。";
    }

    private static T? FindVisualChild<T>(DependencyObject parent, string name)
        where T : FrameworkElement
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            if (child is T element && element.Name == name)
                return element;
            var nested = FindVisualChild<T>(child, name);
            if (nested is not null)
                return nested;
        }
        return null;
    }
}

internal sealed class LauncherEditWindow : Window
{
    private readonly System.Windows.Controls.TextBox _name;
    private readonly System.Windows.Controls.TextBox _arguments;
    private readonly System.Windows.Controls.TextBox _workingDirectory;

    public LauncherEditWindow(LauncherItem item)
    {
        Title = "编辑快捷应用";
        Width = 520;
        Height = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        _name = new System.Windows.Controls.TextBox { Text = item.Name };
        _arguments = new System.Windows.Controls.TextBox
        {
            Text = string.Join(Environment.NewLine, item.Arguments),
            AcceptsReturn = true,
            Height = 100,
            VerticalScrollBarVisibility =
                System.Windows.Controls.ScrollBarVisibility.Auto,
            IsEnabled = item.Kind == LauncherKind.Exe
        };
        _workingDirectory = new System.Windows.Controls.TextBox
        {
            Text = item.WorkingDirectory ?? "",
            IsEnabled = item.Kind == LauncherKind.Exe
        };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "名称" });
        panel.Children.Add(_name);
        panel.Children.Add(new TextBlock
        {
            Text = "参数（每行一个，适用于 exe）",
            Margin = new Thickness(0, 10, 0, 0)
        });
        panel.Children.Add(_arguments);
        panel.Children.Add(new TextBlock
        {
            Text = "工作目录（适用于 exe）",
            Margin = new Thickness(0, 10, 0, 0)
        });
        panel.Children.Add(_workingDirectory);
        var buttons = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var cancel = new Button
        {
            Content = "取消",
            Width = 76,
            Margin = new Thickness(0, 0, 8, 0)
        };
        cancel.Click += (_, _) => DialogResult = false;
        var ok = new Button
        {
            Content = "确定",
            Width = 76,
            IsDefault = true
        };
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_name.Text) || _name.Text.Length > 80)
            {
                MessageBox.Show(this, "名称必须为 1–80 字。", "快捷应用");
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        Content = panel;
        GlassWindowFrame.WrapStandardWindow(this);
        Loaded += (_, _) => _name.Focus();
    }

    public string ItemName => _name.Text.Trim();
    public IReadOnlyList<string> Arguments => _arguments.Text
        .Split(
            ['\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    public string? WorkingDirectory =>
        string.IsNullOrWhiteSpace(_workingDirectory.Text)
            ? null
            : _workingDirectory.Text.Trim();
}
