namespace FloatDesk.Core.Models;

public enum AppTheme { System, Light, Dark }
public enum UiVisualStyle { CloudMoonGlass = 0, Endfield = 1 }
public enum OrbImageShape { Circle, Contour }
public enum OrbDisplayMode { Classic, Crystal }
public enum OrbAppearanceStyle { CloudMoon = 0, ClassicEmerald = 1 }
public enum FullscreenPolicy { FollowAlwaysOnTop, AutoHide, KeepTopmost }
public enum CaptureMode { Region, ActiveWindow, CurrentMonitor }
public enum ImageFormat { Png, Jpeg }
public enum HotkeyAction { Panel, RegionCapture, WindowCapture, MonitorCapture, PauseInput, AiBrowser, Notes, TranslateSelection, TranslateRegion, ToggleSubtitles, ExtractRegionText, BrightnessPanel, BrightnessPreset, BrightnessUp, BrightnessDown, ToggleNightMode, RecoverBrightness, ToggleBrowserInteraction, Assistant }
public readonly record struct HotkeyChord(ShortcutModifiers Modifiers, uint VirtualKey);

public sealed record GeneralSettings(bool StartWithWindows, AppTheme Theme, bool ShowSystemNotifications = true)
{
    public UiVisualStyle UiStyle { get; init; } = UiVisualStyle.CloudMoonGlass;
    public bool RunAsAdministrator { get; init; }
    public int WheelExpandDurationMs { get; init; } = 400;
}
public sealed record OrbSettings(
    int SizeDip,
    double Opacity,
    bool ShowClock,
    bool ShowSeconds,
    bool Clock24Hour,
    bool SnapToEdge,
    bool PositionLocked,
    OrbImageShape ImageShape)
{
    public OrbDisplayMode DisplayMode { get; init; } = OrbDisplayMode.Classic;
    public OrbAppearanceStyle AppearanceStyle { get; init; } = OrbAppearanceStyle.CloudMoon;
    public bool AutoCollapseAtEdge { get; init; }
    public string ClockColor { get; init; } = "#FFFFFF";
}
/// <summary>
/// Which of the orb's own commands appear in its right-click menu. The menu only ever offers the
/// orb's built-in commands, so this is a visibility filter rather than a command list. Settings and
/// exit stay mandatory: hiding both would leave no way back into the app.
/// </summary>
public sealed record OrbContextMenuSettings(
    bool ShowQuickPanel = true,
    bool ShowSettings = true,
    bool ShowAiBrowser = true,
    bool ShowNotes = true,
    bool ShowCapture = true,
    bool ShowToggleVisibility = true,
    bool ShowExit = true)
{
    public static OrbContextMenuSettings All { get; } = new();
    public bool HasCommands =>
        ShowQuickPanel || ShowAiBrowser || ShowNotes || ShowCapture;
}
public sealed record OverlaySettings(bool AlwaysOnTop, FullscreenPolicy FullscreenPolicy);
public sealed record InputLockSettings(bool AutoEnabled, string TargetKlid, IReadOnlyList<AppRule> Rules);
public sealed record CaptureSettings(
    int DelaySeconds,
    ImageFormat Format,
    bool AutoSave,
    string? SaveDirectory,
    bool OpenEditor,
    string AnnotationColor,
    int StrokeWidthPx,
    int FontSizePx);
public sealed record WindowPlacement(
    string Id,
    string? MonitorId,
    double RelativeX,
    double RelativeY,
    double WidthDip,
    double HeightDip);

