using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

/// <summary>
/// The name capsule to the right of a wheel icon. Adapts across <see cref="WheelRowStyle.UnifiedPill"/>
/// (frameless text inside the shared pill shell), <see cref="WheelRowStyle.RefinedDual"/> (soft frosted
/// full pill without harsh sheen or outline) and <see cref="WheelRowStyle.ClassicGlass"/>.
/// </summary>
public sealed class WheelLabelPill : Grid
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text),
            typeof(string),
            typeof(WheelLabelPill),
            new FrameworkPropertyMetadata(string.Empty, OnTextChanged));

    private const double LabelBaseSize = 26;
    private const double LabelBaseFontSize = 12.5;
    private const double LabelBaseMaxWidth = 152;

    private static readonly DropShadowEffect ClassicPillShadow = CreateShadow(6, 1.5, 0.10);
    private static readonly Brush ClassicSheen = CreateSheen(0x66, 0x0F);
    private static readonly Brush RefinedSheen = CreateSheen(0x1C, 0x05);

    private readonly Border _glass;
    private readonly Grid _inner;
    private readonly Border _sheen;
    private readonly TextBlock _label;
    private readonly TextBlock _rowCode;
    private Brush? _restFill;
    private Brush? _hoverFill;
    private Brush? _restText;
    private Brush? _hoverText;
    private Brush? _restRowCode;

    public WheelLabelPill()
    {
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Effect = ClassicPillShadow;

        _label = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        _sheen = new Border
        {
            Background = ClassicSheen,
            IsHitTestVisible = false
        };

        _rowCode = new TextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 13, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _inner = new Grid();
        _inner.Children.Add(_sheen);
        _inner.Children.Add(_label);

        _glass = new Border
        {
            BorderThickness = new Thickness(1),
            Child = _inner
        };
        _glass.SetResourceReference(Border.BorderBrushProperty, "MenuPillBorderBrush");

        Children.Add(_glass);
        Apply(WheelPillAppearance.Default);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    internal void SetEndfieldRowCode(string? code)
    {
        var visible = !string.IsNullOrEmpty(code);
        _rowCode.Text = code ?? string.Empty;
        _rowCode.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (visible)
        {
            if (!_inner.Children.Contains(_rowCode))
                _inner.Children.Add(_rowCode);
        }
        else if (_inner.Children.Contains(_rowCode))
        {
            _inner.Children.Remove(_rowCode);
        }
    }

    public void Apply(WheelPillAppearance appearance) =>
        Apply(appearance, WheelRowStyle.ClassicGlass, dark: false);

    public void Apply(WheelPillAppearance appearance, WheelRowStyle rowStyle, bool dark, bool endfield = false)
    {
        var scale = double.IsFinite(appearance.Scale)
            ? Math.Clamp(appearance.Scale, 0.5, 2)
            : 1;

        _glass.Visibility = appearance.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
        HorizontalAlignment = endfield ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        _label.FontWeight = endfield ? FontWeights.Bold : FontWeights.SemiBold;
        _glass.MaxWidth = LabelBaseMaxWidth * scale;
        _label.FontSize = LabelBaseFontSize * scale;
        _restText = Frozen(appearance.Text);
        _hoverText = endfield ? Frozen(Color.FromRgb(0x16, 0x17, 0x1A)) : null;
        _label.Foreground = _restText;
        _restRowCode = endfield ? Frozen(dark
            ? Color.FromArgb(0x70, 0xE8, 0xEC, 0xF2)
            : Color.FromArgb(0x73, 0x18, 0x1A, 0x1E)) : null;
        if (_restRowCode is not null)
            _rowCode.Foreground = _restRowCode;
        _restFill = null;
        _hoverFill = null;

        switch (rowStyle)
        {
            case WheelRowStyle.UnifiedPill:
                MinHeight = LabelBaseSize * scale;
                Margin = new Thickness(0);
                _glass.MaxWidth = endfield ? double.PositiveInfinity : WheelMetrics.RowWidth - WheelMetrics.IconColumnWidth - 6;
                _glass.CornerRadius = new CornerRadius(14 * scale);
                _glass.Background = Brushes.Transparent;
                _glass.BorderBrush = Brushes.Transparent;
                _glass.BorderThickness = new Thickness(0);
                _sheen.Visibility = Visibility.Collapsed;
                _label.Margin = endfield ? new Thickness(0, 0, 32, 0) : new Thickness(2, 0, 12, 0);
                Effect = null;
                break;

            case WheelRowStyle.RefinedDual:
                var alphaRatio = appearance.AlphaRatio;
                MinHeight = (LabelBaseSize + 2) * scale;
                Margin = new Thickness(4, 0, 0, 0);
                _glass.CornerRadius = new CornerRadius(14 * scale);
                _restFill = Frozen(appearance.Fill);
                _hoverFill = appearance.Visible ? Frozen(appearance.HoverFill) : null;
                _glass.Background = _restFill;
                var borderAlpha = (byte)Math.Round((dark ? 0x26 : 0xD4) * alphaRatio);
                _glass.BorderBrush = Frozen(Color.FromArgb(borderAlpha, 0xFF, 0xFF, 0xFF));
                _glass.BorderThickness = new Thickness(alphaRatio > 0 ? 0.75 : 0);
                _sheen.Visibility = alphaRatio > 0 ? Visibility.Visible : Visibility.Collapsed;
                _sheen.Opacity = alphaRatio;
                _sheen.Background = RefinedSheen;
                _sheen.CornerRadius = new CornerRadius(13 * scale);
                _sheen.Margin = new Thickness(0.75 * scale);
                _label.Margin = new Thickness(12 * scale, 0, 13 * scale, 0);
                Effect = alphaRatio > 0 ? CreateShadow(12, 3, 0.16 * alphaRatio) : null;
                break;

            default:
                MinHeight = LabelBaseSize * scale;
                Margin = new Thickness(6, 0, 0, 0);
                _glass.CornerRadius = new CornerRadius(12 * scale);
                _glass.Background = Frozen(appearance.Fill);
                _glass.SetResourceReference(Border.BorderBrushProperty, "MenuPillBorderBrush");
                _glass.BorderThickness = new Thickness(1);
                _sheen.Visibility = Visibility.Visible;
                _sheen.Opacity = 1;
                _sheen.Background = ClassicSheen;
                _sheen.CornerRadius = new CornerRadius(11 * scale);
                _sheen.Margin = new Thickness(1 * scale);
                _label.Margin = new Thickness(11 * scale, 0, 12 * scale, 0);
                Effect = ClassicPillShadow;
                break;
        }
    }

    public void SetHovered(bool hovered)
    {
        if (_hoverFill is not null)
            _glass.Background = hovered ? _hoverFill : _restFill;
        if (_hoverText is not null && _restText is not null)
            _label.Foreground = hovered ? _hoverText : _restText;
        if (_hoverText is not null && _restRowCode is not null)
            _rowCode.Foreground = hovered ? _hoverText : _restRowCode;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static void OnTextChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        if (source is WheelLabelPill pill)
            pill._label.Text = e.NewValue as string ?? string.Empty;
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

    private static LinearGradientBrush CreateSheen(byte topAlpha, byte midAlpha)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(midAlpha, 0xFF, 0xFF, 0xFF), 0.55));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }
}
