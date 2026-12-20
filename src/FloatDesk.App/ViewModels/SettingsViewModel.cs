using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FloatDesk.App.Launcher;
using FloatDesk.Core.Models;
using FloatDesk.Core.Translation;

namespace FloatDesk.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    public static IReadOnlyList<TranslationProviderKind> TranslationProviders { get; } =
        Enum.GetValues<TranslationProviderKind>();

    public static IReadOnlyList<string> TranslationSourceLanguages { get; } =
    [
        TranslationLanguages.Auto,
        TranslationLanguages.SimplifiedChinese,
        TranslationLanguages.TraditionalChinese,
        TranslationLanguages.English,
        TranslationLanguages.Japanese,
        TranslationLanguages.Korean,
        TranslationLanguages.French,
        TranslationLanguages.German,
        TranslationLanguages.Spanish,
        TranslationLanguages.Russian,
        TranslationLanguages.Arabic,
        TranslationLanguages.Portuguese,
        TranslationLanguages.Italian
    ];

    public static IReadOnlyList<string> TranslationTargetLanguages { get; } =
        TranslationSourceLanguages.Skip(1).ToArray();

    public static IReadOnlyList<SubtitleAttachmentMode> SubtitleAttachmentModes { get; } =
        Enum.GetValues<SubtitleAttachmentMode>();

    private AppSettings _baseline = AppSettings.CreateDefault();

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _runAsAdministrator;
    [ObservableProperty] private bool _showSystemNotifications = true;
    [ObservableProperty] private int _wheelExpandDurationMs = 400;
    [ObservableProperty] private int _wheelVisibleRows = 7;
    [ObservableProperty] private int _wheelUnfoldStyleIndex;
    [ObservableProperty] private int _wheelRowStyleIndex;
    [ObservableProperty] private int _wheelIconStyleIndex;
    [ObservableProperty] private bool _wheelShowLabels = true;
    [ObservableProperty] private int _wheelLabelSizePercent = 100;
    [ObservableProperty] private int _wheelOrbGap = 22;
    [ObservableProperty] private string _wheelLabelColorLight = "#FFFFFF";
    [ObservableProperty] private string _wheelLabelColorDark = "#2A3541";
    [ObservableProperty] private double _wheelLabelOpacityLight = 72;
    [ObservableProperty] private double _wheelLabelOpacityDark = 70;
    [ObservableProperty] private string _wheelLabelTextColorLight = "#18345B";
    [ObservableProperty] private string _wheelLabelTextColorDark = "#F4F8FF";
    [ObservableProperty] private int _themeIndex;
    [ObservableProperty] private int _uiStyleIndex;
    [ObservableProperty] private int _orbSizeDip;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClassicOrbMode))]
    private int _orbDisplayModeIndex;

    public bool IsClassicOrbMode => OrbDisplayModeIndex == (int)OrbDisplayMode.Classic;
    [ObservableProperty] private int _orbAppearanceStyleIndex;
    [ObservableProperty] private double _orbOpacityPercent;
    [ObservableProperty] private bool _showClock;
    [ObservableProperty] private string _clockColor = "#FFFFFF";
    [ObservableProperty] private bool _showSeconds;
    [ObservableProperty] private bool _clock24Hour;
    [ObservableProperty] private bool _snapToEdge;
    [ObservableProperty] private bool _autoCollapseAtEdge;
    [ObservableProperty] private bool _positionLocked;
    [ObservableProperty] private int _imageShapeIndex;
    [ObservableProperty] private bool _showRegionCaptureInWheel = true;
    [ObservableProperty] private bool _showWindowCaptureInWheel = true;
    [ObservableProperty] private bool _showMonitorCaptureInWheel = true;
    [ObservableProperty] private bool _showAiBrowserInWheel = true;
    [ObservableProperty] private bool _showNotesInWheel = true;
    [ObservableProperty] private bool _showInputLockInWheel = true;
    [ObservableProperty] private bool _showSettingsInWheel = true;
    [ObservableProperty] private bool _showTranslateSelectionInWheel = true;
    [ObservableProperty] private bool _showTranslateRegionInWheel = true;
    [ObservableProperty] private bool _showTranslateSubtitlesInWheel = true;
    [ObservableProperty] private bool _showExtractRegionTextInWheel = true;
    [ObservableProperty] private bool _showDesktopSessionsInWheel;
    [ObservableProperty] private bool _showRunDesktopTaskInWheel;
    [ObservableProperty] private bool _showLauncherDock = true;
    [ObservableProperty] private bool _orbMenuQuickPanel = true;
    [ObservableProperty] private bool _orbMenuShowSettings = true;
    [ObservableProperty] private bool _orbMenuAiBrowser = true;
    [ObservableProperty] private bool _orbMenuNotes = true;
    [ObservableProperty] private bool _orbMenuCapture = true;
    [ObservableProperty] private bool _orbMenuToggleVisibility = true;
    [ObservableProperty] private bool _orbMenuExit = true;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private int _fullscreenPolicyIndex;
    [ObservableProperty] private bool _autoInputEnabled;
    [ObservableProperty] private string _targetKlid = "00000409";
    [ObservableProperty] private bool _browserReleaseOnClose;
    [ObservableProperty] private int _browserZoomPercent;
    [ObservableProperty] private bool _browserTopmost;
    [ObservableProperty] private int _browserThemeIndex;
    [ObservableProperty] private int _captureDelayIndex;
    [ObservableProperty] private int _captureFormatIndex;
    [ObservableProperty] private bool _captureAutoSave;
    [ObservableProperty] private string _captureSaveDirectory = "";
    [ObservableProperty] private bool _captureOpenEditor;
    [ObservableProperty] private string _annotationColor = "#FF3B30";
    [ObservableProperty] private int _strokeWidthPx;
    [ObservableProperty] private int _fontSizePx;
    [ObservableProperty] private string _panelHotkey = "Ctrl+Alt+Space";
    [ObservableProperty] private string _regionCaptureHotkey = "Ctrl+Alt+A";
    [ObservableProperty] private string _pauseHotkey = "Ctrl+Alt+F12";
    [ObservableProperty] private string _translationSelectionHotkey = "Ctrl+Alt+T";
    [ObservableProperty] private string _translationRegionHotkey = "Ctrl+Alt+O";
    [ObservableProperty] private string _subtitlesHotkey = "Ctrl+Alt+L";
    [ObservableProperty] private string _extractRegionTextHotkey = "Ctrl+Alt+E";
    [ObservableProperty] private int _translationProviderIndex;
    [ObservableProperty] private int _translationSourceLanguageIndex;
    [ObservableProperty] private int _translationTargetLanguageIndex;
    [ObservableProperty] private string _translationEndpoint = "";
    [ObservableProperty] private string _translationModel = "";
    [ObservableProperty] private string _translationAzureRegion = "";
    [ObservableProperty] private int _translationOcrLanguageIndex = -1;
    [ObservableProperty] private int _subtitleAttachmentIndex;
    [ObservableProperty] private int _subtitleRefreshIntervalMs;
    [ObservableProperty] private double _subtitleOverlayOpacityPercent;
    [ObservableProperty] private double _subtitleFontSizeDip;
    [ObservableProperty] private bool _hasSavedTranslationKey;
    [ObservableProperty] private bool _clearSavedTranslationKey;

    public ObservableCollection<LauncherItem> Launchers { get; } = [];
    public ObservableCollection<AppRule> InputRules { get; } = [];
    public ObservableCollection<BrowserSite> BrowserSites { get; } = [];
    public ObservableCollection<OcrLanguageOption> OcrLanguages { get; } = [];
    public ILauncherIconProvider? LauncherIconProvider { get; set; }
    public IReadOnlyList<InputAction> InputActions { get; } =
        [InputAction.LockEnglish, InputAction.Exclude];

    public static SettingsViewModel From(
        AppSettings settings,
        bool hasSavedTranslationKey = false,
        IReadOnlyList<OcrLanguageOption>? ocrLanguages = null)
    {
        var wheelActions = settings.WheelActions.ToHashSet();
        var translation = settings.Translation;
        var ocrOptions = ocrLanguages ?? [];
        var vm = new SettingsViewModel
        {
            StartWithWindows = settings.General.StartWithWindows,
            RunAsAdministrator = settings.General.RunAsAdministrator,
            ShowSystemNotifications = settings.General.ShowSystemNotifications,
            WheelExpandDurationMs = Math.Clamp(settings.General.WheelExpandDurationMs, 200, 800),
            WheelVisibleRows = Math.Clamp(
                settings.Wheel.VisibleRows,
                WheelSettings.MinimumVisibleRows,
                WheelSettings.MaximumVisibleRows),
            WheelUnfoldStyleIndex = (int)settings.Wheel.UnfoldStyle,
            WheelRowStyleIndex = (int)settings.Wheel.RowStyle,
            WheelIconStyleIndex = (int)settings.Wheel.IconStyle,
            WheelShowLabels = settings.Wheel.ShowLabels,
            WheelLabelSizePercent = Math.Clamp(
                settings.Wheel.LabelSizePercent,
                WheelSettings.MinimumLabelSizePercent,
                WheelSettings.MaximumLabelSizePercent),
            WheelOrbGap = Math.Clamp(
                settings.Wheel.OrbGap,
                WheelSettings.MinimumOrbGap,
                WheelSettings.MaximumOrbGap),
            WheelLabelColorLight = settings.Wheel.LabelColorLight,
            WheelLabelColorDark = settings.Wheel.LabelColorDark,
            WheelLabelOpacityLight = settings.Wheel.LabelOpacityLight,
            WheelLabelOpacityDark = settings.Wheel.LabelOpacityDark,
            WheelLabelTextColorLight = settings.Wheel.LabelTextColorLight,
            WheelLabelTextColorDark = settings.Wheel.LabelTextColorDark,
            ThemeIndex = (int)settings.General.Theme,
            UiStyleIndex = (int)settings.General.UiStyle,
            OrbSizeDip = settings.Orb.SizeDip,
            OrbDisplayModeIndex = (int)settings.Orb.DisplayMode,
            OrbAppearanceStyleIndex = (int)settings.Orb.AppearanceStyle,
            OrbOpacityPercent = Math.Round(settings.Orb.Opacity * 100),
            ShowClock = settings.Orb.ShowClock,
            ClockColor = settings.Orb.ClockColor,
            ShowSeconds = settings.Orb.ShowSeconds,
            Clock24Hour = settings.Orb.Clock24Hour,
            SnapToEdge = settings.Orb.SnapToEdge,
            AutoCollapseAtEdge = settings.Orb.AutoCollapseAtEdge,
            PositionLocked = settings.Orb.PositionLocked,
            ImageShapeIndex = (int)settings.Orb.ImageShape,
            ShowRegionCaptureInWheel =
                wheelActions.Contains(WheelActionKind.RegionCapture),
            ShowWindowCaptureInWheel =
                wheelActions.Contains(WheelActionKind.WindowCapture),
            ShowMonitorCaptureInWheel =
                wheelActions.Contains(WheelActionKind.MonitorCapture),
            ShowAiBrowserInWheel =
                wheelActions.Contains(WheelActionKind.AiBrowser),
            ShowNotesInWheel =
                wheelActions.Contains(WheelActionKind.Notes),
            ShowInputLockInWheel =
                wheelActions.Contains(WheelActionKind.InputLock),
            ShowSettingsInWheel =
                wheelActions.Contains(WheelActionKind.Settings),
            ShowTranslateSelectionInWheel =
                wheelActions.Contains(WheelActionKind.TranslateSelection),
            ShowTranslateRegionInWheel =
                wheelActions.Contains(WheelActionKind.TranslateRegion),
            ShowTranslateSubtitlesInWheel =
                wheelActions.Contains(WheelActionKind.TranslateSubtitles),
            ShowExtractRegionTextInWheel =
                wheelActions.Contains(WheelActionKind.ExtractRegionText),
            ShowDesktopSessionsInWheel =
                wheelActions.Contains(WheelActionKind.DesktopSessions),
            ShowRunDesktopTaskInWheel =
                wheelActions.Contains(WheelActionKind.RunDesktopTask),
            ShowLauncherDock = settings.ShowLauncherDock,
            OrbMenuQuickPanel = settings.OrbMenu.ShowQuickPanel,
            OrbMenuShowSettings = settings.OrbMenu.ShowSettings,
            OrbMenuAiBrowser = settings.OrbMenu.ShowAiBrowser,
            OrbMenuNotes = settings.OrbMenu.ShowNotes,
            OrbMenuCapture = settings.OrbMenu.ShowCapture,
            OrbMenuToggleVisibility = settings.OrbMenu.ShowToggleVisibility,
            OrbMenuExit = settings.OrbMenu.ShowExit,
            AlwaysOnTop = settings.Overlay.AlwaysOnTop,
            FullscreenPolicyIndex = (int)settings.Overlay.FullscreenPolicy,
            AutoInputEnabled = settings.InputLock.AutoEnabled,
            TargetKlid = settings.InputLock.TargetKlid,
            BrowserReleaseOnClose = settings.BrowserReleaseOnClose,
            BrowserZoomPercent = settings.BrowserZoomPercent,
            BrowserTopmost = settings.BrowserTopmost,
            BrowserThemeIndex = (int)settings.BrowserTheme,
            CaptureDelayIndex = settings.Capture.DelaySeconds switch { 3 => 1, 5 => 2, _ => 0 },
            CaptureFormatIndex = settings.Capture.Format == ImageFormat.Jpeg ? 1 : 0,
            CaptureAutoSave = settings.Capture.AutoSave,
            CaptureSaveDirectory = settings.Capture.SaveDirectory ?? "",
            CaptureOpenEditor = settings.Capture.OpenEditor,
            AnnotationColor = settings.Capture.AnnotationColor,
            StrokeWidthPx = settings.Capture.StrokeWidthPx,
            FontSizePx = settings.Capture.FontSizePx,
            TranslationProviderIndex = IndexOf(
                TranslationProviders,
                translation.Provider),
            TranslationSourceLanguageIndex = IndexOf(
                TranslationSourceLanguages,
                translation.SourceLanguage),
            TranslationTargetLanguageIndex = IndexOf(
                TranslationTargetLanguages,
                translation.TargetLanguage),
            TranslationEndpoint = translation.Endpoint,
            TranslationModel = translation.Model,
            TranslationAzureRegion = translation.AzureRegion,
            TranslationOcrLanguageIndex = IndexOfOcrLanguage(
                ocrOptions,
                translation.OcrLanguage),
            SubtitleAttachmentIndex = IndexOf(
                SubtitleAttachmentModes,
                translation.SubtitleAttachment),
            SubtitleRefreshIntervalMs = translation.SubtitleRefreshIntervalMs,
            SubtitleOverlayOpacityPercent = translation.SubtitleOverlayOpacity * 100,
            SubtitleFontSizeDip = translation.SubtitleFontSizeDip,
            HasSavedTranslationKey = hasSavedTranslationKey
        };
        foreach (var item in settings.Launchers.OrderBy(item => item.Order))
            vm.Launchers.Add(item);
        foreach (var rule in settings.InputLock.Rules)
            vm.InputRules.Add(rule);
        foreach (var site in settings.BrowserSites.OrderBy(site => site.Order))
            vm.BrowserSites.Add(site);
        foreach (var option in ocrOptions)
            vm.OcrLanguages.Add(option);
        vm.PanelHotkey = FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.Panel));
        vm.RegionCaptureHotkey = FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.RegionCapture));
        vm.PauseHotkey = FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.PauseInput));
        vm.TranslationSelectionHotkey =
            FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.TranslateSelection));
        vm.TranslationRegionHotkey =
            FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.TranslateRegion));
        vm.SubtitlesHotkey =
            FormatHotkey(settings.Hotkeys.GetValueOrDefault(HotkeyAction.ToggleSubtitles));
        vm.ExtractRegionTextHotkey = FormatHotkey(settings.Hotkeys.GetValueOrDefault(
            HotkeyAction.ExtractRegionText,
            AppSettings.CreateDefault().Hotkeys[HotkeyAction.ExtractRegionText]));
        vm._baseline = settings;
        vm.LoadAudio(settings);
        vm.LoadNetwork(settings.SteamNetwork);
        vm.LoadFloatingBrowser(settings);
        vm.LoadAssistant(settings);
        vm.LoadBrightness(settings);
        vm.LoadResourceUsage(settings.ResourceUsage);
        vm.LoadDesktopSessions(settings.DesktopSessions);
        return vm;
    }

    public AppSettings BuildCandidate(AppSettings latest)
    {
        var general = latest.General;
        if (StartWithWindows != _baseline.General.StartWithWindows)
            general = general with { StartWithWindows = StartWithWindows };
        if (RunAsAdministrator != _baseline.General.RunAsAdministrator)
            general = general with { RunAsAdministrator = RunAsAdministrator };
        if (ShowSystemNotifications != _baseline.General.ShowSystemNotifications)
            general = general with { ShowSystemNotifications = ShowSystemNotifications };
        if (WheelExpandDurationMs != _baseline.General.WheelExpandDurationMs)
            general = general with { WheelExpandDurationMs = Math.Clamp(WheelExpandDurationMs, 200, 800) };
        if ((AppTheme)ThemeIndex != _baseline.General.Theme)
            general = general with { Theme = (AppTheme)ThemeIndex };
        if (Enum.IsDefined((UiVisualStyle)UiStyleIndex) && (UiVisualStyle)UiStyleIndex != _baseline.General.UiStyle)
            general = general with { UiStyle = (UiVisualStyle)UiStyleIndex };

        var orb = latest.Orb;
        if (OrbSizeDip != _baseline.Orb.SizeDip)
            orb = orb with { SizeDip = OrbSizeDip };
        if ((OrbDisplayMode)OrbDisplayModeIndex != _baseline.Orb.DisplayMode)
            orb = orb with { DisplayMode = (OrbDisplayMode)OrbDisplayModeIndex };
        var appearanceStyle = Enum.IsDefined((OrbAppearanceStyle)OrbAppearanceStyleIndex)
            ? (OrbAppearanceStyle)OrbAppearanceStyleIndex
            : _baseline.Orb.AppearanceStyle;
        if (appearanceStyle != _baseline.Orb.AppearanceStyle)
            orb = orb with { AppearanceStyle = appearanceStyle };
        if (Math.Abs(OrbOpacityPercent / 100.0 - _baseline.Orb.Opacity) > 0.0001)
            orb = orb with { Opacity = OrbOpacityPercent / 100.0 };
        if (ShowClock != _baseline.Orb.ShowClock)
            orb = orb with { ShowClock = ShowClock };
        if (ClockColor != _baseline.Orb.ClockColor)
            orb = orb with { ClockColor = ClockColor };
        if (ShowSeconds != _baseline.Orb.ShowSeconds)
            orb = orb with { ShowSeconds = ShowSeconds };
        if (Clock24Hour != _baseline.Orb.Clock24Hour)
            orb = orb with { Clock24Hour = Clock24Hour };
        if (SnapToEdge != _baseline.Orb.SnapToEdge)
            orb = orb with { SnapToEdge = SnapToEdge };
        if (AutoCollapseAtEdge != _baseline.Orb.AutoCollapseAtEdge)
            orb = orb with { AutoCollapseAtEdge = AutoCollapseAtEdge };
        if (PositionLocked != _baseline.Orb.PositionLocked)
            orb = orb with { PositionLocked = PositionLocked };
        if ((OrbImageShape)ImageShapeIndex != _baseline.Orb.ImageShape)
            orb = orb with { ImageShape = (OrbImageShape)ImageShapeIndex };

        var overlay = latest.Overlay;
        if (AlwaysOnTop != _baseline.Overlay.AlwaysOnTop)
            overlay = overlay with { AlwaysOnTop = AlwaysOnTop };
        if ((FullscreenPolicy)FullscreenPolicyIndex != _baseline.Overlay.FullscreenPolicy)
            overlay = overlay with { FullscreenPolicy = (FullscreenPolicy)FullscreenPolicyIndex };

        var inputLock = latest.InputLock;
        if (AutoInputEnabled != _baseline.InputLock.AutoEnabled)
            inputLock = inputLock with { AutoEnabled = AutoInputEnabled };
        var targetKlid = TargetKlid.Trim().ToUpperInvariant();
        if (!string.Equals(targetKlid, _baseline.InputLock.TargetKlid, StringComparison.Ordinal))
            inputLock = inputLock with { TargetKlid = targetKlid };
        var inputRules = InputRules.ToArray();
        if (!inputRules.SequenceEqual(_baseline.InputLock.Rules))
            inputLock = inputLock with { Rules = inputRules };

        var translation = MergeTranslation(latest.Translation);

        var launchers = Launchers
            .Select((item, index) => item with { Order = index })
            .ToArray();
        if (LaunchersEqual(
                launchers,
                _baseline.Launchers))
        {
            launchers = latest.Launchers.ToArray();
        }

        var wheelActions = BuildWheelActions();
        var effectiveWheelActions = wheelActions
            .ToHashSet()
            .SetEquals(_baseline.WheelActions)
            ? latest.WheelActions
            : wheelActions;
        var showLauncherDock = ShowLauncherDock != _baseline.ShowLauncherDock
            ? ShowLauncherDock
            : latest.ShowLauncherDock;
        var orbMenu = MergeOrbMenu(latest.OrbMenu);

        var browserSites = BrowserSites
            .Select((site, index) => site with { Order = index })
            .ToArray();
        if (BrowserSitesEqual(browserSites, _baseline.BrowserSites))
            browserSites = latest.BrowserSites.ToArray();

        var selectedBrowserSiteId = latest.SelectedBrowserSiteId;
        if (selectedBrowserSiteId is null ||
            !browserSites.Any(site => site.Id == selectedBrowserSiteId))
        {
            selectedBrowserSiteId = browserSites.FirstOrDefault()?.Id;
        }

        var browserReleaseOnClose = BrowserReleaseOnClose != _baseline.BrowserReleaseOnClose
            ? BrowserReleaseOnClose
            : latest.BrowserReleaseOnClose;
        var browserZoomPercent = BrowserZoomPercent != _baseline.BrowserZoomPercent
            ? BrowserZoomPercent
            : latest.BrowserZoomPercent;
        var browserTopmost = BrowserTopmost != _baseline.BrowserTopmost
            ? BrowserTopmost
            : latest.BrowserTopmost;
        var browserTheme = (BrowserThemeMode)BrowserThemeIndex != _baseline.BrowserTheme
            ? (BrowserThemeMode)BrowserThemeIndex
            : latest.BrowserTheme;

        var capture = latest.Capture;
        var captureDelay = CaptureDelayIndex switch { 1 => 3, 2 => 5, _ => 0 };
        if (captureDelay != _baseline.Capture.DelaySeconds)
            capture = capture with { DelaySeconds = captureDelay };
        var captureFormat = CaptureFormatIndex == 1 ? ImageFormat.Jpeg : ImageFormat.Png;
        if (captureFormat != _baseline.Capture.Format)
            capture = capture with { Format = captureFormat };
        if (CaptureAutoSave != _baseline.Capture.AutoSave)
            capture = capture with { AutoSave = CaptureAutoSave };
        var captureDirectory = string.IsNullOrWhiteSpace(CaptureSaveDirectory)
            ? null
            : CaptureSaveDirectory;
        if (!string.Equals(captureDirectory, _baseline.Capture.SaveDirectory, StringComparison.Ordinal))
            capture = capture with { SaveDirectory = captureDirectory };
        if (CaptureOpenEditor != _baseline.Capture.OpenEditor)
            capture = capture with { OpenEditor = CaptureOpenEditor };
        if (!string.Equals(AnnotationColor, _baseline.Capture.AnnotationColor, StringComparison.Ordinal))
            capture = capture with { AnnotationColor = AnnotationColor };
        if (StrokeWidthPx != _baseline.Capture.StrokeWidthPx)
            capture = capture with { StrokeWidthPx = StrokeWidthPx };
        if (FontSizePx != _baseline.Capture.FontSizePx)
            capture = capture with { FontSizePx = FontSizePx };

        var wheel = MergeWheel(latest.Wheel);

        var hotkeys = new Dictionary<HotkeyAction, HotkeyChord>(latest.Hotkeys);
        MergeHotkey(HotkeyAction.Panel, PanelHotkey);
        MergeHotkey(HotkeyAction.RegionCapture, RegionCaptureHotkey);
        MergeHotkey(HotkeyAction.PauseInput, PauseHotkey);
        MergeHotkey(HotkeyAction.TranslateSelection, TranslationSelectionHotkey);
        MergeHotkey(HotkeyAction.TranslateRegion, TranslationRegionHotkey);
        MergeHotkey(HotkeyAction.ToggleSubtitles, SubtitlesHotkey);
        MergeHotkey(HotkeyAction.ExtractRegionText, ExtractRegionTextHotkey);
        MergeBrightnessKeys(hotkeys);
        MergeHotkey(HotkeyAction.ToggleBrowserInteraction, BrowserInteractionHotkey);
        MergeHotkey(HotkeyAction.Assistant, AssistantHotkey);

        return latest with
        {
            General = general,
            Orb = orb,
            Overlay = overlay,
            InputLock = inputLock,
            Translation = translation,
            Launchers = launchers,
            BrowserSites = browserSites,
            SelectedBrowserSiteId = selectedBrowserSiteId,
            BrowserReleaseOnClose = browserReleaseOnClose,
            BrowserZoomPercent = browserZoomPercent,
            BrowserTopmost = browserTopmost,
            BrowserTheme = browserTheme,
            FloatingBrowser = MergeFloatingBrowser(latest.FloatingBrowser),
            Assistant = MergeAssistant(latest.Assistant),
            CustomBackground = MergeCustomBackground(latest.CustomBackground),
            Capture = capture,
            Hotkeys = hotkeys,
            Brightness = MergeBrightness(latest.Brightness),
            SteamNetwork = BuildNetwork(latest.SteamNetwork),
            ResourceUsage = BuildResourceUsage(latest.ResourceUsage),
            Windows = latest.Windows,
            WheelActions = effectiveWheelActions,
            Wheel = wheel,
            ShowLauncherDock = showLauncherDock,
            OrbMenu = orbMenu,
            AudioGroups = MergeAudioGroups(latest.AudioGroups),
            ShowAudioInWheel = ShowAudioInWheel != _baseline.ShowAudioInWheel
                ? ShowAudioInWheel : latest.ShowAudioInWheel,
            DesktopSessions = MergeDesktopSessions(
                latest.DesktopSessions)
        };

        void MergeHotkey(HotkeyAction action, string value)
        {
            var baseline = _baseline.Hotkeys.GetValueOrDefault(action);
            var edited = ParseHotkey(value, baseline);
            if (edited != baseline)
                hotkeys[action] = edited;
        }
    }

    /// <summary>
    /// Only fields the user actually touched override the on-disk settings, so a value another page
    /// changed while this window was open is not rolled back by an untouched slider here.
    /// </summary>
    private WheelSettings MergeWheel(WheelSettings latest)
    {
        var baseline = _baseline.Wheel;
        var wheel = latest;
        var rows = Math.Clamp(
            WheelVisibleRows,
            WheelSettings.MinimumVisibleRows,
            WheelSettings.MaximumVisibleRows);
        if (rows != baseline.VisibleRows)
            wheel = wheel with { VisibleRows = rows };
        var style = Enum.IsDefined((WheelUnfoldStyle)WheelUnfoldStyleIndex)
            ? (WheelUnfoldStyle)WheelUnfoldStyleIndex
            : baseline.UnfoldStyle;
        if (style != baseline.UnfoldStyle)
            wheel = wheel with { UnfoldStyle = style };
        var rowStyle = Enum.IsDefined((WheelRowStyle)WheelRowStyleIndex)
            ? (WheelRowStyle)WheelRowStyleIndex
            : baseline.RowStyle;
        if (rowStyle != baseline.RowStyle)
            wheel = wheel with { RowStyle = rowStyle };
        var iconStyle = Enum.IsDefined((WheelIconStyle)WheelIconStyleIndex)
            ? (WheelIconStyle)WheelIconStyleIndex
            : baseline.IconStyle;
        if (iconStyle != baseline.IconStyle)
            wheel = wheel with { IconStyle = iconStyle };
        if (WheelShowLabels != baseline.ShowLabels)
            wheel = wheel with { ShowLabels = WheelShowLabels };
        var size = Math.Clamp(
            WheelLabelSizePercent,
            WheelSettings.MinimumLabelSizePercent,
            WheelSettings.MaximumLabelSizePercent);
        if (size != baseline.LabelSizePercent)
            wheel = wheel with { LabelSizePercent = size };
        var gap = Math.Clamp(
            WheelOrbGap,
            WheelSettings.MinimumOrbGap,
            WheelSettings.MaximumOrbGap);
        if (gap != baseline.OrbGap)
            wheel = wheel with { OrbGap = gap };
        if (!string.Equals(WheelLabelColorLight, baseline.LabelColorLight, StringComparison.Ordinal))
            wheel = wheel with { LabelColorLight = WheelLabelColorLight };
        if (!string.Equals(WheelLabelColorDark, baseline.LabelColorDark, StringComparison.Ordinal))
            wheel = wheel with { LabelColorDark = WheelLabelColorDark };
        var opacityLight = Math.Clamp(WheelLabelOpacityLight, 0, 100);
        if (Math.Abs(opacityLight - baseline.LabelOpacityLight) > 0.5)
            wheel = wheel with { LabelOpacityLight = (int)Math.Round(opacityLight) };
        var opacityDark = Math.Clamp(WheelLabelOpacityDark, 0, 100);
        if (Math.Abs(opacityDark - baseline.LabelOpacityDark) > 0.5)
            wheel = wheel with { LabelOpacityDark = (int)Math.Round(opacityDark) };
        if (!string.Equals(WheelLabelTextColorLight, baseline.LabelTextColorLight, StringComparison.Ordinal))
            wheel = wheel with { LabelTextColorLight = WheelLabelTextColorLight };
        if (!string.Equals(WheelLabelTextColorDark, baseline.LabelTextColorDark, StringComparison.Ordinal))
            wheel = wheel with { LabelTextColorDark = WheelLabelTextColorDark };
        return wheel;
    }

    private TranslationSettings MergeTranslation(TranslationSettings latest)
    {
        var baseline = _baseline.Translation;
        var translation = latest;
        var provider = Enum.IsDefined(
            (TranslationProviderKind)TranslationProviderIndex)
            ? (TranslationProviderKind)TranslationProviderIndex
            : baseline.Provider;
        if (provider != baseline.Provider)
            translation = translation with { Provider = provider };

        var source = LanguageAt(
            TranslationSourceLanguages,
            TranslationSourceLanguageIndex,
            baseline.SourceLanguage);
        if (!string.Equals(
                source,
                baseline.SourceLanguage,
                StringComparison.OrdinalIgnoreCase))
        {
            translation = translation with { SourceLanguage = source };
        }

        var target = LanguageAt(
            TranslationTargetLanguages,
            TranslationTargetLanguageIndex,
            baseline.TargetLanguage);
        if (!string.Equals(
                target,
                baseline.TargetLanguage,
                StringComparison.OrdinalIgnoreCase))
        {
            translation = translation with { TargetLanguage = target };
        }

        var endpoint = TranslationEndpoint ?? "";
        if (!string.Equals(
                endpoint,
                baseline.Endpoint,
                StringComparison.Ordinal))
        {
            translation = translation with { Endpoint = endpoint };
        }

        var model = TranslationModel ?? "";
        if (!string.Equals(model, baseline.Model, StringComparison.Ordinal))
            translation = translation with { Model = model };

        var azureRegion = TranslationAzureRegion ?? "";
        if (!string.Equals(
                azureRegion,
                baseline.AzureRegion,
                StringComparison.Ordinal))
        {
            translation = translation with { AzureRegion = azureRegion };
        }

        if (TryGetSelectedOcrLanguage(out var ocrLanguage) &&
            !string.Equals(
                ocrLanguage,
                BaselineOcrLanguage(),
                StringComparison.OrdinalIgnoreCase))
        {
            translation = translation with { OcrLanguage = ocrLanguage };
        }

        if (SubtitleRefreshIntervalMs != baseline.SubtitleRefreshIntervalMs)
        {
            translation = translation with
            {
                SubtitleRefreshIntervalMs = SubtitleRefreshIntervalMs
            };
        }
        var subtitleAttachment =
            SubtitleAttachmentIndex >= 0 &&
            SubtitleAttachmentIndex < SubtitleAttachmentModes.Count
                ? SubtitleAttachmentModes[SubtitleAttachmentIndex]
                : baseline.SubtitleAttachment;
        if (subtitleAttachment != baseline.SubtitleAttachment)
            translation = translation with { SubtitleAttachment = subtitleAttachment };
        if (Math.Abs(
                SubtitleOverlayOpacityPercent / 100.0 -
                baseline.SubtitleOverlayOpacity) > 0.0001)
        {
            translation = translation with
            {
                SubtitleOverlayOpacity = SubtitleOverlayOpacityPercent / 100.0
            };
        }
        if (Math.Abs(SubtitleFontSizeDip - baseline.SubtitleFontSizeDip) > 0.0001)
        {
            translation = translation with
            {
                SubtitleFontSizeDip = SubtitleFontSizeDip
            };
        }
        return translation;
    }

    private bool TryGetSelectedOcrLanguage(out string? language)
    {
        if (TranslationOcrLanguageIndex >= 0 &&
            TranslationOcrLanguageIndex < OcrLanguages.Count)
        {
            language = OcrLanguages[TranslationOcrLanguageIndex].LanguageTag;
            return true;
        }
        language = null;
        return false;
    }

    private string? BaselineOcrLanguage()
    {
        var saved = _baseline.Translation.OcrLanguage;
        return string.IsNullOrWhiteSpace(saved)
            ? OcrLanguages.FirstOrDefault()?.LanguageTag
            : saved;
    }

    /// <summary>
    /// The right-click menu may only drop the orb's own commands; settings and exit are pinned so a
    /// user cannot hide every route back into the app.
    /// </summary>
    private OrbContextMenuSettings MergeOrbMenu(OrbContextMenuSettings latest)
    {
        var menu = latest;
        if (OrbMenuQuickPanel != _baseline.OrbMenu.ShowQuickPanel)
            menu = menu with { ShowQuickPanel = OrbMenuQuickPanel };
        if (OrbMenuAiBrowser != _baseline.OrbMenu.ShowAiBrowser)
            menu = menu with { ShowAiBrowser = OrbMenuAiBrowser };
        if (OrbMenuNotes != _baseline.OrbMenu.ShowNotes)
            menu = menu with { ShowNotes = OrbMenuNotes };
        if (OrbMenuCapture != _baseline.OrbMenu.ShowCapture)
            menu = menu with { ShowCapture = OrbMenuCapture };
        if (OrbMenuToggleVisibility != _baseline.OrbMenu.ShowToggleVisibility)
            menu = menu with { ShowToggleVisibility = OrbMenuToggleVisibility };
        return menu with { ShowSettings = true, ShowExit = true };
    }

    private WheelActionKind[] BuildWheelActions()
    {
        var actions = new List<WheelActionKind>();
        Add(ShowRegionCaptureInWheel, WheelActionKind.RegionCapture);
        Add(ShowWindowCaptureInWheel, WheelActionKind.WindowCapture);
        Add(ShowMonitorCaptureInWheel, WheelActionKind.MonitorCapture);
        Add(ShowAiBrowserInWheel, WheelActionKind.AiBrowser);
        Add(ShowNotesInWheel, WheelActionKind.Notes);
        Add(ShowInputLockInWheel, WheelActionKind.InputLock);
        Add(ShowSettingsInWheel, WheelActionKind.Settings);
        Add(ShowTranslateSelectionInWheel, WheelActionKind.TranslateSelection);
        Add(ShowTranslateRegionInWheel, WheelActionKind.TranslateRegion);
        Add(ShowTranslateSubtitlesInWheel, WheelActionKind.TranslateSubtitles);
        Add(ShowExtractRegionTextInWheel, WheelActionKind.ExtractRegionText);
        Add(ShowDesktopSessionsInWheel, WheelActionKind.DesktopSessions);
        Add(ShowRunDesktopTaskInWheel, WheelActionKind.RunDesktopTask);
        return actions.ToArray();

        void Add(bool enabled, WheelActionKind kind)
        {
            if (enabled)
                actions.Add(kind);
        }
    }

    public bool TryBuildCandidate(
        AppSettings latest,
        out AppSettings candidate,
        out string error)
    {
        var invalidBrightnessKey = BrightnessKeys.FirstOrDefault(k => !string.IsNullOrWhiteSpace(k.Text) && !TryParseHotkey(k.Text, out _));
        if (AssistantSendMode == 2 && !TryParseHotkey(AssistantSendShortcut, out _)) { candidate = latest; error = "自定义发送按键格式无效。"; return false; }
        if (!string.IsNullOrWhiteSpace(AssistantHotkey) && !TryParseHotkey(AssistantHotkey, out _))
        { candidate = latest; error = "AI助手快捷键无效，可留空或设置单键/组合键。"; return false; }
        if (!TryParseHotkey(BrowserInteractionHotkey, out _))
        {
            candidate = latest; error = "浏览器交互快捷键无效，请使用 Ctrl+Alt+B 等组合。"; return false;
        }
        if (invalidBrightnessKey is not null)
        {
            candidate = latest;
            error = $"{invalidBrightnessKey.Label}快捷键“{invalidBrightnessKey.Text}”无效。可填写单键（如 Add、Subtract、F8）或 Ctrl+Alt+Up 等组合。";
            return false;
        }
        if (!TryParseHotkey(PanelHotkey, out _))
        {
            candidate = latest;
            error = "快捷面板快捷键格式无效，请使用 Ctrl+Alt+Space 这类格式。";
            return false;
        }
        if (!TryParseHotkey(RegionCaptureHotkey, out _))
        {
            candidate = latest;
            error = "框选截图快捷键格式无效，请使用 Ctrl+Alt+A 这类格式。";
            return false;
        }
        if (!TryParseHotkey(PauseHotkey, out _))
        {
            candidate = latest;
            error = "暂停输入规则快捷键格式无效，请使用 Ctrl+Alt+F12 这类格式。";
            return false;
        }
        if (!TryParseHotkey(TranslationSelectionHotkey, out _))
        {
            candidate = latest;
            error = "翻译选中快捷键格式无效，请使用 Ctrl+Alt+T 这类格式。";
            return false;
        }
        if (!TryParseHotkey(TranslationRegionHotkey, out _))
        {
            candidate = latest;
            error = "框选翻译快捷键格式无效，请使用 Ctrl+Alt+O 这类格式。";
            return false;
        }
        if (!TryParseHotkey(SubtitlesHotkey, out _))
        {
            candidate = latest;
            error = "字幕翻译快捷键格式无效，请使用 Ctrl+Alt+L 这类格式。";
            return false;
        }
        if (!TryParseHotkey(ExtractRegionTextHotkey, out _))
        {
            candidate = latest;
            error = "提取文字快捷键格式无效，请使用 Ctrl+Alt+E 这类格式。";
            return false;
        }
        if (CaptureAutoSave &&
            (string.IsNullOrWhiteSpace(CaptureSaveDirectory) ||
             !Path.IsPathFullyQualified(CaptureSaveDirectory)))
        {
            candidate = latest;
            error = "启用自动保存时必须选择有效的绝对目录。";
            return false;
        }
        if (!ValidateResourceUsage(BuildResourceUsage(latest.ResourceUsage), out error))
        {
            candidate = latest;
            return false;
        }
        if (!IsAppearanceColor(ClockColor))
        {
            candidate = latest;
            error = "时间字体颜色无效，请使用 #RRGGBB 或 #AARRGGBB。";
            return false;
        }
        if (DesktopSessionsEdited)
        {
            try
            {
                DesktopSessionSettingsValidator.Validate(
                    BuildDesktopSessionDraft());
            }
            catch (InvalidOperationException exception)
            {
                candidate = latest;
                error = $"桌面分身设置无效：{exception.Message}";
                return false;
            }
        }
        candidate = BuildCandidate(latest);
        error = "";
        return true;
    }

    private static int IndexOf<T>(
        IReadOnlyList<T> values,
        T value)
        where T : notnull
    {
        for (var index = 0; index < values.Count; index++)
        {
            if (EqualityComparer<T>.Default.Equals(values[index], value))
                return index;
        }
        return -1;
    }

    private static int IndexOf(
        IReadOnlyList<string> values,
        string value)
    {
        for (var index = 0; index < values.Count; index++)
        {
            if (string.Equals(
                    values[index],
                    value,
                    StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }
        return -1;
    }

    private static int IndexOfOcrLanguage(
        IReadOnlyList<OcrLanguageOption> options,
        string? languageTag)
    {
        if (options.Count == 0)
            return -1;
        if (string.IsNullOrWhiteSpace(languageTag))
            return 0;
        for (var index = 0; index < options.Count; index++)
        {
            if (string.Equals(
                    options[index].LanguageTag,
                    languageTag,
                    StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }
        return -1;
    }

    private static string LanguageAt(
        IReadOnlyList<string> languages,
        int index,
        string fallback) =>
        index >= 0 && index < languages.Count
            ? languages[index]
            : fallback;

    private static bool LaunchersEqual(
        IEnumerable<LauncherItem> left,
        IEnumerable<LauncherItem> right) =>
        left.SequenceEqual(
            right,
            LauncherItemComparer.Instance);

    private static bool BrowserSitesEqual(
        IEnumerable<BrowserSite> left,
        IEnumerable<BrowserSite> right) =>
        left.SequenceEqual(right);

    private sealed class LauncherItemComparer : IEqualityComparer<LauncherItem>
    {
        public static LauncherItemComparer Instance { get; } = new();

        public bool Equals(LauncherItem? left, LauncherItem? right) =>
            ReferenceEquals(left, right) ||
            left is not null &&
            right is not null &&
            left.Id == right.Id &&
            string.Equals(left.Name, right.Name, StringComparison.Ordinal) &&
            left.Kind == right.Kind &&
            string.Equals(left.Path, right.Path, StringComparison.Ordinal) &&
            left.Arguments.SequenceEqual(right.Arguments, StringComparer.Ordinal) &&
            string.Equals(left.WorkingDirectory, right.WorkingDirectory, StringComparison.Ordinal) &&
            left.Order == right.Order &&
            left.ShowInWheel == right.ShowInWheel;

        public int GetHashCode(LauncherItem value) => HashCode.Combine(
            value.Id,
            value.Name,
            value.Kind,
            value.Path,
            value.Order,
            value.ShowInWheel);
    }

    internal static string FormatHotkey(HotkeyChord chord)
    {
        if (chord.VirtualKey == 0)
            return "";
        if (ModifierForHotkeyKey(chord.VirtualKey) is var ownModifier &&
            ownModifier != ShortcutModifiers.None && chord.Modifiers == ownModifier)
            return FormatHotkeyKey(chord.VirtualKey);
        var parts = new List<string>();
        if (chord.Modifiers.HasFlag(ShortcutModifiers.Control)) parts.Add("Ctrl");
        if (chord.Modifiers.HasFlag(ShortcutModifiers.Alt)) parts.Add("Alt");
        if (chord.Modifiers.HasFlag(ShortcutModifiers.Shift)) parts.Add("Shift");
        if (chord.Modifiers.HasFlag(ShortcutModifiers.Win)) parts.Add("Win");
        parts.Add(chord.VirtualKey switch
        {
            // Preserve an explicit main key when it is itself a modifier.
            0x10 => "ShiftKey", 0x11 => "ControlKey", 0x12 => "Menu", 0x5B => "LWin",
            _ => FormatHotkeyKey(chord.VirtualKey)
        });
        return string.Join("+", parts);
    }

    private static string FormatHotkeyKey(uint key) => NamedHotkeyKeys.TryGetValue(key, out var name) ? name : key switch
        {
            0x20 => "Space",
            >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
            >= 0x30 and <= 0x39 => ((char)key).ToString(),
            >= 0x41 and <= 0x5A => ((char)key).ToString(),
            _ => key <= 0xFE && Enum.IsDefined((System.Windows.Forms.Keys)key)
                ? ((System.Windows.Forms.Keys)key).ToString() : $"0x{key:X2}"
        };

    private static HotkeyChord ParseHotkey(string text, HotkeyChord fallback)
        => TryParseHotkey(text, out var chord) ? chord : fallback;

    private static bool TryParseHotkey(string text, out HotkeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var normalized = text.Trim()
            .Replace("小键盘+", "Add", StringComparison.OrdinalIgnoreCase)
            .Replace("小键盘-", "Subtract", StringComparison.OrdinalIgnoreCase)
            .Replace("NumPad+", "Add", StringComparison.OrdinalIgnoreCase)
            .Replace("NumPad-", "Subtract", StringComparison.OrdinalIgnoreCase);
        // Literal standalone +/- identify the keypad keys. Main keyboard keys can
        // be named explicitly as Plus/Minus (or OemPlus/OemMinus).
        if (normalized == "+") normalized = "Add";
        else if (normalized == "-") normalized = "Subtract";
        if (!normalized.Contains('+') && TryParseHotkeyKey(normalized, out var singleKey))
        {
            chord = new HotkeyChord(ModifierForHotkeyKey(singleKey), singleKey);
            return true;
        }
        // The final '+' can be the main keyboard's plus key, e.g. Ctrl+Alt++.
        if (normalized.EndsWith('+'))
        {
            var prefix = normalized[..^1].TrimEnd();
            if (!prefix.EndsWith('+')) return false;
            normalized = prefix + "Plus";
        }
        var parts = normalized.Split(
            '+',
            StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;
        var modifiers = ShortcutModifiers.None;
        uint key = 0;
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ShortcutModifiers.Control;
                    break;
                case "ALT":
                    modifiers |= ShortcutModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= ShortcutModifiers.Shift;
                    break;
                case "WIN":
                    modifiers |= ShortcutModifiers.Win;
                    break;
                default:
                    if (key != 0 || !TryParseHotkeyKey(part, out key))
                        return false;
                    break;
            }
        }
        if (key == 0)
            return false;
        chord = new HotkeyChord(modifiers | ModifierForHotkeyKey(key), key);
        return true;
    }

    private static readonly Dictionary<uint, string> NamedHotkeyKeys = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x1B] = "Escape",
        [0x10] = "Shift", [0x11] = "Ctrl", [0x12] = "Alt", [0x5B] = "Win",
        [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End",
        [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right",
        [0x28] = "Down", [0x2D] = "Insert", [0x2E] = "Delete",
        [0x6B] = "Add", [0x6D] = "Subtract", [0xBB] = "Plus", [0xBD] = "Minus"
    };

    private static readonly Dictionary<string, uint> StandardHotkeyKeys =
        Enum.GetNames<System.Windows.Forms.Keys>()
            .Select(name => new KeyValuePair<string, uint>(name, (uint)Enum.Parse<System.Windows.Forms.Keys>(name)))
            .Where(pair => pair.Value is >= 0x08 and <= 0xFE)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

    private static bool TryParseHotkeyKey(string text, out uint key)
    {
        var normalized = text.ToUpperInvariant() switch
        {
            "↑" or "ARROWUP" => "UP", "↓" or "ARROWDOWN" => "DOWN",
            "←" or "ARROWLEFT" => "LEFT", "→" or "ARROWRIGHT" => "RIGHT",
            "PGUP" or "PRIOR" => "PAGEUP", "PGDN" or "NEXT" => "PAGEDOWN",
            "ESC" => "ESCAPE", "RETURN" => "ENTER", "DEL" => "DELETE", "INS" => "INSERT",
            "=" or "OEMPLUS" => "PLUS", "-" or "OEMMINUS" => "MINUS",
            "NUMPADADD" => "ADD", "NUMPADSUBTRACT" => "SUBTRACT",
            _ => text.ToUpperInvariant()
        };
        foreach (var pair in NamedHotkeyKeys)
            if (pair.Value.Equals(normalized, StringComparison.OrdinalIgnoreCase))
            { key = pair.Key; return true; }
        key = 0;
        if (normalized.Length == 1 && char.IsAsciiLetterOrDigit(normalized[0]))
            key = normalized[0];
        else if (normalized.StartsWith('F') && int.TryParse(normalized.AsSpan(1), out var fn) && fn is >= 1 and <= 24)
            key = (uint)(0x6F + fn);
        else if (StandardHotkeyKeys.TryGetValue(normalized, out var standardKey))
            key = standardKey;
        else if (normalized.StartsWith("0X", StringComparison.Ordinal) &&
                 uint.TryParse(normalized.AsSpan(2), System.Globalization.NumberStyles.HexNumber,
                     System.Globalization.CultureInfo.InvariantCulture, out var hex) &&
                 hex is >= 0x08 and <= 0xFE)
            key = hex;
        return key != 0;
    }

    private static ShortcutModifiers ModifierForHotkeyKey(uint key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => ShortcutModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => ShortcutModifiers.Control,
        0x12 or 0xA4 or 0xA5 => ShortcutModifiers.Alt,
        0x5B or 0x5C => ShortcutModifiers.Win,
        _ => ShortcutModifiers.None
    };
}
