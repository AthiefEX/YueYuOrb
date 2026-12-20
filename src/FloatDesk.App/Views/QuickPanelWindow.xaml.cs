using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FloatDesk.App.Launcher;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Windows;

namespace FloatDesk.App.Views;

public partial class QuickPanelWindow : Window
{
    private const double PanelWidth = 660;
    private const double PanelHeight = 560;
    private const double GlowSurfaceSize = 236;
    private const double GlowInset = GlowSurfaceSize / 2;
    private const double WindowSurfaceWidth = PanelWidth + GlowSurfaceSize;
    private const double WindowSurfaceHeight = PanelHeight + GlowSurfaceSize;
    private const double WheelViewportWidth = WheelMetrics.ViewportWidth;
    private const double WheelButtonWidth = WheelMetrics.RowWidth;
    private const double WheelButtonHeight = WheelMetrics.RowHeight;
    private const double WheelRowStep = WheelMetrics.RowStep;
    private const double UnifiedShellBorderWidth = 0.75;
    /// <summary>Top of the launcher dock: the drawer must never grow into it.</summary>
    private const double WheelDrawerBottomLimit = 488;
    private const int WmNcHitTest = 0x0084;
    private const int HtTransparent = -1;
    private Point _wheelAnchor;
    private bool _wheelOpensLeft;
    private bool _wheelLayoutReady;
    private bool _updatingWheelLayout;
    private bool _panelOpen;
    /// <summary>
    /// Hide the panel when it loses activation. Off only for window-level tests: on a desktop where the
    /// app itself is running, any other window that activates would close the panel under test and the
    /// assertion would be about activation, not about what the test set out to check.
    /// </summary>
    private bool _autoHideOnDeactivate = true;
    private bool _hideTransitionPending;
    private readonly ScaleTransform _wheelFanScale = new(1, 1);
    private readonly ScaleTransform _wheelArcScale = new(1, 1);
    private readonly TranslateTransform _launcherDockShift = new(0, 9);
    private BitmapCache? _wheelRowCache;
    private static readonly DependencyProperty RowMotionProperty =
        DependencyProperty.RegisterAttached(
            "RowMotion",
            typeof(WheelRowMotion),
            typeof(QuickPanelWindow),
            new PropertyMetadata(null));
    private int _wheelExpandDurationMs = 400;
    private WheelSettings _wheelStyle = new();
    private bool _wheelDark;
    private UiVisualStyle _uiStyle;
    private bool IsEndfield => _uiStyle == UiVisualStyle.Endfield && !SystemParameters.HighContrast;
    private readonly Brush _cloudMoonArcThumb;
    private double _wheelViewportHeight = WheelMetrics.ViewportHeight(new WheelSettings().VisibleRows);
    private double _wheelOrbGap = WheelMetrics.DefaultOrbGap;
    private double _wheelOrbHalfWidth = 28;
    private double _wheelArcThumbTravel;
    private bool _wheelOverflows;
    private bool _wheelUnfoldRunning;
    private EventHandler? _entranceFrameHandler;
    private double _smoothWheelTargetOffset;
    private readonly Stopwatch _smoothWheelFrameClock = new();
    private bool _smoothWheelAnimationActive;
    private bool _taskMenuOpen;
    private DesktopSessionTask[] _desktopSessionTasks = [];
    private readonly ILauncherIconProvider? _launcherIconProvider;

    public event Action<LauncherItem>? LaunchRequested;
    public event Action? SettingsRequested;
    public event Action? InputLockToggleRequested;
    public event Action? AiRequested;
    public event Action? AssistantRequested;
    public event Action? NotesRequested;
    public event Action<FloatDesk.Core.Models.CaptureMode>? CaptureRequested;
    public event Action? TranslateSelectionRequested;
    public event Action? TranslateRegionRequested;
    public event Action? TranslateSubtitlesRequested;
    public event Action? ExtractRegionTextRequested;
    public event Action? DesktopSessionsRequested;
    public event Action<Guid>? DesktopTaskRequested;
    public event Action<bool>? PanelOpenChanged;

    public bool IsPanelOpen => _panelOpen;

    private static readonly Brush SatinGreenBrush = CreateSatinBrush("#56C7B4", "#2C9689");
    private static readonly Brush SatinBlueBrush = CreateSatinBrush("#66A8F0", "#3A72D6");
    private static readonly Brush SatinCyanIndigoBrush = CreateSatinBrush("#67D8EA", "#3A86F2", "#4E5FE0");
    private static readonly Brush SatinVioletBrush = CreateSatinBrush("#A388EB", "#6F59C9");
    private static readonly Brush SatinCoralBrush = CreateSatinBrush("#F08D91", "#D45C66");
    private static readonly Brush SatinSlateBrush = CreateSatinBrush("#8C9BB0", "#5C6B80");

    public QuickPanelWindow()
        : this(null)
    {
    }

    public QuickPanelWindow(ILauncherIconProvider? launcherIcons)
    {
        _launcherIconProvider = launcherIcons;
        InitializeComponent();
        _cloudMoonArcThumb = WheelArcThumb.Stroke;
        WheelFanLayer.RenderTransform = new TransformGroup { Children = { _wheelFanScale } };
        WheelArcIndicator.RenderTransform = _wheelArcScale;
        LauncherDock.RenderTransform = _launcherDockShift;
        SourceInitialized += OnSourceInitialized;
        Closed += (_, _) =>
        {
            _hideTransitionPending = false;
            CancelQueuedEntranceAnimation();
            StopSmoothWheelScroll();
            ClearMotionAnimations();
        };
    }

