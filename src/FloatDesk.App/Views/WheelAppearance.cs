using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

/// <summary>
/// Attached styling hooks used by <see cref="QuickPanelWindow"/>'s row button template so
/// UnifiedPill, RefinedDual and ClassicGlass share one structural Grid/WheelIconDisc/WheelLabelPill
/// tree while rendering distinct frosted shells and outward-push hover animations.
/// </summary>
public static class WheelRowChrome
{
    public static readonly DependencyProperty ShellBackgroundProperty =
        DependencyProperty.RegisterAttached(
            "ShellBackground",
            typeof(Brush),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty ShellHoverBackgroundProperty =
        DependencyProperty.RegisterAttached(
            "ShellHoverBackground",
            typeof(Brush),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty ShellBorderBrushProperty =
        DependencyProperty.RegisterAttached(
            "ShellBorderBrush",
            typeof(Brush),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty FrameBackgroundProperty =
        DependencyProperty.RegisterAttached(
            "FrameBackground", typeof(Brush), typeof(WheelRowChrome), new FrameworkPropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty FrameHoverBorderBrushProperty =
        DependencyProperty.RegisterAttached(
            "FrameHoverBorderBrush", typeof(Brush), typeof(WheelRowChrome), new FrameworkPropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty ShellBorderThicknessProperty =
        DependencyProperty.RegisterAttached(
            "ShellBorderThickness",
            typeof(Thickness),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(new Thickness(0)));

    public static readonly DependencyProperty ShellCornerRadiusProperty =
        DependencyProperty.RegisterAttached(
            "ShellCornerRadius",
            typeof(CornerRadius),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(new CornerRadius(22)));

    public static readonly DependencyProperty ShellHeightProperty =
        DependencyProperty.RegisterAttached(
            "ShellHeight",
            typeof(double),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(double.NaN));

    public static readonly DependencyProperty ShellEffectProperty =
        DependencyProperty.RegisterAttached(
            "ShellEffect",
            typeof(Effect),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty HoverScaleProperty =
        DependencyProperty.RegisterAttached(
            "HoverScale",
            typeof(double),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(1.038d));

    public static readonly DependencyProperty HoverShiftXProperty =
        DependencyProperty.RegisterAttached(
            "HoverShiftX",
            typeof(double),
            typeof(WheelRowChrome),
            new FrameworkPropertyMetadata(5d));

    public static Brush GetShellBackground(DependencyObject obj) => (Brush)obj.GetValue(ShellBackgroundProperty);
    public static void SetShellBackground(DependencyObject obj, Brush value) => obj.SetValue(ShellBackgroundProperty, value);

    public static Brush GetShellHoverBackground(DependencyObject obj) => (Brush)obj.GetValue(ShellHoverBackgroundProperty);
    public static void SetShellHoverBackground(DependencyObject obj, Brush value) => obj.SetValue(ShellHoverBackgroundProperty, value);

    public static Brush GetShellBorderBrush(DependencyObject obj) => (Brush)obj.GetValue(ShellBorderBrushProperty);
    public static void SetShellBorderBrush(DependencyObject obj, Brush value) => obj.SetValue(ShellBorderBrushProperty, value);

    public static Brush GetFrameBackground(DependencyObject obj) => (Brush)obj.GetValue(FrameBackgroundProperty);
    public static void SetFrameBackground(DependencyObject obj, Brush value) => obj.SetValue(FrameBackgroundProperty, value);

    public static Brush GetFrameHoverBorderBrush(DependencyObject obj) => (Brush)obj.GetValue(FrameHoverBorderBrushProperty);
    public static void SetFrameHoverBorderBrush(DependencyObject obj, Brush value) => obj.SetValue(FrameHoverBorderBrushProperty, value);

    public static Thickness GetShellBorderThickness(DependencyObject obj) => (Thickness)obj.GetValue(ShellBorderThicknessProperty);
    public static void SetShellBorderThickness(DependencyObject obj, Thickness value) => obj.SetValue(ShellBorderThicknessProperty, value);

    public static CornerRadius GetShellCornerRadius(DependencyObject obj) => (CornerRadius)obj.GetValue(ShellCornerRadiusProperty);
    public static void SetShellCornerRadius(DependencyObject obj, CornerRadius value) => obj.SetValue(ShellCornerRadiusProperty, value);

    public static double GetShellHeight(DependencyObject obj) => (double)obj.GetValue(ShellHeightProperty);
    public static void SetShellHeight(DependencyObject obj, double value) => obj.SetValue(ShellHeightProperty, value);

    public static Effect? GetShellEffect(DependencyObject obj) => (Effect?)obj.GetValue(ShellEffectProperty);
    public static void SetShellEffect(DependencyObject obj, Effect? value) => obj.SetValue(ShellEffectProperty, value);

    public static double GetHoverScale(DependencyObject obj) => (double)obj.GetValue(HoverScaleProperty);
    public static void SetHoverScale(DependencyObject obj, double value) => obj.SetValue(HoverScaleProperty, value);

    public static double GetHoverShiftX(DependencyObject obj) => (double)obj.GetValue(HoverShiftXProperty);
    public static void SetHoverShiftX(DependencyObject obj, double value) => obj.SetValue(HoverShiftXProperty, value);
}

/// <summary>
/// Size and colour of one name capsule, resolved from the settings for the theme in use. The panel
/// resolves one of these per <see cref="QuickPanelWindow.Apply"/> call and pushes it into every
/// capsule, so a capsule never has to know about settings or themes itself.
/// </summary>
public readonly record struct WheelPillAppearance(bool Visible, double Scale, Color Fill, Color Text)
{
    internal double AlphaRatio => Fill.A / 255.0;
    internal double UnifiedShellHeight => Math.Min(WheelMetrics.RowHeight - 1, 42 + 27 * (Scale - 1));

    internal Color HoverFill
    {
        get
        {
            const byte glintAlpha = 26;
            var baseAlpha = Fill.A * (1 - glintAlpha / 255.0);
            var alpha = glintAlpha + baseAlpha;
            byte Blend(byte channel) => (byte)Math.Round((255 * glintAlpha + channel * baseAlpha) / alpha);
            return Color.FromArgb((byte)Math.Round(alpha), Blend(Fill.R), Blend(Fill.G), Blend(Fill.B));
        }
    }

    public static WheelPillAppearance Default { get; } = new(
        true,
        1,
        Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF),
        Color.FromRgb(0x18, 0x34, 0x5B));

    /// <summary>The defaults below reproduce the theme brushes the capsules used before they became tunable.</summary>
    public static WheelPillAppearance From(WheelSettings settings, bool dark)
    {
        var scale = Math.Clamp(
            settings.LabelSizePercent,
            WheelSettings.MinimumLabelSizePercent,
            WheelSettings.MaximumLabelSizePercent) / 100.0;
        var requestedFill = Parse(
            dark ? settings.LabelColorDark : settings.LabelColorLight,
            dark ? Color.FromRgb(0x2A, 0x35, 0x41) : Colors.White);
        // Opacity is the master dial: the picker's own alpha still applies, so a half-transparent
        // colour at 50% opacity stays half of that instead of being overridden.
        var opacity = Math.Clamp(
            dark ? settings.LabelOpacityDark : settings.LabelOpacityLight,
            0,
            WheelSettings.MaximumLabelOpacityPercent);
        var fill = Color.FromArgb(
            // Away from zero: 70% of 255 is 178.5 and the old dark brush carried 0xB3 (179).
            (byte)Math.Round(requestedFill.A * opacity / 100.0, MidpointRounding.AwayFromZero),
            requestedFill.R,
            requestedFill.G,
            requestedFill.B);
        var text = Parse(
            dark ? settings.LabelTextColorDark : settings.LabelTextColorLight,
            dark ? Color.FromRgb(0xF4, 0xF8, 0xFF) : Color.FromRgb(0x18, 0x34, 0x5B));
        return new WheelPillAppearance(settings.ShowLabels, scale, fill, text);
    }

    public static Color Parse(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;
        try
        {
            return ColorConverter.ConvertFromString(value.Trim()) is Color color
                ? color
                : fallback;
        }
        catch (FormatException)
        {
            return fallback;
        }
        catch (NotSupportedException)
        {
            return fallback;
        }
    }
}

/// <summary>
/// The wheel's fixed geometry. The panel and the tests read the same numbers from here, so a change
/// to the drawer height or the arc cannot leave an assertion or a probe measuring the old layout.
/// </summary>
internal readonly record struct EndfieldWheelShell(
    Brush Fill, Brush HoverFill, Brush Frame, Brush Border, Brush HoverBorder, Color Ink)
{
    private static readonly WheelSettings Defaults = new();
    internal static readonly Color LightInk = Color.FromRgb(0xE8, 0xEC, 0xF2);
    internal static readonly Color DarkInk = Color.FromRgb(0x1D, 0x21, 0x28);

    internal static EndfieldWheelShell From(WheelSettings settings, WheelPillAppearance appearance, bool dark)
    {
        var defaultInk = WheelPillAppearance.Parse(
            dark ? Defaults.LabelTextColorDark : Defaults.LabelTextColorLight, Colors.Black);
        var (tint, customFill) = ResolveTint(settings, appearance, dark);
        var ink = appearance.Text != defaultInk
            ? appearance.Text
            : UseLightInk(tint, dark) ? LightInk : DarkInk;
        var top = customFill ? Opaque(tint) : dark
            ? Color.FromArgb(0xF0, 0x28, 0x2E, 0x38)
            : Color.FromArgb(0xF0, 0xF7, 0xF9, 0xFB);
        var bottom = customFill ? Opaque(tint) : dark
            ? Color.FromArgb(0xE8, 0x21, 0x26, 0x2F)
            : Color.FromArgb(0xEB, 0xE9, 0xED, 0xF2);
        var alpha = appearance.AlphaRatio;
        var nominal = (dark ? Defaults.LabelOpacityDark : Defaults.LabelOpacityLight) / 100d;
        var frameOpacity = Math.Min(1, alpha / nominal);
        var porcelainBoost = Math.Max(0, (alpha - nominal) / (1 - nominal));
        Color Porcelain(Color color) =>
            Color.FromArgb((byte)Math.Round(color.A + (255 - color.A) * porcelainBoost), color.R, color.G, color.B);

        return new(
            Gradient(Porcelain(top), Porcelain(bottom), customFill ? alpha : frameOpacity),
            Gradient(Color.FromRgb(0xF4, 0xE3, 0x38), Color.FromRgb(0xE5, 0xCE, 0x1C), 0.80 + 0.20 * frameOpacity),
            Solid(dark ? Color.FromArgb(0x0D, 255, 255, 255) : Color.FromArgb(0x0A, 0x18, 0x1A, 0x1E), frameOpacity),
            Solid(dark ? Color.FromArgb(0x33, 255, 255, 255) : Color.FromArgb(0x26, 0x18, 0x1A, 0x1E), frameOpacity),
            Solid(Color.FromRgb(0xEB, 0xD6, 0x38), frameOpacity),
            ink);
    }

    internal static (Color Tint, bool Custom) ResolveTint(WheelSettings settings, WheelPillAppearance appearance, bool dark)
    {
        var defaultFill = WheelPillAppearance.Parse(dark ? Defaults.LabelColorDark : Defaults.LabelColorLight, Colors.White);
        var requested = WheelPillAppearance.Parse(dark ? settings.LabelColorDark : settings.LabelColorLight, defaultFill);
        if (requested != defaultFill)
            return (appearance.Fill, true);

        var tint = dark ? Color.FromRgb(0x21, 0x26, 0x2F) : Color.FromRgb(0xEF, 0xF2, 0xF5);
        tint.A = appearance.Fill.A;
        return (tint, false);
    }

    internal static bool UseLightInk(Color tint, bool dark)
    {
        var alpha = tint.A / 255d;
        var luminance = (0.2126 * tint.ScR) + (0.7152 * tint.ScG) + (0.0722 * tint.ScB);
        return (alpha * luminance) + ((1 - alpha) * (dark ? 0.015 : 0.88)) < 0.18;
    }

    private static Color Opaque(Color color) => Color.FromRgb(color.R, color.G, color.B);

    private static SolidColorBrush Solid(Color color, double opacity)
    {
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Gradient(Color top, Color bottom, double opacity)
    {
        var brush = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(1, 1))
        {
            Opacity = opacity
        };
        brush.Freeze();
        return brush;
    }
}

public static class WheelMetrics
{
    public const double RowWidth = 196;
    public const double RowHeight = 48;
    internal const double IconColumnWidth = 50;
    public const double RowStep = 55;
    public const double ViewportWidth = 380;
    /// <summary>Vertical slack below the last row, in DIP, so a full drawer never clips it.</summary>
    public const double ViewportBleed = 10;
    public const double DefaultOrbGap = 22;
    /// <summary>
    /// The rail the rows ride on inside the drawer, before the arc bends them. The rows are centred in
    /// the drawer, which keeps the wheel the same distance from the sphere whichever side it opens on,
    /// and leaves the strip on the sphere's side narrow enough that the fan reads as attached to the
    /// ball. The arc's widest swing stays inside the drawer (92 - 84 = 8 DIP of clip margin).
    /// </summary>
    public const double RowRail = (ViewportWidth - RowWidth) / 2;
    /// <summary>Clearance kept between the sphere's rim and the nearest row edge.</summary>
    public const double OrbClearance = 8;
    public const double MaximumArcOffset = 84;

    public static double ViewportHeight(int rows) =>
        Math.Clamp(
            rows,
            WheelSettings.MinimumVisibleRows,
            WheelSettings.MaximumVisibleRows) * RowStep + ViewportBleed;

    public static double OrbGap(WheelSettings settings) =>
        Math.Clamp(
            settings.OrbGap,
            WheelSettings.MinimumOrbGap,
            WheelSettings.MaximumOrbGap);

    /// <summary>
    /// Distance between the panel's near edge and the drawer's near edge. The settings value is what
    /// the user asked for, but the drawer is never allowed to slide over the sphere: a large orb pushes
    /// the whole fan out instead of swallowing its first rows.
    /// </summary>
    public static double DrawerNearEdge(WheelSettings settings, double orbHalfWidth)
    {
        var radius = double.IsFinite(orbHalfWidth) && orbHalfWidth > 0 ? orbHalfWidth : 28;
        return Math.Max(OrbGap(settings), (radius * 2) - RowRail + OrbClearance);
    }

    /// <summary>
    /// Curvature of the fan. The arc is a fraction of the drawer height, so a short drawer bends
    /// just as gently as a tall one instead of looking violently curved.
    /// </summary>
    public static double ArcOffset(double viewportHeight) =>
        Math.Min(MaximumArcOffset, viewportHeight * 0.2);

    /// <summary>
    /// Horizontal extent of the band that takes a wheel notch. It starts at the sphere's rim — the ball
    /// is a separate window under the panel, so the band must not paint over it — and ends with the
    /// drawer's far edge, which keeps the glass between the ball and the rows inside the wheel.
    /// </summary>
    public static (double Left, double Width) InputBand(
        double anchorX,
        double orbHalfWidth,
        bool opensLeft,
        double drawerLeft)
    {
        var radius = double.IsFinite(orbHalfWidth) && orbHalfWidth > 0 ? orbHalfWidth : 28;
        var rim = opensLeft ? anchorX - radius : anchorX + radius;
        var farEdge = opensLeft ? drawerLeft : drawerLeft + ViewportWidth;
        return (Math.Min(rim, farEdge), Math.Max(24, Math.Abs(farEdge - rim)));
    }
}