public sealed record AppSettings(
    int SchemaVersion,
    GeneralSettings General,
    OrbSettings Orb,
    OverlaySettings Overlay,
    InputLockSettings InputLock,
    IReadOnlyList<LauncherItem> Launchers,
    IReadOnlyList<BrowserSite> BrowserSites,
    Guid? SelectedBrowserSiteId,
    bool BrowserReleaseOnClose,
    int BrowserZoomPercent,
    bool BrowserTopmost,
    CaptureSettings Capture,
    IReadOnlyDictionary<HotkeyAction, HotkeyChord> Hotkeys,
    IReadOnlyList<WindowPlacement> Windows)
{
    public const int CurrentSchemaVersion = 1;
    public static IReadOnlyList<WheelActionKind> DefaultWheelActions { get; } =
    [
        WheelActionKind.RegionCapture,
        WheelActionKind.WindowCapture,
        WheelActionKind.MonitorCapture,
        WheelActionKind.AiBrowser,
        WheelActionKind.Notes,
        WheelActionKind.InputLock,
        WheelActionKind.Settings,
        WheelActionKind.TranslateSelection,
        WheelActionKind.TranslateRegion,
        WheelActionKind.TranslateSubtitles,
        WheelActionKind.ExtractRegionText
    ];

    public IReadOnlyList<WheelActionKind> WheelActions { get; init; } =
        DefaultWheelActions;

    public bool ShowLauncherDock { get; init; } = true;
    public OrbContextMenuSettings OrbMenu { get; init; } = OrbContextMenuSettings.All;
    public ResourceUsageSettings ResourceUsage { get; init; } = new();
    public FloatDesk.Core.Assistant.AssistantSettings Assistant { get; init; } = new();
    public FloatingBrowserSettings FloatingBrowser { get; init; } = new();
    public CustomBackgroundSettings CustomBackground { get; init; } = new();
    public SteamNetworkSettings SteamNetwork { get; init; } = new();
    public HyperVAutomationSettings HyperVAutomation { get; init; } = new();
    public DesktopSessionSettings DesktopSessions { get; init; } =
        DesktopSessionSettings.CreateDefault();

    public IReadOnlyList<AudioCycleGroup> AudioGroups { get; init; } = [];
    public bool ShowAudioInWheel { get; init; } = true;
    public BrightnessSettings Brightness { get; init; } = new();

    /// <summary>Look and opening animation of the wheel. See <see cref="WheelSettings"/>.</summary>
    public WheelSettings Wheel { get; init; } = new();

    public BrowserThemeMode BrowserTheme { get; init; } =
        BrowserThemeMode.FollowApp;

    public TranslationSettings Translation { get; init; } =
        TranslationSettings.CreateDefault();

    public static AppSettings CreateDefault(string? picturesDirectory = null)
    {
        var deepSeek = new BrowserSite(
            Guid.Parse("1915f025-4279-4fc8-b70b-7d8a31c993dd"),
            "DeepSeek",
            new Uri("https://chat.deepseek.com/"),
            0);
        return new AppSettings(
            CurrentSchemaVersion,
            new GeneralSettings(false, AppTheme.System),
            new OrbSettings(56, 0.9, false, false, true, true, false, OrbImageShape.Circle),
            new OverlaySettings(true, FullscreenPolicy.FollowAlwaysOnTop),
            new InputLockSettings(true, "00000409", []),
            [],
            [deepSeek],
            deepSeek.Id,
            true,
            100,
            false,
            new CaptureSettings(
                0,
                ImageFormat.Png,
                false,
                picturesDirectory is null
                    ? null
                    : Path.Combine(picturesDirectory, ProductInfo.EnglishName),
                true,
                "#FF3B30",
                3,
                20),
            new Dictionary<HotkeyAction, HotkeyChord>
            {
                [HotkeyAction.Panel] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x20),
                [HotkeyAction.RegionCapture] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x41),
                [HotkeyAction.PauseInput] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x7B),
                [HotkeyAction.TranslateSelection] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x54),
                [HotkeyAction.TranslateRegion] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x4F),
                [HotkeyAction.ToggleSubtitles] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x4C),
                [HotkeyAction.ExtractRegionText] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x45),
                [HotkeyAction.RecoverBrightness] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt | ShortcutModifiers.Shift, 0x7B),
                [HotkeyAction.ToggleBrowserInteraction] = new(ShortcutModifiers.Control | ShortcutModifiers.Alt, 0x42)
            },
            []);
    }
}
