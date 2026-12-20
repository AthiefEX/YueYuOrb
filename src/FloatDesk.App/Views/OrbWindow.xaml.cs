using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Capture;
using FloatDesk.Windows.Windows;

namespace FloatDesk.App.Views;

public partial class OrbWindow : Window
{
    private const double OrbChromePadding = 20;
    private const double EndfieldDialScale = 1.56;
    private double _orbChromePadding = OrbChromePadding;
    private readonly DispatcherTimer _clockTimer = new();
    private readonly Action _openPanel;
    private readonly Action<bool>? _panelToggle;
    private readonly Func<bool>? _panelOpenState;
    private readonly Action<PixelRect> _positionChanged;
    private readonly Action _toggleVisibility;
    private readonly Action _exit;
    private readonly Action _settingsRequested;
    private readonly Action _aiRequested;
    private readonly Action _notesRequested;
    private readonly Action _captureRequested;
    private System.Windows.Controls.ContextMenu? _orbMenu;
    private readonly string _orbImagePath;
    private readonly Effect? _classicOrbEffect;
    private readonly Brush _cloudMoonOrbFill;
    private readonly Brush _cloudMoonEdgeFill;
    private readonly Brush _cloudMoonEdgeMarker;
    private readonly Brush _cloudMoonEdgeRim;
    private readonly Effect _cloudMoonEdgeEffect;
    private UiVisualStyle _uiStyle;
    private bool _endfieldTicksRunning;
    private static readonly Brush ClassicEmeraldOrbFill = CreateClassicEmeraldFill();
    private bool _orbHovered;
    private bool _panelOpenVisual;
    private DoubleAnimationUsingKeyFrames? _orbOpenPulse;
    private bool _isCrystalMode;
    private readonly OrbDragMotion _dragMotion = new();
    private AppSettings? _settings;
    private PixelRect? _pendingDragBounds;
    private bool _dragFrameSubscribed;
    private double _sizeDip = 56;
    private bool _snap = true;
    private bool _positionLocked;
    private bool _panelOpenAtPress;
    private OrbImageShape _imageShape;
    private byte[]? _imageBgra;
    private int _imagePixelWidth;
    private int _imagePixelHeight;
    private int _imageStride;

    public OrbWindow(
        Action openPanel,
        Action<PixelRect> positionChanged,
        Action settingsRequested,
        Action aiRequested,
        Action notesRequested,
        Action captureRequested,
        Action toggleVisibility,
        Action exit,
        string? orbImagePath = null,
        Action<bool>? panelToggle = null,
        Func<bool>? panelOpenState = null)
    {
        InitializeComponent();
        _classicOrbEffect = OrbCircle.Effect;
        _cloudMoonOrbFill = OrbCircle.Fill;
        _cloudMoonEdgeFill = EdgeStrip.Background;
        _cloudMoonEdgeMarker = EdgeStripMarker.Background;
        _cloudMoonEdgeRim = EdgeStrip.BorderBrush;
        _cloudMoonEdgeEffect = EdgeStrip.Effect;
        IsVisibleChanged += (_, _) => UpdateEndfieldTickAnimation();
        Closed += (_, _) => StopEndfieldTickAnimation();
        _openPanel = openPanel;
        _panelToggle = panelToggle;
        _panelOpenState = panelOpenState;
        _positionChanged = positionChanged;
        _toggleVisibility = toggleVisibility;
        _exit = exit;
        _settingsRequested = settingsRequested;
        _aiRequested = aiRequested;
        _notesRequested = notesRequested;
        _captureRequested = captureRequested;
        _orbImagePath = orbImagePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FloatDesk",
            "assets",
            "orb.png");
        OrbRoot.MouseLeftButtonDown += OnMouseLeftButtonDown;
        OrbRoot.MouseMove += OnMouseMove;
        OrbRoot.MouseLeftButtonUp += OnMouseLeftButtonUp;
        OrbRoot.MouseEnter += OnOrbMouseEnter;
        OrbRoot.MouseLeave += OnOrbMouseLeave;
        _clockTimer.Tick += (_, _) => RefreshClock();
        SourceInitialized += (_, _) =>
        {
            SetNonActivatingStyle();
            HwndSource.FromHwnd(
                new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        };
        RebuildContextMenu(OrbContextMenuSettings.All);
        InitializeEdgeCollapse();
        InitializeResourceUsage();
    }