    public void Apply(AppSettings settings, bool manualLockEnabled, string inputStatus)
    {
        ClearWheelUnfold();
        _wheelExpandDurationMs = Math.Clamp(settings.General.WheelExpandDurationMs, 200, 800);
        _wheelStyle = settings.Wheel;
        _uiStyle = settings.General.UiStyle;
        _wheelDark = ThemeService.IsDarkActive(settings.General.Theme);
        LauncherDock.CornerRadius = new CornerRadius(IsEndfield ? 8 : 26);
        LauncherDock.BorderThickness = new Thickness(IsEndfield ? 1 : 0);
        LauncherDockSeparator.Visibility = IsEndfield ? Visibility.Visible : Visibility.Collapsed;
        LauncherDock.SetResourceReference(Border.BackgroundProperty, IsEndfield ? "EndfieldDockBrush" : "MenuDockGlassBrush");
        if (IsEndfield)
            LauncherDock.SetResourceReference(Border.BorderBrushProperty, "EndfieldDockBorderBrush");
        else
            LauncherDock.BorderBrush = Brushes.Transparent;
        WheelArcTrack.StrokeThickness = IsEndfield ? 2.4 : 2.2;
        WheelArcThumb.StrokeThickness = IsEndfield ? 2.4 : 2.8;
        WheelArcThumb.Stroke = IsEndfield
            ? ThemeBrush("EndfieldArcThumbBrush", _wheelDark ? Color.FromRgb(0xF7, 0xE3, 0x18) : Color.FromRgb(0xD4, 0xBE, 0x00))
            : _cloudMoonArcThumb;
        ApplyWheelFrame();
        UpdateInputStatus(manualLockEnabled, inputStatus);

        var enabledWheelActions = settings.WheelActions.ToHashSet();
        if (settings.Assistant.Enabled && settings.Assistant.ShowInWheel) enabledWheelActions.Add(WheelActionKind.Assistant);
        if (!settings.DesktopSessions.Enabled)
        {
            enabledWheelActions.Remove(WheelActionKind.DesktopSessions);
            enabledWheelActions.Remove(WheelActionKind.RunDesktopTask);
        }
        foreach (var (button, kind) in GetFixedWheelActions())
        {
            button.Visibility = enabledWheelActions.Contains(kind)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        _desktopSessionTasks = settings.DesktopSessions.Tasks
            .Where(task => task.Enabled)
            .OrderBy(task => task.Name, StringComparer.CurrentCulture)
            .ThenBy(task => task.Id)
            .ToArray();

        var launchers = settings.Launchers.OrderBy(item => item.Order).ToArray();
        var wheelLaunchers = launchers.Where(item => item.ShowInWheel).ToArray();
        var dockOnlyLaunchers = launchers.Where(item => !item.ShowInWheel).ToArray();
        // When the dock toggle is enabled and all configured launchers live in the wheel, mirror them
        // into the bottom dock instead of silently keeping the dock collapsed.
        var dockLaunchers = dockOnlyLaunchers.Length > 0 ? dockOnlyLaunchers : launchers;

        foreach (var button in WheelCanvas.Children
                     .OfType<Button>()
                     .Where(button => button.Tag is LauncherItem)
                     .ToArray())
        {
            WheelCanvas.Children.Remove(button);
        }
        for (var index = 0; index < wheelLaunchers.Length; index++)
        {
            var item = wheelLaunchers[index];
            var button = new Button
            {
                Name = $"WheelLauncherButton{index}",
                Width = WheelButtonWidth,
                Height = WheelButtonHeight,
                Content = CreateWheelLauncherContent(item),
                Style = (Style)FindResource("RadialActionButtonStyle"),
                Tag = item,
                ToolTip = item.Path
            };
            AutomationProperties.SetName(button, item.Name);
            button.Click += (_, _) => LaunchRequested?.Invoke(item);
            WheelCanvas.Children.Add(button);
        }
        ApplyAudioWheel(settings);
        ApplyBrightnessWheel(settings);
        ApplyNetworkWheel(settings);
        // Rows exist now, so the capsules can take their size and colours.
        ApplyWheelLabels();
        WheelScroller.Visibility = GetVisibleWheelButtons().Length > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        ResetSmoothWheelScroll();

        LauncherPanel.Children.Clear();
        LauncherDock.Visibility =
            settings.ShowLauncherDock && dockLaunchers.Length > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_panelOpen && !_hideTransitionPending && LauncherDock.Visibility == Visibility.Visible)
        {
            LauncherDock.BeginAnimation(OpacityProperty, null);
            LauncherDock.Opacity = 1;
            _launcherDockShift.BeginAnimation(TranslateTransform.YProperty, null);
            _launcherDockShift.Y = 0;
        }
        LauncherCountText.Text = $"{dockLaunchers.Length} 个项目";
        foreach (var item in dockLaunchers)
        {
            var button = new Button
            {
                Content = CreateLauncherContent(item),
                Style = (Style)FindResource("DockLauncherButtonStyle"),
                ToolTip = item.Path
            };
            AutomationProperties.SetName(button, item.Name);
            button.Click += (_, _) => LaunchRequested?.Invoke(item);
            LauncherPanel.Children.Add(button);
        }

        if (dockLaunchers.Length > 0)
        {
            var addButton = new Button
            {
                Content = CreateAddContent(),
                Style = (Style)FindResource(IsEndfield ? "EndfieldDockAddButtonStyle" : "DockLauncherButtonStyle"),
                ToolTip = "打开设置并添加快捷应用"
            };
            AutomationProperties.SetName(addButton, "添加应用");
            addButton.Click += (_, _) => SettingsRequested?.Invoke();
            LauncherPanel.Children.Add(addButton);
        }

        if (_wheelLayoutReady)
            ArrangeMenu(_wheelAnchor, _wheelOpensLeft);
    }

    /// <summary>
    /// Applies the parts of the wheel settings that change geometry. The drawer keeps a fixed size
    /// per settings apply; scrolling inside it is then pure rendering.
    /// </summary>
    private void ApplyWheelFrame()
    {
        _wheelViewportHeight = WheelMetrics.ViewportHeight(_wheelStyle.VisibleRows);
        // Never closer than the sphere allows, even at the slider's minimum.
        _wheelOrbGap = WheelMetrics.DrawerNearEdge(_wheelStyle, _wheelOrbHalfWidth);
        WheelScroller.Width = WheelMetrics.ViewportWidth;
        WheelScroller.Height = _wheelViewportHeight;
        WheelCanvas.Width = WheelMetrics.ViewportWidth;
        // One rounded rectangle, built once per settings apply. It used to be re-intersected with a
        // hand-built fan outline on every arrange.
        WheelScroller.Clip = new RectangleGeometry(
            new Rect(0, 0, WheelMetrics.ViewportWidth, _wheelViewportHeight),
            18,
            18);
    }

