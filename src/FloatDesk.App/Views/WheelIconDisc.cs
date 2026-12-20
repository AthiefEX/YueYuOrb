using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

/// <summary>
/// The circular badge the wheel uses for every row. Supports three user-selectable visual styles:
/// <see cref="WheelIconStyle.SatinMorandi"/> (soft satin gradient + delicate rim),
/// <see cref="WheelIconStyle.MinimalGlass"/> (uniform frosted glass disc + colored glyph), and
/// <see cref="WheelIconStyle.ClassicBead"/> (original glossy glass bead).
/// </summary>
public sealed class WheelIconDisc : Grid
{
    private const double DefaultUnifiedContentHeight = 40.5;

    public static readonly DependencyProperty BaseBrushProperty =
        DependencyProperty.Register(
            nameof(BaseBrush),
            typeof(Brush),
            typeof(WheelIconDisc),
            new FrameworkPropertyMetadata(null, OnBaseBrushChanged));

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(
            nameof(Glyph),
            typeof(string),
            typeof(WheelIconDisc),
            new FrameworkPropertyMetadata(string.Empty, OnGlyphChanged));

    public static readonly DependencyProperty GlyphSizeProperty =
        DependencyProperty.Register(
            nameof(GlyphSize),
            typeof(double),
            typeof(WheelIconDisc),
            new FrameworkPropertyMetadata(19d, OnGlyphChanged));

    public static readonly DependencyProperty IconContentProperty =
        DependencyProperty.Register(
            nameof(IconContent),
            typeof(UIElement),
            typeof(WheelIconDisc),
            new FrameworkPropertyMetadata(null, OnIconContentChanged));

    public static readonly DependencyProperty DiameterProperty =
        DependencyProperty.Register(
            nameof(Diameter),
            typeof(double),
            typeof(WheelIconDisc),
            new FrameworkPropertyMetadata(42d, OnDiameterChanged));

    private static readonly DropShadowEffect ClassicShadow = CreateShadow(9, 2, 0.30);
    private static readonly DropShadowEffect SatinShadow = CreateShadow(11, 3, 0.22);
    private static readonly Brush FallbackBase = CreateFallbackBase();
    private static readonly Brush Terminator = CreateTerminator();
    private static readonly Brush ClassicCap = CreateClassicCap();
    private static readonly Brush SatinSheen = CreateSatinSheen();
    private static readonly Brush Specular = CreateSpecular();
    private static readonly Brush ClassicRimStroke = CreateClassicRim();
    private static readonly Brush SatinRimStroke = CreateSatinRim();
    private readonly Ellipse _base;
    private readonly Border _endfieldBadge;
    private readonly Grid _contentHost;
    private readonly Viewbox _appIcon;
    private readonly TextBlock _glyph;
    private readonly Ellipse _terminator;
    private readonly Ellipse _cap;
    private readonly Ellipse _specular;
    private readonly Ellipse _rim;

    private static readonly Brush EndfieldLightInk = FrozenBrush(EndfieldWheelShell.LightInk);
    private static readonly Brush EndfieldDarkInk = FrozenBrush(EndfieldWheelShell.DarkInk);
    private static readonly Brush EndfieldDarkBadge = FrozenBrush(Color.FromArgb(0xF2, 0x16, 0x19, 0x1F));
    private static readonly Brush EndfieldLightBadge = FrozenBrush(Color.FromArgb(0xF2, 0xE9, 0xED, 0xF2));
    private static readonly Brush EndfieldAppTray = FrozenBrush(Color.FromArgb(0xEB, 0xEE, 0xF2, 0xF6));
    private static readonly Brush EndfieldDarkAppTray = FrozenBrush(Color.FromArgb(0x24, 0xE8, 0xEC, 0xF2));
    private static readonly Brush EndfieldTrayBorder = FrozenBrush(Color.FromArgb(0x33, 0x1D, 0x21, 0x28));
    private static readonly Brush EndfieldDarkBadgeBorder = FrozenBrush(Color.FromArgb(0x38, 0xE8, 0xEC, 0xF2));
    private static readonly Brush EndfieldIconAccent = FrozenBrush(Color.FromRgb(0xF4, 0xDF, 0x83));
    private static readonly Brush EndfieldLightHoverBorder = FrozenBrush(Color.FromRgb(0xC4, 0xA9, 0x4B));
    private static readonly Brush EndfieldHoverBadge = FrozenBrush(Color.FromRgb(0xFD, 0xF7, 0xD6));
    private bool _endfield;
    private bool _endfieldHovered;
    private WheelIconStyle _iconStyle = WheelIconStyle.SatinMorandi;
    private bool _dark = true;
    private double? _unifiedContentHeight;
    private bool IsNestedInPill => _unifiedContentHeight.HasValue;
    private Color _pillFill = WheelPillAppearance.Default.Fill;
    private Brush? _satinSurfaceOverride;
    private Color? _minimalGlyphColorOverride;