    /// <summary>
    /// Rebuilds the orb's right-click menu. The window owns its own popup, so it has to pull in the
    /// glass menu styles itself: without them the menu fell back to the stock square Windows menu.
    /// </summary>
    private void RebuildContextMenu(OrbContextMenuSettings options)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative)
        });
        menu.SetResourceReference(FrameworkElement.StyleProperty, "OrbGlassMenuStyle");
        if (options.ShowQuickPanel)
            AddMenu(menu, "\uE71D", "打开快捷面板", _openPanel);
        if (options.ShowSettings)
            AddMenu(menu, "\uE713", "设置", _settingsRequested);
        if (options.ShowAiBrowser)
            AddMenu(menu, "\uE8BD", "悬浮浏览器", _aiRequested);
        if (options.ShowNotes)
            AddMenu(menu, "\uE70B", "记事本", _notesRequested);
        if (options.ShowCapture)
            AddMenu(menu, "\uE722", "框选截图", _captureRequested);
        var hasCommands = options.HasCommands || options.ShowSettings;
        if (options.ShowToggleVisibility)
        {
            if (hasCommands) menu.Items.Add(new System.Windows.Controls.Separator());
            AddMenu(menu, "\uE7B3", "隐藏悬浮球", _toggleVisibility);
        }
        if (hasCommands || options.ShowToggleVisibility) menu.Items.Add(new System.Windows.Controls.Separator());
        AddMenu(menu, "\uE7E8", "退出", _exit);
        _orbMenu = menu;
        OrbRoot.ContextMenu = menu;
        UsageRings.ContextMenu = menu;
    }

    public void ApplySettings(AppSettings settings)
    {
        if (_settings is null || _settings.OrbMenu != settings.OrbMenu)
            RebuildContextMenu(settings.OrbMenu);
        _settings = settings;
        _uiStyle = settings.General.UiStyle;
        _sizeDip = settings.Orb.SizeDip;
        _snap = settings.Orb.SnapToEdge;
        _positionLocked = settings.Orb.PositionLocked;
        var crystal = settings.Orb.DisplayMode == OrbDisplayMode.Crystal;
        _isCrystalMode = crystal;
        var cloudMoon = settings.Orb.AppearanceStyle == OrbAppearanceStyle.CloudMoon;
        var bitmap = TryLoadBitmap(_orbImagePath);
        var endfield = _uiStyle == UiVisualStyle.Endfield && !SystemParameters.HighContrast;
        var endfieldCore = endfield && bitmap is null;
        _imageShape = crystal || endfieldCore ? OrbImageShape.Circle : settings.Orb.ImageShape;
        var dialExtent = _sizeDip * (EndfieldDialScale - 1) / 2;
        _orbChromePadding = endfieldCore ? Math.Max(OrbChromePadding, Math.Ceiling(dialExtent)) : OrbChromePadding;
        OrbLayout.Margin = new Thickness(_orbChromePadding);
        Width = _sizeDip + (_orbChromePadding * 2);
        OrbRoot.Width = _sizeDip;
        OrbRoot.Height = _sizeDip;
        OrbVisualHost.Width = OrbVisualHost.Height = _sizeDip;
        Opacity = settings.Orb.Opacity;
        var imageInset = crystal && !endfieldCore ? _sizeDip * 0.035 : 0;
        var imageDiameter = _sizeDip - imageInset * 2;
        OrbImage.Margin = new Thickness(imageInset);
        OrbCircle.Margin = new Thickness(imageInset);
        OrbImage.UseLayoutRounding = !crystal;
        OrbCircle.UseLayoutRounding = !crystal;
        OrbCircle.Fill = crystal
            ? (Brush)FindResource(cloudMoon ? "CrystalCloudMoonFill" : "CrystalEmeraldFill")
            : (cloudMoon ? _cloudMoonOrbFill : ClassicEmeraldOrbFill);
        OrbCircle.Effect = crystal ? null : _classicOrbEffect;
        OrbRoot.Background = crystal ? Brushes.Transparent : null;
        CrystalSurface.Visibility = crystal ? Visibility.Visible : Visibility.Collapsed;
        OrbHoverRing.Visibility = crystal || endfieldCore ? Visibility.Collapsed : Visibility.Visible;
        if (crystal)
            OrbHoverRing.Opacity = 0;
        OrbRoot.Clip = crystal || endfieldCore
            ? new EllipseGeometry(new Point(_sizeDip / 2, _sizeDip / 2), _sizeDip / 2, _sizeDip / 2)
            : null;
        OrbImage.Clip = _imageShape == OrbImageShape.Circle
            ? new System.Windows.Media.EllipseGeometry(
                new System.Windows.Point(imageDiameter / 2, imageDiameter / 2),
                imageDiameter / 2,
                imageDiameter / 2)
            : null;
        var showClock = settings.Orb.ShowClock;
        try { ClockText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(settings.Orb.ClockColor)); }
        catch { ClockText.Foreground = Brushes.White; }
        if (endfieldCore)
        {
            EndfieldClockText.Foreground = ClockText.Foreground is SolidColorBrush brush && brush.Color != Colors.White
                ? brush
                : (Brush)FindResource("EndfieldClockInkBrush");
        }
        ClockBorder.Visibility = showClock && !endfieldCore
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (showClock)
        {
            RefreshClock(settings);
            ScheduleClockTick(settings);
        }
        else
        {
            _clockTimer.Stop();
        }

        if (endfieldCore)
        {
            OrbCircle.Fill = (Brush)FindResource("EndfieldOrbFill");
            OrbCircle.Effect = null;
            CrystalSurface.Visibility = Visibility.Collapsed;
        }
        EndfieldOrbSurface.Visibility = endfieldCore ? Visibility.Visible : Visibility.Collapsed;
        EndfieldOuterDial.Visibility = EndfieldOrbSurface.Visibility;
        EndfieldOuterDial.Width = EndfieldOuterDial.Height = _sizeDip * EndfieldDialScale;
        System.Windows.Controls.Canvas.SetLeft(EndfieldOuterDial, -dialExtent);
        System.Windows.Controls.Canvas.SetTop(EndfieldOuterDial, -dialExtent);
        EndfieldReadout.Visibility = EndfieldOrbSurface.Visibility;
        EndfieldClock.Visibility = showClock ? Visibility.Visible : Visibility.Collapsed;
        ApplyResourceUsage(settings.ResourceUsage, endfieldCore);
        EdgeStrip.Background = endfield ? (Brush)FindResource("EndfieldEdgeStripFill") : _cloudMoonEdgeFill;
        EdgeStripMarker.Background = endfield ? (Brush)FindResource("EndfieldEdgeMarkerBrush") : _cloudMoonEdgeMarker;
        EdgeStrip.Effect = endfield ? null : _cloudMoonEdgeEffect;
        EdgeStrip.BorderBrush = endfield ? Brushes.White : _cloudMoonEdgeRim;
        EdgeStripMarker.Width = endfield ? 2.5 : 2;
        EdgeStripMarker.Height = endfield ? 34 : double.NaN;
        EdgeStripMarker.CornerRadius = new CornerRadius(endfield ? 1.25 : 1);
        EdgeStripMarker.Margin = endfield ? new Thickness(0) : new Thickness(0, 14, 0, 14);
        EdgeStripMarker.VerticalAlignment = endfield ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        OrbImage.Source = bitmap;
        UsageLiquid.OpacityMask = _imageShape == OrbImageShape.Contour && bitmap is not null
            ? new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill } : null;
        OrbImage.Visibility = bitmap is null ? Visibility.Collapsed : Visibility.Visible;
        OrbCircle.Visibility = bitmap is null ? Visibility.Visible : Visibility.Collapsed;
        CloudMoonSurface.Visibility = bitmap is null && !endfieldCore && !showClock && cloudMoon
            ? Visibility.Visible
            : Visibility.Collapsed;
        ClockMoonAccent.Visibility = bitmap is null && !endfieldCore && showClock && cloudMoon
            ? Visibility.Visible
            : Visibility.Collapsed;
        FallbackText.Visibility = bitmap is null && !endfieldCore && !showClock && !cloudMoon
            ? Visibility.Visible
            : Visibility.Collapsed;
        CloudMoonSurface.Margin = new Thickness(imageInset);
        CloudMoonRim.Visibility = crystal ? Visibility.Collapsed : Visibility.Visible;
        CaptureAlpha(bitmap);
        UpdateOrbPresenceVisuals(animate: false);
        RestoreEdgeOrb(animate: false);
    }

    private void UpdateEndfieldTickAnimation()
    {
        var animate = EndfieldOuterDial.Visibility == Visibility.Visible &&
                      IsVisible && !_edgeCollapsed &&
                      SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        if (!animate)
        {
            StopEndfieldTickAnimation();
            return;
        }
        if (_endfieldTicksRunning)
            return;
        var angle = EndfieldTickRotation.Angle;
        EndfieldTickRotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(
            angle, angle + 360, new Duration(TimeSpan.FromSeconds(38)))
        {
            RepeatBehavior = RepeatBehavior.Forever
        });
        _endfieldTicksRunning = true;
    }

    private void StopEndfieldTickAnimation()
    {
        if (!_endfieldTicksRunning)
            return;
        var angle = EndfieldTickRotation.Angle % 360;
        EndfieldTickRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        EndfieldTickRotation.Angle = angle;
        _endfieldTicksRunning = false;
    }

    public void SetTimeFormat(AppSettings settings) => RefreshClock(settings);

    public void SetPosition(PixelRect bounds)
    {
        if (PresentationSource.FromVisual(this) is null)
            return;
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(
            handle,
            0,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            0x0004 | 0x0010);
    }

    public void ApplyOverlay(bool visible, bool topmost)
    {
        if (visible)
        {
            if (!IsVisible)
                Show();
            Topmost = topmost;
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowPos(
                handle,
                topmost ? new nint(-1) : new nint(-2),
                0,
                0,
                0,
                0,
                0x0001 | 0x0002 | 0x0010);
        }
        else
            Hide();
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CloseResourceDetails();
        _panelOpenAtPress = _panelOpenState?.Invoke() ?? false;
        if (GetCursorPos(out var cursor))
        {
            var handle = new WindowInteropHelper(this).Handle;
            var threshold = Math.Max(
                1,
                (int)Math.Round(
                    3 * DesktopGeometry.GetWindowDpiScale(handle)));
            _dragMotion.Begin(
                new PixelPoint(cursor.X, cursor.Y),
                GetPhysicalBounds(),
                threshold,
                canDrag: !_positionLocked);
        }
        else
        {
            _dragMotion.Reset();
        }
        OrbRoot.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!OrbRoot.IsMouseCaptured || _positionLocked)
            return;
        if (!GetCursorPos(out var cursor))
            return;
        var pointer = new PixelPoint(cursor.X, cursor.Y);
        if (!_dragMotion.TryUpdate(pointer, out var target))
        {
            return;
        }

        target = ConstrainToMonitor(target, pointer);
        if (!_dragFrameSubscribed)
            BeginDragVisuals();
        QueueDragPosition(target);
        e.Handled = true;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!OrbRoot.IsMouseCaptured)
            return;
        PixelPoint? releasePointer = null;
        if (GetCursorPos(out var cursor))
        {
            releasePointer = new PixelPoint(cursor.X, cursor.Y);
            if (_dragMotion.TryUpdate(releasePointer.Value, out var finalTarget))
                _pendingDragBounds = ConstrainToMonitor(
                    finalTarget,
                    releasePointer.Value);
        }
        FlushPendingDragMove();
        var wasDragging = _dragMotion.IsDragging;
        OrbRoot.ReleaseMouseCapture();
        EndDragVisuals();
        _dragMotion.Reset();
        _pendingDragBounds = null;
        if (wasDragging)
        {
            if (releasePointer is { } pointer)
            {
                var bounds = GetPhysicalBounds();
                var constrained = ConstrainToMonitor(bounds, pointer);
                if (constrained != bounds)
                    SetPosition(constrained);
            }
            _positionChanged(GetPhysicalBounds());
        }
        else
        {
            if (_panelToggle is null)
                _openPanel();
            else
                _panelToggle(_panelOpenAtPress);
        }
        e.Handled = true;
    }

    private void QueueDragPosition(PixelRect target)
    {
        _pendingDragBounds = target;
        if (_dragFrameSubscribed)
            return;
        CompositionTarget.Rendering += OnDragRenderFrame;
        _dragFrameSubscribed = true;
    }

    private void OnDragRenderFrame(object? sender, EventArgs e) =>
        FlushPendingDragMove();

    private void FlushPendingDragMove()
    {
        if (_pendingDragBounds is not { } target)
            return;
        _pendingDragBounds = null;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0)
            return;
        SetWindowPos(
            handle,
            0,
            target.Left,
            target.Top,
            0,
            0,
            0x0001 | 0x0004 | 0x0010);
    }

    private void BeginDragVisuals()
    {
        _orbOpenPulse = null;
        OrbDragScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            ScaleAnimation(1.045, 90));
        OrbDragScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            ScaleAnimation(1.045, 90));
    }

    public void SetPanelOpenVisual(bool open)
    {
        if (_panelOpenVisual == open)
            return;
        _panelOpenVisual = open;
        UpdateOrbPresenceVisuals(animate: true, pulseOnOpen: open);
    }

    private void OnOrbMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _orbHovered = true;
        UpdateOrbPresenceVisuals(animate: true);
    }

    private void OnOrbMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _orbHovered = false;
        UpdateOrbPresenceVisuals(animate: true);
    }

    private double OrbRestingScale => _orbHovered && !_edgeCollapsed ? 1.045 : 1.0;

    private void UpdateOrbPresenceVisuals(bool animate, bool pulseOnOpen = false)
    {
        var showRing = !_isCrystalMode && !_edgeCollapsed && (_panelOpenVisual || _orbHovered);
        var targetRingOpacity = showRing ? (_panelOpenVisual ? 0.78 : 0.56) : 0;

        if (animate && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
        {
            OrbHoverRing.BeginAnimation(OpacityProperty, ScaleAnimation(targetRingOpacity, 160));
            if (_dragMotion.IsDragging)
                return;
            if (pulseOnOpen && !_edgeCollapsed)
                BeginOrbOpenPulse(OrbRestingScale);
            else if (_orbOpenPulse is null || !_panelOpenVisual || _edgeCollapsed)
            {
                _orbOpenPulse = null;
                OrbDragScale.BeginAnimation(ScaleTransform.ScaleXProperty, ScaleAnimation(OrbRestingScale, 150));
                OrbDragScale.BeginAnimation(ScaleTransform.ScaleYProperty, ScaleAnimation(OrbRestingScale, 150));
            }
        }
        else
        {
            OrbHoverRing.BeginAnimation(OpacityProperty, null);
            OrbHoverRing.Opacity = targetRingOpacity;
            if (!_dragMotion.IsDragging)
            {
                _orbOpenPulse = null;
                SetOrbScale(OrbRestingScale);
            }
        }
    }

    private void BeginOrbOpenPulse(double targetScale)
    {
        var pulse = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(210) };
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        pulse.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.925, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(55)), ease));
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.048, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(135)), ease));
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(targetScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210)), ease));
        _orbOpenPulse = pulse;
        pulse.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_orbOpenPulse, pulse))
                return;
            _orbOpenPulse = null;
            if (OrbRestingScale == targetScale)
                SetOrbScale(targetScale);
            else
                UpdateOrbPresenceVisuals(animate: true);
        };
        OrbDragScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        OrbDragScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
    }

    private void SetOrbScale(double scale)
    {
        OrbDragScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        OrbDragScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        OrbDragScale.ScaleX = OrbDragScale.ScaleY = scale;
    }

    private static RadialGradientBrush CreateClassicEmeraldFill()
    {
        var brush = new RadialGradientBrush { GradientOrigin = new Point(0.32, 0.24) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x59, 0xC4, 0xA6), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x6C, 0x5B), 0.72));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x0F, 0x51, 0x44), 1));
        brush.Freeze();
        return brush;
    }

    private void EndDragVisuals()
    {
        _orbOpenPulse = null;
        _pendingDragBounds = null;
        if (_dragFrameSubscribed)
        {
            CompositionTarget.Rendering -= OnDragRenderFrame;
            _dragFrameSubscribed = false;
        }
        var targetScale = _orbHovered ? 1.045 : 1.0;
        OrbDragScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            ScaleAnimation(targetScale, 150));
        OrbDragScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            ScaleAnimation(targetScale, 150));
    }

    private static DoubleAnimation ScaleAnimation(
        double to,
        int durationMilliseconds) =>
        new()
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(durationMilliseconds),
            EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            }
        };

    private PixelRect ConstrainToMonitor(PixelRect bounds, PixelPoint pointer)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var monitor = DisplayTopology.FromPoint(pointer)
            ?? DisplayTopology.FromWindow(handle);
        if (monitor is null)
            return bounds;
        var scale = DesktopGeometry.GetWindowDpiScale(
            handle);
        var threshold = _snap
            ? Math.Max(1, (int)Math.Round(16 * scale))
            : 0;
        return OrbPlacement.SnapToWorkArea(
            bounds,
            monitor.WorkArea,
            threshold);
    }

    private void RefreshClock(AppSettings? settings = null)
    {
        settings ??= _settings;
        var current = DateTime.Now;
        var use24 = settings?.Orb.Clock24Hour ?? true;
        var seconds = settings?.Orb.ShowSeconds ?? false;
        ClockText.Text = current.ToString(
            use24
                ? seconds ? "HH:mm:ss" : "HH:mm"
                : seconds ? "h:mm:ss tt" : "h:mm tt",
            System.Globalization.CultureInfo.CurrentCulture);
        if (settings is not null)
            ScheduleClockTick(settings);
    }

    private static BitmapImage? TryLoadBitmap(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.CreateOptions =
                BitmapCreateOptions.PreservePixelFormat |
                BitmapCreateOptions.IgnoreImageCache;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private void SetNonActivatingStyle()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(handle, -20).ToInt64();
        SetWindowLongPtr(
            handle,
            -20,
            new nint(style | 0x00000080L | 0x08000000L));
    }

    private nint WndProc(
        nint hwnd,
        int message,
        nint wParam,
        nint lParam,
        ref bool handled)
    {
        if (message != 0x0084)
            return 0;
        if (!IsTransparentPixel())
            return 0;
        handled = true;
        return new nint(-1);
    }

    private bool IsTransparentPixel()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (!GetCursorPos(out var cursor) ||
            !GetWindowRect(handle, out var window))
        {
            return false;
        }
        var scale = DesktopGeometry.GetWindowDpiScale(handle);
        if (_edgeCollapsed)
            return !IsInsideEdgeStrip(cursor.X, cursor.Y, new PixelRect(window.Left, window.Top,
                window.Right - window.Left, window.Bottom - window.Top), scale);
        var margin = _orbChromePadding * scale;
        var orbLeft = window.Left + margin;
        var orbTop = window.Top + margin;
        return IsTransparentOrbPoint(new Point(
            (cursor.X - orbLeft) / scale,
            (cursor.Y - orbTop) / scale));
    }

    internal bool IsTransparentOrbPoint(Point point)
    {
        var orbSize = _sizeDip;
        var x = point.X;
        var y = point.Y;
        if (_settings?.ResourceUsage.RingsEnabled == true)
        {
            var distance = Math.Sqrt(Math.Pow(x - orbSize / 2, 2) + Math.Pow(y - orbSize / 2, 2));
            var thickness = ResourceUsageGeometry.ThicknessPercent(_settings.ResourceUsage.RingThicknessPercent);
            if (Math.Abs(distance - ResourceUsageGeometry.RingRadius(orbSize, thickness, UsageRings.IsEndfield)) <= orbSize * (thickness / 200 + .005))
                return false;
        }
        if (x < 0 || y < 0 || x >= orbSize || y >= orbSize)
            return true;
        if (_imageShape == OrbImageShape.Circle)
        {
            var dx = x - orbSize / 2;
            var dy = y - orbSize / 2;
            return dx * dx + dy * dy > Math.Pow(orbSize / 2, 2);
        }
        if (_imageBgra is null ||
            _imageStride <= 0 ||
            _imagePixelWidth <= 0 ||
            _imagePixelHeight <= 0)
        {
            return false;
        }
        var imageScale = Math.Max(
            orbSize / _imagePixelWidth,
            orbSize / _imagePixelHeight);
        var displayWidth = _imagePixelWidth * imageScale;
        var displayHeight = _imagePixelHeight * imageScale;
        var offsetX = (displayWidth - orbSize) / 2;
        var offsetY = (displayHeight - orbSize) / 2;
        var imageX = (int)Math.Floor((x + offsetX) / imageScale);
        var imageY = (int)Math.Floor((y + offsetY) / imageScale);
        if (imageX < 0 ||
            imageY < 0 ||
            imageX >= _imagePixelWidth ||
            imageY >= _imagePixelHeight)
        {
            return true;
        }
        return _imageBgra[imageY * _imageStride + imageX * 4 + 3] < 16;
    }

    private void CaptureAlpha(BitmapSource? bitmap)
    {
        _imageBgra = null;
        if (bitmap is null)
            return;
        try
        {
            BitmapSource source = bitmap.Format == PixelFormats.Bgra32
                ? bitmap
                : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            _imageStride = checked(source.PixelWidth * 4);
            _imageBgra = new byte[checked(_imageStride * source.PixelHeight)];
            source.CopyPixels(_imageBgra, _imageStride, 0);
            _imagePixelWidth = source.PixelWidth;
            _imagePixelHeight = source.PixelHeight;
        }
        catch
        {
            _imageBgra = null;
        }
    }

    private void ScheduleClockTick(AppSettings settings)
    {
        _clockTimer.Stop();
        if (!settings.Orb.ShowClock)
            return;
        if (settings.Orb.ShowSeconds)
        {
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
        }
        else
        {
            var now = DateTime.Now;
            var secondsToNextMinute = 60 - now.Second + now.Millisecond / 1000.0;
            _clockTimer.Interval = TimeSpan.FromSeconds(
                Math.Max(1, secondsToNextMinute));
        }
        _clockTimer.Start();
    }

    private static void AddMenu(
        System.Windows.Controls.ContextMenu menu,
        string glyph,
        string text,
        Action action)
    {
        var header = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal
        };
        var icon = new System.Windows.Controls.TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 13,
            Width = 20,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetResourceReference(FrameworkElement.StyleProperty, "OrbGlassMenuIconStyle");
        var label = new System.Windows.Controls.TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(icon);
        header.Children.Add(label);
        var item = new System.Windows.Controls.MenuItem { Header = header };
        item.SetResourceReference(FrameworkElement.StyleProperty, "OrbGlassMenuItemStyle");
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);

    private PixelRect GetPhysicalBounds()
    {
        var handle = new WindowInteropHelper(this).Handle;
        return GetWindowRect(handle, out var rect)
            ? new PixelRect(
                rect.Left,
                rect.Top,
                Math.Max(1, rect.Right - rect.Left),
                Math.Max(1, rect.Bottom - rect.Top))
            : new PixelRect(
                (int)Math.Round(Left),
                (int)Math.Round(Top),
                Math.Max(1, (int)Math.Round(ActualWidth)),
                Math.Max(1, (int)Math.Round(ActualHeight)));
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        int flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hwnd, out WindowRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        internal int X;
        internal int Y;
    }
}