    /// <summary>
    /// Pushes size, colours and visibility into every capsule. Runs on each settings apply, which is
    /// rare enough that a full pass over the rows is cheaper than tracking what changed.
    /// </summary>
    private void ApplyWheelLabels()
    {
        var appearance = WheelPillAppearance.From(_wheelStyle, _wheelDark);
        var endfield = IsEndfield;
        var rowStyle = endfield ? WheelRowStyle.UnifiedPill : _wheelStyle.RowStyle;
        var iconStyle = _wheelStyle.IconStyle;
        var nestedInPill = rowStyle == WheelRowStyle.UnifiedPill && appearance.Visible;
        var alphaRatio = appearance.AlphaRatio;
        var shellHeight = endfield ? Math.Min(WheelButtonHeight - 1, appearance.UnifiedShellHeight + 2) : appearance.UnifiedShellHeight;
        var endfieldShell = endfield ? EndfieldWheelShell.From(_wheelStyle, appearance, _wheelDark) : default;
        var label = endfield ? appearance with { Text = endfieldShell.Ink } : appearance;
        var shellFill = nestedInPill
            ? endfield ? endfieldShell.Fill : CreateFrozenBrush(appearance.Fill)
            : Brushes.Transparent;
        var shellHoverFill = nestedInPill
            ? endfield ? endfieldShell.HoverFill : CreateFrozenBrush(appearance.HoverFill)
            : Brushes.Transparent;
        var borderAlpha = (byte)Math.Round((_wheelDark ? 0x2A : 0xDC) * alphaRatio);
        var shellBorder = nestedInPill && borderAlpha > 0
            ? endfield ? endfieldShell.Border : CreateFrozenBrush(Color.FromArgb(borderAlpha, 0xFF, 0xFF, 0xFF))
            : Brushes.Transparent;
        var shellThickness = new Thickness(nestedInPill ? endfield ? 1 : UnifiedShellBorderWidth : 0);
        var shellRadius = new CornerRadius(endfield ? 8 : nestedInPill ? shellHeight / 2 : 22);
        var shellEffect = !endfield && nestedInPill && alphaRatio > 0 ? CreateUnifiedShellShadow(alphaRatio) : null;
        double? unifiedContentHeight = nestedInPill ? shellHeight - 2 * UnifiedShellBorderWidth : null;
        var hoverScale = rowStyle == WheelRowStyle.ClassicGlass ? 1.015 : 1.038;
        var hoverShift = endfield ? 7d : 5d;
        var hoverShiftX = rowStyle == WheelRowStyle.ClassicGlass ? 0d : (_wheelOpensLeft ? -hoverShift : hoverShift);

        var rowIndex = 0;
        foreach (var button in GetVisibleWheelButtons())
        {
            rowIndex++;
            GlassWindowFrame.SetIsEndfield(button, endfield && nestedInPill);
            var rowCode = endfield ? rowIndex.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) : null;
            foreach (var pill in WheelPills(button))
            {
                pill.SetEndfieldRowCode(rowCode);
                pill.Apply(label, rowStyle, _wheelDark, endfield);
            }
            foreach (var disc in WheelDiscs(button))
                ApplyDiscVisualStyle(disc, iconStyle, appearance, unifiedContentHeight);

            WheelRowChrome.SetShellBackground(button, shellFill);
            WheelRowChrome.SetShellHoverBackground(button, shellHoverFill);
            WheelRowChrome.SetShellBorderBrush(button, shellBorder);
            WheelRowChrome.SetFrameBackground(button, endfield && nestedInPill ? endfieldShell.Frame : Brushes.Transparent);
            WheelRowChrome.SetFrameHoverBorderBrush(button, endfield && nestedInPill ? endfieldShell.HoverBorder : Brushes.Transparent);
            WheelRowChrome.SetShellBorderThickness(button, shellThickness);
            WheelRowChrome.SetShellCornerRadius(button, shellRadius);
            WheelRowChrome.SetShellHeight(button, nestedInPill ? shellHeight : double.NaN);
            WheelRowChrome.SetShellEffect(button, shellEffect);
            WheelRowChrome.SetHoverScale(button, hoverScale);
            WheelRowChrome.SetHoverShiftX(button, hoverShiftX);
            button.HorizontalContentAlignment = nestedInPill && !endfield
                ? (_wheelOpensLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left)
                : HorizontalAlignment.Stretch;
            button.Padding = nestedInPill ? endfield ? new Thickness(1.5) : new Thickness(2, 0, 2, 0) : new Thickness(0);

            if (button.IsMouseOver && RowMotionOf(button) is { } motion)
                SetRowHovered(button, motion, true);

            // With the capsule hidden the icon takes the whole row and centres itself, instead of
            // leaving a 50px icon pinned to the left edge of a 196px row.
            if (button.Content is Grid grid && grid.ColumnDefinitions.Count > 0)
            {
                grid.ColumnDefinitions[0].Width = _wheelStyle.ShowLabels
                    ? new GridLength(endfield ? 46 : WheelMetrics.IconColumnWidth)
                    : new GridLength(1, GridUnitType.Star);
            }
        }
    }

    private void ApplyDiscVisualStyle(
        WheelIconDisc disc, WheelIconStyle iconStyle, WheelPillAppearance appearance, double? unifiedContentHeight)
    {
        var (satin, darkGlyph, lightGlyph) = ResolvePaletteFor(disc.BaseBrush);
        var discFill = IsEndfield ? EndfieldWheelShell.ResolveTint(_wheelStyle, appearance, _wheelDark).Tint : appearance.Fill;
        disc.ApplyStyle(iconStyle, _wheelDark, discFill, unifiedContentHeight, satin, _wheelDark ? darkGlyph : lightGlyph, IsEndfield);
    }

    private (Brush Satin, Color DarkGlyph, Color LightGlyph) ResolvePaletteFor(Brush? baseBrush)
    {
        if (ReferenceEquals(baseBrush, TryFindResource("MenuGreenBrush")))
            return (SatinGreenBrush, Color.FromRgb(0x5E, 0xEA, 0xD4), Color.FromRgb(0x0F, 0x76, 0x6E));
        if (ReferenceEquals(baseBrush, TryFindResource("MenuCyanIndigoBrush")))
            return (SatinCyanIndigoBrush, Color.FromRgb(0x67, 0xE8, 0xF9), Color.FromRgb(0x02, 0x84, 0xC7));
        if (ReferenceEquals(baseBrush, TryFindResource("MenuVioletBrush")))
            return (SatinVioletBrush, Color.FromRgb(0xC4, 0xB5, 0xFD), Color.FromRgb(0x6D, 0x28, 0xD9));
        if (ReferenceEquals(baseBrush, TryFindResource("MenuCoralBrush")))
            return (SatinCoralBrush, Color.FromRgb(0xFD, 0xA4, 0xAF), Color.FromRgb(0xE1, 0x1D, 0x48));
        if (ReferenceEquals(baseBrush, TryFindResource("MenuSlateBrush")))
            return (SatinSlateBrush, Color.FromRgb(0xCB, 0xD5, 0xE1), Color.FromRgb(0x47, 0x55, 0x69));
        return (SatinBlueBrush, Color.FromRgb(0x7C, 0xC4, 0xFA), Color.FromRgb(0x25, 0x63, 0xEB));
    }

    private static IEnumerable<WheelLabelPill> WheelPills(Button button) =>
        button.Content is Panel panel
            ? panel.Children.OfType<WheelLabelPill>()
            : [];

    private static IEnumerable<WheelIconDisc> WheelDiscs(Button button) =>
        button.Content is Panel panel
            ? panel.Children.OfType<WheelIconDisc>()
            : [];

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreateSatinBrush(string startHex, string endHex, string? thirdHex = null)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.15, 0.1),
            EndPoint = new Point(0.85, 0.9)
        };
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(startHex), 0));
        if (thirdHex is not null)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(endHex), 0.56));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(thirdHex), 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(endHex), 1));
        }
        brush.Freeze();
        return brush;
    }

    private static System.Windows.Media.Effects.DropShadowEffect CreateUnifiedShellShadow(double alphaRatio)
    {
        var shadow = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 16,
            ShadowDepth = 4,
            Direction = 270,
            Opacity = 0.22 * alphaRatio,
            Color = Color.FromRgb(0x08, 0x16, 0x32)
        };
        shadow.Freeze();
        return shadow;
    }

    public void UpdateInputStatus(bool manualLockEnabled, string inputStatus)
    {
        InputLockTitle.Text = manualLockEnabled ? "停止锁定" : "锁定英文";
        InputLockGlyphHost.Glyph = manualLockEnabled ? "\uE785" : "\uE72E";
        InputLockGlyphHost.BaseBrush = (Brush)FindResource(
            manualLockEnabled ? "MenuGreenBrush" : "MenuBlueBrush");
        var appearance = WheelPillAppearance.From(_wheelStyle, _wheelDark);
        var nestedInPill = (IsEndfield || _wheelStyle.RowStyle == WheelRowStyle.UnifiedPill) && appearance.Visible;
        double? unifiedContentHeight = nestedInPill
            ? appearance.UnifiedShellHeight - 2 * UnifiedShellBorderWidth
            : null;
        ApplyDiscVisualStyle(InputLockGlyphHost, _wheelStyle.IconStyle, appearance, unifiedContentHeight);
    }

    public void SetRegionCaptureHotkey(string hotkey)
    {
        RegionCaptureButton.ToolTip = $"框选截图（{hotkey}）";
    }

    public void ShowNear(Window orb, PixelRect orbPixels)
    {
        CancelPendingHide();
        ApplyFixedSize();
        PrepareEntranceVisuals();
        if (!IsVisible)
            Show();
        UpdateLayout();

        var handle = new WindowInteropHelper(this).Handle;
        var pixels = GetWindowRect(handle, out var current)
            ? new PixelRect(
                current.Left,
                current.Top,
                Math.Max(1, current.Right - current.Left),
                Math.Max(1, current.Bottom - current.Top))
            : new PixelRect(
                (int)Left,
                (int)Top,
                Math.Max(1, (int)ActualWidth),
                Math.Max(1, (int)ActualHeight));
        var scaleX = pixels.Width / WindowSurfaceWidth;
        var scaleY = pixels.Height / WindowSurfaceHeight;
        // The wheel is placed against the sphere's rim, so the panel needs the sphere's half width in
        // DIP. It comes from the orb window the panel is opened next to, not from the panel itself.
        if (scaleX > 0 && orbPixels.Width > 0)
            _wheelOrbHalfWidth = (orbPixels.Width / 2.0) / scaleX;
        var insetX = (int)Math.Round(GlowInset * scaleX);
        var insetY = (int)Math.Round(GlowInset * scaleY);
        var contentSize = new PixelSize(
            Math.Max(1, pixels.Width - (insetX * 2)),
            Math.Max(1, pixels.Height - (insetY * 2)));
        var monitors = DisplayTopology.GetMonitors();
        var monitor = DisplayTopology.FromPoint(orbPixels.Location)
            ?? (monitors.Count > 0 ? monitors[0] : null);
        var work = monitor?.WorkArea ?? new PixelRect(
            0,
            0,
            GetSystemMetrics(0),
            GetSystemMetrics(1));
        var point = OrbPlacement.PlaceQuickPanel(orbPixels, contentSize, work);
        SetWindowPos(
            handle,
            0,
            point.X - insetX,
            point.Y - insetY,
            pixels.Width,
            pixels.Height,
            0x0004 | 0x0010);
        UpdateLayout();

        var orbCenter = new Point(
            orbPixels.Left + orbPixels.Width / 2.0,
            orbPixels.Top + orbPixels.Height / 2.0);
        var windowAnchor = PointFromScreen(orbCenter);
        var anchor = new Point(
            windowAnchor.X - GlowInset,
            windowAnchor.Y - GlowInset);
        // The sphere's size is only known now, so the drawer offset is recomputed before it is placed.
        ApplyWheelFrame();
        ArrangeMenu(anchor, opensLeft: point.X < orbPixels.Left);
        SetPanelOpenState(true);
        PlayEntranceAnimation();
        Activate();
        Focus();
    }

    public void ToggleNear(Window orb, PixelRect orbPixels) =>
        ToggleNear(orb, orbPixels, _panelOpen);

    public void ToggleNear(
        Window orb,
        PixelRect orbPixels,
        bool panelWasOpenAtPress)
    {
        if (panelWasOpenAtPress || _panelOpen)
        {
            HideAnimated();
            return;
        }

        ShowNear(orb, orbPixels);
    }

    public void HideAnimated()
    {
        CancelQueuedEntranceAnimation();
        if (!_panelOpen || _hideTransitionPending)
            return;
        WheelMotionRow[] rows = SystemParameters.ClientAreaAnimation ? GetWheelMotionRows() : [];
        if (rows.Length == 0)
        {
            CompleteDismissal();
            return;
        }

        _hideTransitionPending = true;
        IsHitTestVisible = false;
        StopSmoothWheelScroll();
        BeginWheelDismissal(rows);
    }

    public void PrepareForScreenCapture() => CompleteDismissal();

    private void CompleteDismissal()
    {
        _hideTransitionPending = false;
        IsHitTestVisible = false;
        PrepareEntranceVisuals();
        ResetSmoothWheelScroll();
        SetPanelOpenState(false);
    }

    private void SetPanelOpenState(bool open)
    {
        if (_panelOpen == open)
            return;
        _panelOpen = open;
        PanelOpenChanged?.Invoke(open);
    }

    private void CancelPendingHide()
    {
        _hideTransitionPending = false;
        IsHitTestVisible = true;
        ClearMotionAnimations();
    }

    public void RefreshVisibility() => ShowNear(Owner ?? this, new PixelRect(
        (int)(Left + GlowInset),
        (int)(Top + GlowInset),
        (int)PanelWidth,
        (int)PanelHeight));

    private void ApplyFixedSize()
    {
        SizeToContent = SizeToContent.Manual;
        Width = WindowSurfaceWidth;
        Height = WindowSurfaceHeight;
    }

    private void ArrangeMenu(Point anchor, bool opensLeft)
    {
        ClearWheelUnfold();
        _wheelAnchor = anchor;
        _wheelOpensLeft = opensLeft;
        _wheelLayoutReady = true;

        Canvas.SetLeft(LauncherDock, (PanelWidth - LauncherDock.Width) / 2);
        Canvas.SetTop(LauncherDock, 488);
        // The gap is measured from the panel edge nearest the orb, so raising it pushes the whole
        // fan away from the sphere without touching the arc the rows ride on.
        Canvas.SetLeft(
            WheelScroller,
            opensLeft
                ? PanelWidth - _wheelOrbGap - WheelMetrics.ViewportWidth
                : _wheelOrbGap);
        var maximumTop = Math.Max(
            20,
            WheelDrawerBottomLimit - _wheelViewportHeight - 8);
        var drawerTop = Math.Clamp(
            anchor.Y - (_wheelViewportHeight / 2),
            20,
            maximumTop);
        Canvas.SetTop(WheelScroller, drawerTop);
        ArrangeWheelInputBand(drawerTop);
        ApplyWheelLabels();
        UpdateWheelFanOrigin();

        LayoutWheelEntries(resetScroll: true);
        UpdateArcScrollIndicator();
        ArrangeAnchor(anchor);
    }

    /// <summary>
    /// The area that takes a wheel notch: the drawer's whole rectangle plus the glass between the drawer
    /// and the sphere, so a pointer anywhere between the ball and the capsules scrolls instead of falling
    /// through to the desktop. It is a sibling *under* the drawer, so the rows keep their own clicks and
    /// the band only fills the glass around them. Its background is painted with one step of alpha
    /// because the panel is a layered window: the OS ignores a window whose pixel alpha is zero, and a
    /// fully transparent band would therefore claim nothing at all.
    /// </summary>
    private void ArrangeWheelInputBand(double drawerTop)
    {
        var (left, width) = WheelMetrics.InputBand(
            _wheelAnchor.X,
            _wheelOrbHalfWidth,
            _wheelOpensLeft,
            Canvas.GetLeft(WheelScroller));
        Canvas.SetLeft(WheelInputBand, left);
        Canvas.SetTop(WheelInputBand, drawerTop);
        WheelInputBand.Width = width;
        WheelInputBand.Height = _wheelViewportHeight;
    }

    private (Button Element, WheelActionKind Kind)[] GetFixedWheelActions() =>
    [
        (RegionCaptureButton, WheelActionKind.RegionCapture),
        (WindowCaptureButton, WheelActionKind.WindowCapture),
        (MonitorCaptureButton, WheelActionKind.MonitorCapture),
        (AiButton, WheelActionKind.AiBrowser),
        (AssistantButton, WheelActionKind.Assistant),
        (NotesButton, WheelActionKind.Notes),
        (InputLockButton, WheelActionKind.InputLock),
        (SettingsButton, WheelActionKind.Settings),
        (TranslateSelectionButton, WheelActionKind.TranslateSelection),
        (TranslateRegionButton, WheelActionKind.TranslateRegion),
        (TranslateSubtitlesButton, WheelActionKind.TranslateSubtitles),
        (ExtractRegionTextButton, WheelActionKind.ExtractRegionText),
        (DesktopSessionsButton, WheelActionKind.DesktopSessions),
        (RunDesktopTaskButton, WheelActionKind.RunDesktopTask)
    ];

    private Button[] GetVisibleWheelButtons()
    {
        var fixedButtons = GetFixedWheelActions()
            .Select(item => item.Element)
            .Where(button => button.Visibility == Visibility.Visible);
        var launcherButtons = WheelCanvas.Children
            .OfType<Button>()
            .Where(button =>
                button.Tag is LauncherItem or AudioWheelTag &&
                button.Visibility == Visibility.Visible);
        return [.. fixedButtons, .. launcherButtons];
    }

    private void LayoutWheelEntries(bool resetScroll)
    {
        if (_updatingWheelLayout)
            return;

        _updatingWheelLayout = true;
        try
        {
            var buttons = GetVisibleWheelButtons();
            WheelScroller.Visibility = buttons.Length > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (buttons.Length == 0)
            {
                _wheelOverflows = false;
                WheelCanvas.Height = _wheelViewportHeight;
                return;
            }

            var contentHeight =
                ((buttons.Length - 1) * WheelRowStep) +
                WheelButtonHeight;
            // Only a drawer that actually hides something fades its edges; a wheel that fits is
            // drawn at full strength from the first row to the last.
            _wheelOverflows = contentHeight > _wheelViewportHeight + 0.5;
            var canvasHeight = Math.Max(_wheelViewportHeight, contentHeight + 32);
            var startY = (canvasHeight - contentHeight) / 2;
            WheelCanvas.Height = canvasHeight;
            for (var index = 0; index < buttons.Length; index++)
            {
                // Only position work happens here; the arc and the drawer fade are transforms, so a
                // scroll never has to come back through this method.
                Canvas.SetTop(buttons[index], startY + (index * WheelRowStep));
                Canvas.SetLeft(buttons[index], WheelRowRail());
                EnsureRowMotion(buttons[index]);
                ApplyWheelRowVisual(buttons[index]);
            }

            if (resetScroll)
                ResetSmoothWheelScroll();
        }
        finally
        {
            _updatingWheelLayout = false;
        }
    }

    /// <summary>
    /// Scrolling updates row transforms, opacity and the indicator thumb without rebuilding the
    /// arc geometry or moving the rows' layout slots.
    /// </summary>
    private void UpdateWheelForScroll()
    {
        if (!_wheelLayoutReady || _updatingWheelLayout)
            return;

        _updatingWheelLayout = true;
        try
        {
            foreach (var button in GetVisibleWheelButtons())
                ApplyWheelRowVisual(button);
            UpdateArcScrollThumb();
        }
        finally
        {
            _updatingWheelLayout = false;
        }
    }

    private void UpdateArcScrollIndicator()
    {
        var show = _wheelOverflows && (IsEndfield || _wheelStyle.RowStyle != WheelRowStyle.ClassicGlass);
        WheelArcIndicator.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
            return;

        var drawerTop = Canvas.GetTop(WheelScroller);
        var drawerLeft = Canvas.GetLeft(WheelScroller);
        if (!double.IsFinite(drawerTop) || !double.IsFinite(drawerLeft))
            return;

        var arcOffset = WheelMetrics.ArcOffset(_wheelViewportHeight);
        var endfield = IsEndfield;
        var gap = endfield ? 16d : 22d;
        var verticalInset = endfield ? 36 : 26;
        var topY = drawerTop + verticalInset;
        var bottomY = drawerTop + Math.Max(110, _wheelViewportHeight - verticalInset);
        var midY = (topY + bottomY) / 2;
        WheelArcIndicator.RenderTransformOrigin = new Point(0.5, midY / PanelHeight);

        var rowMidEdge = _wheelOpensLeft
            ? drawerLeft + WheelMetrics.RowRail + WheelMetrics.RowWidth
            : drawerLeft + WheelMetrics.RowRail;
        var midArcX = _wheelOpensLeft ? rowMidEdge + gap : rowMidEdge - gap;
        var flare = arcOffset;
        if (endfield)
        {
            var halfStroke = Math.Max(WheelArcTrack.StrokeThickness, WheelArcThumb.StrokeThickness) / 2;
            var clearance = _wheelOrbHalfWidth + 16 + halfStroke;
            var safeOrbWall = _wheelAnchor.X + (_wheelOpensLeft ? -clearance : clearance);
            var roomTowardOrb = _wheelOpensLeft ? safeOrbWall - midArcX : midArcX - safeOrbWall;
            if (roomTowardOrb < 0)
            {
                WheelArcIndicator.Visibility = Visibility.Collapsed;
                return;
            }

            var maxFlare = Math.Max(0, roomTowardOrb);
            flare = Math.Min(arcOffset * 0.52, maxFlare);
        }

        var endX = _wheelOpensLeft ? midArcX + flare : midArcX - flare;
        // Keep the quadratic midpoint fixed as the endpoints move.
        var controlX = (2 * midArcX) - endX;
        var p0 = new Point(endX, topY);
        var p1 = new Point(controlX, midY);
        var p2 = new Point(endX, bottomY);

        var figure = new PathFigure { StartPoint = p0, IsClosed = false };
        figure.Segments.Add(new QuadraticBezierSegment(p1, p2, isStroked: true));
        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        WheelArcTrack.Data = geometry;
        WheelArcThumb.Data = geometry;
        WheelArcTrack.Stroke = IsEndfield
            ? ThemeBrush("EndfieldArcTrackBrush", _wheelDark ? Color.FromArgb(0x38, 0xE8, 0xEB, 0xF0) : Color.FromArgb(0x2E, 0x18, 0x1A, 0x1E))
            : CreateFrozenBrush(_wheelDark ? Color.FromArgb(0x2E, 0xA0, 0xC8, 0xF5) : Color.FromArgb(0x38, 0x4A, 0x7A, 0xB8));

        var pathLength = ApproximateQuadraticLength(p0, p1, p2);
        var strokeWidth = WheelArcThumb.StrokeThickness;
        var totalUnits = Math.Max(10, pathLength / strokeWidth);
        var thumbUnits = Math.Clamp(totalUnits * 0.34, Math.Min(14, totalUnits * 0.65), totalUnits * 0.65);
        _wheelArcThumbTravel = Math.Max(0, totalUnits - thumbUnits);
        WheelArcThumb.StrokeDashArray = new DoubleCollection { thumbUnits, totalUnits * 2 };
        UpdateArcScrollThumb();
    }

    private void UpdateArcScrollThumb()
    {
        if (WheelArcIndicator.Visibility != Visibility.Visible)
            return;
        var scrollable = Math.Max(1, WheelScroller.ScrollableHeight);
        var ratio = Math.Clamp(WheelScroller.VerticalOffset / scrollable, 0, 1);
        WheelArcThumb.StrokeDashOffset = -(ratio * _wheelArcThumbTravel);
    }

    private static double ApproximateQuadraticLength(Point p0, Point p1, Point p2)
    {
        const int steps = 16;
        var length = 0d;
        var prev = p0;
        for (var i = 1; i <= steps; i++)
        {
            var t = (double)i / steps;
            var inv = 1 - t;
            var current = new Point(
                (inv * inv * p0.X) + (2 * inv * t * p1.X) + (t * t * p2.X),
                (inv * inv * p0.Y) + (2 * inv * t * p1.Y) + (t * t * p2.Y));
            length += (current - prev).Length;
            prev = current;
        }
        return length;
    }

    private double WheelRowRail() => WheelMetrics.RowRail;

    /// <summary>
    /// How visible a row is at its current distance from the middle of the drawer. Rows near the
    /// edges fade out, which is what hides the drawer's top and bottom cut. It replaces a
    /// viewport-wide opacity mask: masking the whole scrolling subtree forced an intermediate
    /// surface that had to be rebuilt on every offset change, and the drawer is made of separated
    /// pills, so per-row alpha reads the same and costs nothing.
    /// </summary>
    private double WheelRowReveal(double distance) =>
        Math.Clamp((1 - distance) / 0.28, 0, 1);

    private double WheelRowRevealFor(Button button)
    {
        if (!_wheelOverflows)
            return 1;
        var viewportCenter = WheelScroller.VerticalOffset + (_wheelViewportHeight / 2);
        var buttonCenter = Canvas.GetTop(button) + (WheelButtonHeight / 2);
        var distance = Math.Clamp(
            Math.Abs(buttonCenter - viewportCenter) / (_wheelViewportHeight / 2),
            0,
            1);
        return WheelRowReveal(distance);
    }

    private void ApplyWheelRowVisual(Button button)
    {
        var viewportCenter = WheelScroller.VerticalOffset + (_wheelViewportHeight / 2);
        var buttonCenter = Canvas.GetTop(button) + (WheelButtonHeight / 2);
        var distance = Math.Clamp(
            Math.Abs(buttonCenter - viewportCenter) /
            (_wheelViewportHeight / 2),
            0,
            1);
        var easedDistance = distance * distance * (3 - (2 * distance));
        var arcOffset = WheelMetrics.ArcOffset(_wheelViewportHeight) * easedDistance;
        var motion = EnsureRowMotion(button);
        motion.Arc.X = (_wheelOpensLeft ? 1 : -1) * arcOffset;
        var depthScale = _wheelOverflows ? 1 - (0.085 * Math.Pow(distance, 1.55)) : 1;
        motion.DepthScale.ScaleX = motion.DepthScale.ScaleY = depthScale;
        EnsureRowShellTransform(button, motion);
        if (!_wheelUnfoldRunning && !_hideTransitionPending)
            button.Opacity = _wheelOverflows ? WheelRowReveal(distance) : 1;
    }

    private void ArrangeAnchor(Point anchor)
    {
        Canvas.SetLeft(
            AnchorGlowSurface,
            GlowInset + anchor.X - (GlowSurfaceSize / 2));
        Canvas.SetTop(
            AnchorGlowSurface,
            GlowInset + anchor.Y - (GlowSurfaceSize / 2));
    }

    /// <summary>
    /// The wheel scales around the sphere itself, so a row's opening motion always points away from
    /// the orb no matter where the fan was placed on screen.
    /// </summary>
    private void UpdateWheelFanOrigin()
    {
        if (!double.IsFinite(_wheelAnchor.X) || !double.IsFinite(_wheelAnchor.Y))
            return;

        WheelFanLayer.RenderTransformOrigin = new Point(
            Math.Clamp(_wheelAnchor.X / PanelWidth, 0, 1),
            Math.Clamp(_wheelAnchor.Y / PanelHeight, 0, 1));
    }

    /// <summary>
    /// Where a row currently sits in menu coordinates. The arc is a render transform, so the canvas
    /// position alone would report the row's resting slot rather than where the eye sees it.
    /// </summary>
    private Rect GetWheelButtonMenuBounds(FrameworkElement button) =>
        new(
            Canvas.GetLeft(WheelScroller) +
            Canvas.GetLeft(button) +
            (button is Button source && RowMotionOf(source) is { } motion ? motion.Arc.X : 0) -
            WheelScroller.HorizontalOffset,
            Canvas.GetTop(WheelScroller) +
            Canvas.GetTop(button) -
            WheelScroller.VerticalOffset,
            button.Width,
            button.Height);

    private bool IsInsideWheelViewport(Rect bounds)
    {
        var viewportTop = Canvas.GetTop(WheelScroller);
        var viewportBottom = viewportTop + _wheelViewportHeight;
        return bounds.Bottom >= viewportTop + 8 &&
               bounds.Top <= viewportBottom - 8;
    }

    private void PlayEntranceAnimation()
    {
        _hideTransitionPending = false;
        _panelOpen = true;
        IsHitTestVisible = true;
        PrepareEntranceVisuals();
        if (!SystemParameters.ClientAreaAnimation)
        {
            ResetMotionVisuals();
            return;
        }

        QueueEntranceAnimation();
    }

    private void QueueEntranceAnimation()
    {
        CancelQueuedEntranceAnimation();
        _entranceFrameHandler = OnEntranceCompositionFrame;
        CompositionTarget.Rendering += _entranceFrameHandler;
    }

    private void OnEntranceCompositionFrame(object? sender, EventArgs e)
    {
        if (!_panelOpen || !IsVisible || _hideTransitionPending)
        {
            CancelQueuedEntranceAnimation();
            return;
        }

        CancelQueuedEntranceAnimation();
        StartEntranceWheelMotion();
    }

    private void CancelQueuedEntranceAnimation()
    {
        if (_entranceFrameHandler is not null)
            CompositionTarget.Rendering -= _entranceFrameHandler;
        _entranceFrameHandler = null;
    }

    private void StartEntranceWheelMotion()
    {
        MenuScaleTransform.ScaleX = MenuScaleTransform.ScaleY = 1;
        MenuTranslateTransform.X = 0;
        var ease = new ExponentialEase { Exponent = 3.2, EasingMode = EasingMode.EaseOut };
        var fadeDuration = Math.Min(120, _wheelExpandDurationMs);
        MenuRoot.BeginAnimation(OpacityProperty, MotionAnimation(0, 1, fadeDuration, 0, ease));
        // The menu fade already blends everything, so the fan comes in at full opacity instead of
        // stacking a second full-panel alpha pass on top of it.
        WheelFanLayer.BeginAnimation(OpacityProperty, null);
        WheelFanLayer.Opacity = 1;
        if (LauncherDock.Visibility == Visibility.Visible)
        {
            LauncherDock.BeginAnimation(OpacityProperty, MotionAnimation(0, 1, fadeDuration, 0, ease));
            _launcherDockShift.BeginAnimation(
                TranslateTransform.YProperty, MotionAnimation(9, 0, fadeDuration, 0, ease));
        }
        if (WheelArcIndicator.Visibility == Visibility.Visible)
        {
            var arcEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            WheelArcIndicator.Opacity = 0;
            _wheelArcScale.ScaleY = WheelArcCollapsedScale;
            WheelArcIndicator.BeginAnimation(OpacityProperty, MotionAnimation(0, 1, 220, 0, arcEase));
            _wheelArcScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                MotionAnimation(WheelArcCollapsedScale, 1, 220, 0, arcEase));
        }
        BeginWheelUnfold();
    }

    private void PrepareEntranceVisuals()
    {
        CancelQueuedEntranceAnimation();
        ClearMotionAnimations();

        MenuRoot.Opacity = 0;
        MenuScaleTransform.ScaleX = 0.985;
        MenuScaleTransform.ScaleY = 0.985;
        MenuTranslateTransform.X = _wheelOpensLeft ? 4 : -4;
        AnchorGlowSurface.Opacity = 0;
        WheelScroller.Opacity = 1;
        WheelFanLayer.Opacity = 0;
        UpdateWheelFanOrigin();
        LauncherDock.Opacity = 0;
        _launcherDockShift.Y = 9;

        foreach (var button in GetVisibleWheelButtons())
        {
            EnsureRowMotion(button);
            button.Opacity = 0;
        }
    }

    private void ResetMotionVisuals()
    {
        ClearMotionAnimations();

        MenuRoot.Opacity = 1;
        MenuScaleTransform.ScaleX = 1;
        MenuScaleTransform.ScaleY = 1;
        MenuTranslateTransform.X = 0;
        AnchorGlowSurface.Opacity = 1;
        WheelScroller.Opacity = 1;
        WheelFanLayer.Opacity = 1;
        UpdateWheelFanOrigin();
        LauncherDock.Opacity = 1;
        _launcherDockShift.Y = 0;

        foreach (var button in GetVisibleWheelButtons())
            ApplyWheelRowVisual(button);
    }

    private void ClearMotionAnimations()
    {
        ClearWheelUnfold();
        ClearWheelRowAnimations();
        MenuRoot.BeginAnimation(OpacityProperty, null);
        MenuScaleTransform.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            null);
        MenuScaleTransform.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            null);
        MenuTranslateTransform.BeginAnimation(
            TranslateTransform.XProperty,
            null);
        WheelFanLayer.BeginAnimation(OpacityProperty, null);
        ResetWheelLayerScale();
        LauncherDock.BeginAnimation(OpacityProperty, null);
        _launcherDockShift.BeginAnimation(TranslateTransform.YProperty, null);
        _launcherDockShift.Y = 0;
        WheelArcIndicator.BeginAnimation(OpacityProperty, null);
        WheelArcIndicator.Opacity = 1;
        _wheelArcScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _wheelArcScale.ScaleY = 1;
    }

    private static DoubleAnimation MotionAnimation(
        double from,
        double to,
        int durationMilliseconds,
        int delayMilliseconds,
        EasingFunctionBase easing) =>
        new()
        {
            From = from,
            To = to,
            Duration = TimeSpan.FromMilliseconds(durationMilliseconds),
            BeginTime = TimeSpan.FromMilliseconds(delayMilliseconds),
            EasingFunction = easing,
            FillBehavior = FillBehavior.HoldEnd
        };

    private Grid CreateLauncherContent(LauncherItem item)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        grid.Children.Add(CreateLauncherIcon(item, 24));
        var text = new TextBlock
        {
            Text = item.Name,
            Margin = new Thickness(7, 0, 0, 0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 66
        };
        if (!IsEndfield) text.Foreground = ThemeBrush("MenuStrongBrush", Colors.Black);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private Grid CreateWheelLauncherContent(LauncherItem item)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WheelMetrics.IconColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star)
        });
        // App rows now share the built-in rows' sphere, so an icon added to the wheel never looks
        // like a foreign square tile next to the glossy action discs.
        grid.Children.Add(new WheelIconDisc
        {
            Diameter = 42,
            BaseBrush = ThemeBrush(
                "MenuSlateBrush",
                Color.FromRgb(0x61, 0x6C, 0x80)),
            IconContent = CreateLauncherIcon(item, 42)
        });
        var label = new WheelLabelPill
        {
            Text = item.Name,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        return grid;
    }

    private LauncherIconView CreateLauncherIcon(
        LauncherItem item,
        double size) =>
        new()
        {
            Launcher = item,
            IconProvider = _launcherIconProvider,
            IconSize = size,
            VerticalAlignment = VerticalAlignment.Center
        };

    private TextBlock CreateAddContent()
    {
        var text = new TextBlock
        {
            Text = "+ 添加应用",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        if (!IsEndfield) text.Foreground = ThemeBrush("AccentBrush", Colors.DodgerBlue);
        return text;
    }

    /// <summary>
    /// A row's three render transforms, kept as one object so the animation and the scroll can write
    /// to their own slot without guessing at indices. Order matters: the fold tilt happens inside
    /// the opening offset, and the arc that bends the fan happens last, in screen space.
    /// </summary>
    private sealed class WheelRowMotion
    {
        public RotateTransform Rotate { get; } = new();
        public TranslateTransform Fold { get; } = new();
        public TranslateTransform Arc { get; } = new();
        public TransformGroup Group { get; }
        public ScaleTransform DepthScale { get; } = new(1, 1);
        public ScaleTransform HoverScale { get; } = new(1, 1);
        public TranslateTransform HoverShift { get; } = new();
        public TransformGroup HoverGroup { get; }

        public WheelRowMotion()
        {
            Group = new TransformGroup { Children = { Rotate, Fold, Arc } };
            HoverGroup = new TransformGroup { Children = { DepthScale, HoverScale, HoverShift } };
        }
    }

    private static WheelRowMotion? RowMotionOf(Button button) =>
        button.GetValue(RowMotionProperty) as WheelRowMotion;

    private static WheelRowMotion EnsureRowMotion(Button button)
    {
        if (RowMotionOf(button) is { } existing)
            return existing;
        var motion = new WheelRowMotion();
        button.RenderTransformOrigin = new Point(0.5, 0.5);
        button.RenderTransform = motion.Group;
        button.SetValue(RowMotionProperty, motion);
        button.Loaded += OnWheelRowLoaded;
        button.MouseEnter += OnWheelRowMouseEnter;
        button.MouseLeave += OnWheelRowMouseLeave;
        return motion;
    }

    private static void OnWheelRowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && RowMotionOf(button) is { } motion)
            EnsureRowShellTransform(button, motion);
    }

    private static void OnWheelRowMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is Button button && RowMotionOf(button) is { } motion)
            SetRowHovered(button, motion, true);
    }

    private static void OnWheelRowMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is Button button && RowMotionOf(button) is { } motion)
            SetRowHovered(button, motion, false);
    }

    private static Border? EnsureRowShellTransform(Button button, WheelRowMotion motion)
    {
        if (button.Template?.FindName("RowShell", button) is not Border shell)
            return null;
        if (!ReferenceEquals(shell.RenderTransform, motion.HoverGroup))
        {
            shell.RenderTransformOrigin = new Point(0.5, 0.5);
            shell.RenderTransform = motion.HoverGroup;
        }
        return shell;
    }

    private static void SetRowHovered(Button button, WheelRowMotion motion, bool hovered)
    {
        if (EnsureRowShellTransform(button, motion) is { } shell)
        {
            var surface = GlassWindowFrame.GetIsEndfield(button) &&
                          button.Template.FindName("PorcelainCard", button) is Border card ? card : shell;
            var target = hovered ? WheelRowChrome.GetShellHoverBackground(button) : WheelRowChrome.GetShellBackground(button);
            if (target is LinearGradientBrush gradient && surface.Background is LinearGradientBrush current &&
                SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                var blend = gradient.Clone();
                var duration = new Duration(TimeSpan.FromMilliseconds(150));
                blend.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(current.Opacity, gradient.Opacity, duration));
                for (var index = 0; index < blend.GradientStops.Count; index++)
                    blend.GradientStops[index].BeginAnimation(GradientStop.ColorProperty,
                        new ColorAnimation(current.GradientStops[index].Color, gradient.GradientStops[index].Color, duration));
                target = blend;
            }
            surface.SetCurrentValue(Border.BackgroundProperty, target);
        }
        foreach (var disc in WheelDiscs(button))
            disc.SetHovered(hovered);
        foreach (var pill in WheelPills(button))
            pill.SetHovered(hovered);
        AnimateRowHover(
            motion,
            hovered ? WheelRowChrome.GetHoverScale(button) : 1d,
            hovered ? WheelRowChrome.GetHoverShiftX(button) : 0d);
    }

    private static void AnimateRowHover(WheelRowMotion motion, double scale, double shiftX)
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast)
        {
            motion.HoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            motion.HoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            motion.HoverShift.BeginAnimation(TranslateTransform.XProperty, null);
            motion.HoverScale.ScaleX = scale;
            motion.HoverScale.ScaleY = scale;
            motion.HoverShift.X = shiftX;
            return;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(150);
        motion.HoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        motion.HoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        motion.HoverShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(shiftX, duration) { EasingFunction = ease });
    }

    /// <summary>
    /// Drops the opening animation from a row without touching the arc, which is owned by the
    /// scroll. Swapping the transform group for <see cref="Transform.Identity"/> here would invalidate
    /// the row's render on the frame the animation ends, which read as a hitch.
    /// </summary>
    private static void ResetRowAnimation(WheelRowMotion motion)
    {
        motion.Rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        motion.Fold.BeginAnimation(TranslateTransform.XProperty, null);
        motion.Fold.BeginAnimation(TranslateTransform.YProperty, null);
        motion.Rotate.Angle = 0;
        motion.Fold.X = 0;
        motion.Fold.Y = 0;
    }

    private Brush ThemeBrush(string key, Color fallback) =>
        TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        HwndSource.FromHwnd(
            new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }
    private void OnWheelMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        ClearWheelUnfold();
        if (WheelScroller.ScrollableHeight <= 0)
            return;
        BeginSmoothWheelScroll(e.Delta);
        e.Handled = true;
    }

    /// <summary>
    /// Same notch, taken on the empty glass around the rows. Without this the strip between the
    /// sphere and the icons belongs to the desktop, so the wheel only answers while the pointer
    /// happens to be on a row and looks broken everywhere else in the band.
    /// </summary>
    private void OnWheelBandWheel(
        object sender,
        MouseWheelEventArgs e) =>
        OnWheelMouseWheel(sender, e);

    private void OnWheelScrollChanged(
        object sender,
        ScrollChangedEventArgs e)
    {
        // Only a real scroll should snap a row that is still travelling from the sphere.
        if (e.VerticalChange != 0 || e.HorizontalChange != 0)
            ClearWheelUnfold();
        if (!_smoothWheelAnimationActive)
            _smoothWheelTargetOffset = WheelScroller.VerticalOffset;
        UpdateWheelForScroll();
    }

    private void BeginSmoothWheelScroll(int delta)
    {
        var maximum = WheelScroller.ScrollableHeight;
        if (maximum <= 0)
        {
            StopSmoothWheelScroll();
            return;
        }

        var current = WheelScroller.VerticalOffset;
        var startingTarget = _smoothWheelAnimationActive
            ? _smoothWheelTargetOffset
            : current;
        _smoothWheelTargetOffset = Math.Clamp(startingTarget - delta, 0, maximum);

        if (!SystemParameters.ClientAreaAnimation)
        {
            StopSmoothWheelScroll();
            WheelScroller.ScrollToVerticalOffset(_smoothWheelTargetOffset);
            WheelScroller.UpdateLayout();
            return;
        }

        if (_smoothWheelAnimationActive || _smoothWheelTargetOffset == current)
            return;

        _smoothWheelAnimationActive = true;
        _smoothWheelFrameClock.Restart();
        CompositionTarget.Rendering += OnSmoothWheelRenderFrame;
    }

    private void OnSmoothWheelRenderFrame(object? sender, EventArgs e)
    {
        if (!_smoothWheelAnimationActive)
            return;

        var dtMs = Math.Clamp(_smoothWheelFrameClock.Elapsed.TotalMilliseconds, 1, 40);
        _smoothWheelFrameClock.Restart();
        var current = WheelScroller.VerticalOffset;
        var target = Math.Clamp(_smoothWheelTargetOffset, 0, WheelScroller.ScrollableHeight);
        _smoothWheelTargetOffset = target;
        var alpha = 1 - Math.Exp(-dtMs / 44);
        var remaining = target - current;
        var next = current + (remaining * alpha);
        if (Math.Abs(target - next) <= 0.35)
        {
            next = target;
            StopSmoothWheelScroll();
        }
        WheelScroller.ScrollToVerticalOffset(next);
    }

    private void StopSmoothWheelScroll()
    {
        if (!_smoothWheelAnimationActive)
            return;
        CompositionTarget.Rendering -= OnSmoothWheelRenderFrame;
        _smoothWheelAnimationActive = false;
        _smoothWheelFrameClock.Reset();
    }

    private void ResetSmoothWheelScroll()
    {
        StopSmoothWheelScroll();
        _smoothWheelTargetOffset = 0;
        WheelScroller.ScrollToVerticalOffset(0);
    }

    private void OnLauncherMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        if (LauncherScroller.ScrollableWidth <= 0)
            return;
        LauncherScroller.ScrollToHorizontalOffset(
            LauncherScroller.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private nint WndProc(
        nint hwnd,
        int message,
        nint wParam,
        nint lParam,
        ref bool handled)
    {
        if (message != WmNcHitTest)
            return 0;
        var packed = lParam.ToInt64();
        var point = PointFromScreen(new Point(
            (short)(packed & 0xFFFF),
            (short)((packed >> 16) & 0xFFFF)));
        if (point.X < 0 ||
            point.Y < 0 ||
            point.X >= ActualWidth ||
            point.Y >= ActualHeight)
        {
            return 0;
        }
        var hit = InputHitTest(point) as DependencyObject;
        if (hit is null ||
            ReferenceEquals(hit, this) ||
            ReferenceEquals(hit, WindowSurface) ||
            ReferenceEquals(hit, GlowLayer) ||
            ReferenceEquals(hit, WheelFanLayer) ||
            ReferenceEquals(hit, MenuRoot) ||
            ReferenceEquals(hit, MenuCanvas))
        {
            handled = true;
            return new nint(HtTransparent);
        }
        return 0;
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_taskMenuOpen || !_autoHideOnDeactivate)
            return;
        CancelQueuedEntranceAnimation();
        HideAnimated();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelQueuedEntranceAnimation();
            HideAnimated();
            e.Handled = true;
        }
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke();

    private void OnInputLockClick(object sender, RoutedEventArgs e) =>
        InputLockToggleRequested?.Invoke();

    private void OnAiClick(object sender, RoutedEventArgs e) =>
        AiRequested?.Invoke();

    private void OnAssistantClick(object sender, RoutedEventArgs e) => AssistantRequested?.Invoke();

    private void OnNotesClick(object sender, RoutedEventArgs e) =>
        NotesRequested?.Invoke();

    private void OnRegionCaptureClick(object sender, RoutedEventArgs e) =>
        CaptureRequested?.Invoke(FloatDesk.Core.Models.CaptureMode.Region);

    private void OnWindowCaptureClick(object sender, RoutedEventArgs e) =>
        CaptureRequested?.Invoke(FloatDesk.Core.Models.CaptureMode.ActiveWindow);

    private void OnMonitorCaptureClick(object sender, RoutedEventArgs e) =>
        CaptureRequested?.Invoke(FloatDesk.Core.Models.CaptureMode.CurrentMonitor);

    private void OnTranslateSelectionClick(
        object sender,
        RoutedEventArgs e) =>
        TranslateSelectionRequested?.Invoke();

    private void OnTranslateRegionClick(
        object sender,
        RoutedEventArgs e) =>
        TranslateRegionRequested?.Invoke();

    private void OnTranslateSubtitlesClick(
        object sender,
        RoutedEventArgs e) =>
        TranslateSubtitlesRequested?.Invoke();

    private void OnExtractRegionTextClick(object sender, RoutedEventArgs e) =>
        ExtractRegionTextRequested?.Invoke();

    private void OnDesktopSessionsClick(
        object sender,
        RoutedEventArgs e) =>
        DesktopSessionsRequested?.Invoke();

    private void OnRunDesktopTaskClick(
        object sender,
        RoutedEventArgs e)
    {
        if (_desktopSessionTasks.Length == 0)
        {
            DesktopSessionsRequested?.Invoke();
            return;
        }

        if (_desktopSessionTasks.Length == 1)
        {
            DesktopTaskRequested?.Invoke(
                _desktopSessionTasks[0].Id);
            return;
        }

        var menu = new ContextMenu
        {
            Placement = PlacementMode.Bottom,
            PlacementTarget = RunDesktopTaskButton,
            Background = (Brush)FindResource("MenuDockGlassBrush"),
            BorderBrush = (Brush)FindResource("MenuStrongBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5)
        };
        foreach (var task in _desktopSessionTasks)
        {
            var item = new MenuItem
            {
                Header = task.Name,
                Tag = task.Id,
                Foreground = (Brush)FindResource("MenuStrongBrush"),
                Padding = new Thickness(12, 7, 12, 7)
            };
            item.Click += (_, _) =>
            {
                menu.IsOpen = false;
                DesktopTaskRequested?.Invoke(task.Id);
            };
            menu.Items.Add(item);
        }

        menu.Opened += (_, _) => _taskMenuOpen = true;
        menu.Closed += (_, _) =>
        {
            _taskMenuOpen = false;
            if (_panelOpen)
                Activate();
        };
        menu.IsOpen = true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(
        System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        int flags);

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