    public WheelIconDisc()
    {
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        IsHitTestVisible = false;

        _base = new Ellipse { Fill = FallbackBase };
        _endfieldBadge = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
        _glyph = new TextBlock
        {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 19,
            Text = string.Empty
        };
        _contentHost = new Grid();
        _contentHost.Children.Add(_glyph);
        _appIcon = new Viewbox
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = Stretch.None,
            StretchDirection = StretchDirection.DownOnly
        };
        _terminator = new Ellipse { Fill = Terminator };
        _cap = new Ellipse { Fill = ClassicCap };
        _specular = new Ellipse
        {
            Fill = Specular,
            Width = 13,
            Height = 8.5,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6.5, 4.5, 0, 0)
        };
        _rim = new Ellipse
        {
            Stroke = ClassicRimStroke,
            StrokeThickness = 1,
            Margin = new Thickness(0.5)
        };

        Children.Add(_base);
        Children.Add(_contentHost);
        Children.Add(_terminator);
        Children.Add(_cap);
        Children.Add(_specular);
        Children.Add(_rim);
        SetZIndex(_endfieldBadge, -1);

        UpdateDiscLayout();
        ApplyVisualAppearance();
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public Brush? BaseBrush
    {
        get => (Brush?)GetValue(BaseBrushProperty);
        set => SetValue(BaseBrushProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public double GlyphSize
    {
        get => (double)GetValue(GlyphSizeProperty);
        set => SetValue(GlyphSizeProperty, value);
    }

    public UIElement? IconContent
    {
        get => (UIElement?)GetValue(IconContentProperty);
        set => SetValue(IconContentProperty, value);
    }

    public double Diameter
    {
        get => (double)GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    /// <summary>
    /// Updates the disc surface treatment without mutating <see cref="BaseBrush"/>, preserving the
    /// semantic resource binding on each action button.
    /// </summary>
    internal void ApplyStyle(
        WheelIconStyle iconStyle,
        bool dark,
        Color pillFill,
        double? unifiedContentHeight,
        Brush satinSurface,
        Color minimalGlyphColor,
        bool endfield = false)
    {
        _iconStyle = iconStyle;
        _endfield = endfield;
        _endfieldHovered = false;
        _dark = dark;
        _pillFill = pillFill;
        _unifiedContentHeight = unifiedContentHeight;
        _satinSurfaceOverride = satinSurface;
        _minimalGlyphColorOverride = minimalGlyphColor;
        UpdateDiscLayout();
        ApplyVisualAppearance();
    }

    internal void SetHovered(bool hovered)
    {
        _endfieldHovered = hovered;
        if (_endfield)
            ApplyVisualAppearance();
    }

    private static void OnBaseBrushChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is WheelIconDisc disc)
            disc.ApplyVisualAppearance();
    }

    private static void OnGlyphChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not WheelIconDisc disc)
            return;
        disc._glyph.Text = disc.Glyph;
        disc._glyph.FontSize = disc.EffectiveGlyphSize();
        disc._glyph.Visibility = string.IsNullOrEmpty(disc.Glyph)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private static void OnIconContentChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is not WheelIconDisc disc)
            return;
        disc._contentHost.Children.Clear();
        disc._appIcon.Child = e.NewValue as UIElement;
        disc._contentHost.Children.Add(disc._appIcon.Child is null ? disc._glyph : disc._appIcon);
        if (disc._endfield)
            disc.ApplyVisualAppearance();
    }

    private static void OnDiameterChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is WheelIconDisc disc)
            disc.UpdateDiscLayout();
    }

    private double EffectiveGlyphSize() => _endfield ? 15 : _unifiedContentHeight is { } contentHeight
        ? Math.Max(12, (GlyphSize - 2.5) * contentHeight / DefaultUnifiedContentHeight)
        : GlyphSize;

    private void UpdateDiscLayout()
    {
        Width = Height = _endfield ? 26 : Diameter >= 8 && double.IsFinite(Diameter) ? Diameter : 42;
        if (_endfield)
        {
            _contentHost.Margin = new Thickness(0);
            _contentHost.Clip = null;
            _appIcon.Stretch = Stretch.Uniform;
            _appIcon.Width = _appIcon.Height = 18;
            _glyph.FontSize = EffectiveGlyphSize();
            return;
        }
        var visualDiameter = Width;
        if (_unifiedContentHeight is { } contentHeight)
        {
            var insetWithinShell = Math.Clamp(2.75 - (contentHeight - DefaultUnifiedContentHeight) * .14, 1.6, 3.6);
            visualDiameter = Math.Clamp(contentHeight - 2 * insetWithinShell, 8, Width);
        }
        var inset = (Width - visualDiameter) / 2;
        var margin = new Thickness(inset);
        _base.Margin = margin;
        _contentHost.Margin = margin;
        _terminator.Margin = margin;
        _cap.Margin = margin;
        _rim.Margin = new Thickness(inset + 0.5);
        _specular.Margin = new Thickness(inset + 6.5, inset + 4.5, 0, 0);
        var radius = Math.Max(1, visualDiameter / 2 - 0.5);
        _contentHost.Clip = new EllipseGeometry(
            new Point(visualDiameter / 2, visualDiameter / 2),
            radius,
            radius);
        var minimalGlass = _iconStyle == WheelIconStyle.MinimalGlass;
        _appIcon.Stretch = minimalGlass ? Stretch.Uniform : Stretch.None;
        _appIcon.Width = _appIcon.Height = minimalGlass ? visualDiameter * 0.76 : double.NaN;
        _glyph.FontSize = EffectiveGlyphSize();
    }

    private void ApplyVisualAppearance()
    {
        _base.Visibility = _rim.Visibility = _endfield ? Visibility.Collapsed : Visibility.Visible;
        _endfieldBadge.Visibility = _endfield ? Visibility.Visible : Visibility.Collapsed;
        if (_endfield)
        {
            if (!Children.Contains(_endfieldBadge))
                Children.Insert(2, _endfieldBadge);
            var hasAppIcon = _appIcon.Child is not null;
            var useLightInk = !hasAppIcon && EndfieldWheelShell.UseLightInk(_pillFill, _dark);
            var useDarkAppTray = hasAppIcon && _dark && !_endfieldHovered;
            _endfieldBadge.Background = useDarkAppTray ? EndfieldDarkAppTray
                : hasAppIcon ? EndfieldAppTray
                : useLightInk ? EndfieldDarkBadge
                : _endfieldHovered ? EndfieldHoverBadge : EndfieldLightBadge;
            _endfieldBadge.BorderBrush = useDarkAppTray ? EndfieldDarkBadgeBorder : useLightInk
                ? (_endfieldHovered ? EndfieldIconAccent : EndfieldDarkBadgeBorder)
                : (_endfieldHovered ? EndfieldLightHoverBorder : EndfieldTrayBorder);
            _glyph.Foreground = useLightInk
                ? (_endfieldHovered ? EndfieldIconAccent : EndfieldLightInk)
                : EndfieldDarkInk;
            _terminator.Visibility = Visibility.Collapsed;
            _cap.Visibility = Visibility.Collapsed;
            _specular.Visibility = Visibility.Collapsed;
            Effect = null;
            return;
        }
        if (Children.Contains(_endfieldBadge))
            Children.Remove(_endfieldBadge);
        switch (_iconStyle)
        {
            case WheelIconStyle.SatinMorandi:
                _base.Fill = _satinSurfaceOverride ?? BaseBrush ?? FallbackBase;
                _glyph.Foreground = Brushes.White;
                _terminator.Visibility = Visibility.Collapsed;
                _specular.Visibility = Visibility.Collapsed;
                _cap.Visibility = Visibility.Visible;
                _cap.Fill = SatinSheen;
                _rim.Stroke = SatinRimStroke;
                _rim.StrokeThickness = 1;
                Effect = IsNestedInPill ? null : SatinShadow;
                break;

            case WheelIconStyle.MinimalGlass:
                var alphaRatio = _pillFill.A / 255.0;
                var tint = _dark ? Color.FromRgb(0x18, 0x24, 0x3A) : Color.FromRgb(0xE2, 0xEC, 0xFA);
                var fillAlpha = IsNestedInPill
                    ? (_dark ? 16 + 58 * alphaRatio : 32 + 100 * alphaRatio)
                    : 38 + 142 * alphaRatio;
                _base.Fill = FrozenBrush(BlendTint(tint, _pillFill, 0.55, fillAlpha));
                _glyph.Foreground = _minimalGlyphColorOverride is { } color
                    ? FrozenBrush(color)
                    : (_dark ? Brushes.White : FrozenBrush(Color.FromRgb(0x23, 0x3D, 0x62)));
                _terminator.Visibility = Visibility.Collapsed;
                _specular.Visibility = Visibility.Collapsed;
                _cap.Visibility = Visibility.Collapsed;
                var rimAlpha = _dark ? 16 + 42 * alphaRatio : 34 + 120 * alphaRatio;
                _rim.Stroke = FrozenBrush(BlendTint(Colors.White, _pillFill, 0.24, rimAlpha));
                _rim.StrokeThickness = 1;
                Effect = IsNestedInPill ? null : SatinShadow;
                break;

            default:
                _base.Fill = BaseBrush ?? FallbackBase;
                _glyph.Foreground = Brushes.White;
                _terminator.Visibility = Visibility.Visible;
                _specular.Visibility = Visibility.Visible;
                _cap.Visibility = Visibility.Visible;
                _cap.Fill = ClassicCap;
                _rim.Stroke = ClassicRimStroke;
                _rim.StrokeThickness = 1;
                Effect = IsNestedInPill ? null : ClassicShadow;
                break;
        }
    }

    private static Color BlendTint(Color color, Color tint, double amount, double alpha)
    {
        byte Blend(byte first, byte second) => (byte)Math.Round(first + (second - first) * amount);
        return Color.FromArgb((byte)Math.Round(alpha),
            Blend(color.R, tint.R), Blend(color.G, tint.G), Blend(color.B, tint.B));
    }

    private static SolidColorBrush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static DropShadowEffect CreateShadow(double blur, double depth, double opacity)
    {
        var shadow = new DropShadowEffect
        {
            BlurRadius = blur,
            ShadowDepth = depth,
            Direction = 270,
            Opacity = opacity,
            Color = Color.FromRgb(0x0A, 0x2A, 0x5C)
        };
        shadow.Freeze();
        return shadow;
    }

    private static RadialGradientBrush CreateFallbackBase()
    {
        var brush = new RadialGradientBrush(
            Color.FromRgb(0x8C, 0x9A, 0xAD),
            Color.FromRgb(0x4E, 0x5C, 0x70))
        {
            GradientOrigin = new Point(0.3, 0.22)
        };
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateTerminator()
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.6, 0.78),
            Center = new Point(0.6, 0.78),
            RadiusX = 0.82,
            RadiusY = 0.82
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.28));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0, 0x06, 0x14), 0.62));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x5E, 0, 0x06, 0x14), 1));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateClassicCap()
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.3, 0.15),
            Center = new Point(0.3, 0.15),
            RadiusX = 0.66,
            RadiusY = 0.58
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF), 0.42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.74));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreateSatinSheen()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.35, 0),
            EndPoint = new Point(0.65, 0.85)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateSpecular()
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.42, 0.36),
            Center = new Point(0.42, 0.36),
            RadiusX = 0.55,
            RadiusY = 0.55
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreateClassicRim()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.15, 0),
            EndPoint = new Point(0.85, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), 0.42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.7));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreateSatinRim()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.2, 0),
            EndPoint = new Point(0.8, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x62, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 0.48));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }
}
