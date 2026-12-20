using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

internal static class ResourceUsageGeometry
{
    internal static double LiquidLevel(double percent)
    {
        var fraction = Math.Clamp(percent / 100, 0, 1);
        var low = -1d; var high = 1d;
        for (var i = 0; i < 45; i++)
        {
            var d = (low + high) / 2;
            var area = (Math.Acos(d) - d * Math.Sqrt(Math.Max(0, 1 - d * d))) / Math.PI;
            if (area > fraction) low = d; else high = d;
        }
        return ((low + high) / 2 + 1) / 2;
    }
    internal static double SegmentSweep(int count) => count <= 1 ? 360 : 360d / count - 8;
    internal static double ThicknessPercent(double value) => double.IsFinite(value) ? Math.Clamp(value, 2, 8) : 4.3;
    internal static double RingRadius(double size, double thickness, bool endfield = false) =>
        size * (endfield ? 1.56 * 44 / 112 : .522 + ThicknessPercent(thickness) / 200);
    internal static double SegmentSweep(int count, double thickness) => count <= 1 ? 360 :
        360d / count - Math.Max(8, ThicknessPercent(thickness) / RingRadius(100, thickness) * 180 / Math.PI + 3);
    internal static bool IsWarning(double percent) => percent >= 90;
}

public sealed class ResourceUsageSurface : FrameworkElement
{
    private static readonly Pen LiquidMeniscus = CreateRoundPen(FrozenBrush(Color.FromArgb(0xC4, 0xE8, 0xFF, 0xFF)), 1.25);
    private static readonly Brush RingTrack = FrozenBrush(Color.FromArgb(36, 205, 226, 250));

    private static readonly ResourceUsageSettings DefaultColors = new();
    private static readonly Brush EndfieldRingTrack = FrozenBrush(Color.FromArgb(0x22, 255, 255, 255));
    private static readonly Brush EndfieldLiquidFill = FrozenBrush(Color.FromArgb(0x2B, 0xF7, 0xE3, 0x18));
    private static readonly Brush EndfieldMeniscusBrush = FrozenBrush(Color.FromArgb(0xD9, 0xF7, 0xE3, 0x18));

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ResourceUsageSettings _options = new();
    private ResourceUsageSnapshot _sample = ResourceUsageSnapshot.Empty;
    private readonly Dictionary<ResourceMetric, double> _previous = [];
    private readonly Dictionary<ResourceMetric, double> _current = [];
    private double _sampleTime;
    private double _lastFrame;
    private bool _subscribed;
    private bool _suspended;
    public bool RingsOnly { get; set; }
    public bool IsEndfield { get; set; }
    public double SphereSize { get; set; } = 56;
    internal static double RingExtent(double size, double thickness = 4.3, bool endfield = false) => endfield
        ? ResourceUsageGeometry.RingRadius(size, thickness, true) - size / 2 +
            size * (ResourceUsageGeometry.ThicknessPercent(thickness) / 200 + .01)
        : size * (.032 + ResourceUsageGeometry.ThicknessPercent(thickness) / 100);

    public ResourceUsageSurface()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => UpdateAnimation();
        Unloaded += (_, _) => StopAnimation();
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }

    public void Configure(ResourceUsageSettings options, double size)
    {
        _options = options;
        SphereSize = size;
        IsHitTestVisible = RingsOnly && options.RingsEnabled;
        Visibility = (RingsOnly ? options.RingsEnabled : options.LiquidEnabled) ? Visibility.Visible : Visibility.Collapsed;
        if (!options.Enabled) { _sample = ResourceUsageSnapshot.Empty; _current.Clear(); _previous.Clear(); }
        UpdateAnimation(); InvalidateVisual();
    }

    public void SetSample(ResourceUsageSnapshot sample)
    {
        foreach (var metric in Enum.GetValues<ResourceMetric>())
        {
            var old = DisplayValue(metric);
            var value = sample.Get(metric, _options.GpuDeviceId);
            if (value is { } number && double.IsFinite(number))
            {
                _previous[metric] = old ?? Math.Clamp(number, 0, 100);
                _current[metric] = Math.Clamp(number, 0, 100);
            }
            else { _previous.Remove(metric); _current.Remove(metric); }
        }
        _sample = sample; _sampleTime = _clock.Elapsed.TotalSeconds;
        UpdateAnimation(); InvalidateVisual();
    }

    public void SetSuspended(bool suspended)
    {
        _suspended = suspended;
        UpdateAnimation();
    }

    private double? DisplayValue(ResourceMetric metric)
    {
        if (!_current.TryGetValue(metric, out var target)) return null;
        var t = SystemParameters.ClientAreaAnimation ? Math.Clamp((_clock.Elapsed.TotalSeconds - _sampleTime) / .35, 0, 1) : 1;
        t = t * t * (3 - 2 * t);
        return _previous.GetValueOrDefault(metric, target) * (1 - t) + target * t;
    }

    private void UpdateAnimation()
    {
        var needed = !_suspended && IsLoaded && IsVisible && _options.Enabled && SystemParameters.ClientAreaAnimation;
        if (!needed) { StopAnimation(); return; }
        if (_subscribed) return;
        CompositionTarget.Rendering += OnFrame; _subscribed = true;
    }
    private void StopAnimation()
    {
        if (_subscribed) CompositionTarget.Rendering -= OnFrame;
        _subscribed = false;
    }
    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (now - _lastFrame < 1d / 30) return;
        _lastFrame = now;
        if ((!RingsOnly && !IsEndfield) || now - _sampleTime < .4) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = SphereSize / 2;
        if (r <= 0) return;
        if (RingsOnly) DrawRings(drawingContext, center); else DrawLiquid(drawingContext, center, r);
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        if (!RingsOnly || !_options.RingsEnabled) return null;
        var p = hitTestParameters.HitPoint;
        var radius = ResourceUsageGeometry.RingRadius(SphereSize, _options.RingThicknessPercent, IsEndfield);
        var distance = Math.Sqrt(Math.Pow(p.X - ActualWidth / 2, 2) + Math.Pow(p.Y - ActualHeight / 2, 2));
        return Math.Abs(distance - radius) <= SphereSize * (ResourceUsageGeometry.ThicknessPercent(_options.RingThicknessPercent) / 200 + .005) ? new PointHitTestResult(this, p) : null;
    }

    private void DrawLiquid(DrawingContext dc, Point center, double r)
    {
        if (!_options.LiquidEnabled || DisplayValue(_options.LiquidMetric) is not { } value || value <= 0) return;
        var color = UsageColor(_options.LiquidColor, _sample.Get(_options.LiquidMetric, _options.GpuDeviceId));
        var level = center.Y - r + ResourceUsageGeometry.LiquidLevel(value) * r * 2;
        if (IsEndfield)
        {
            var useDefault = IsDefaultColor(_options.LiquidColor, DefaultColors.LiquidColor);
            var fillBrush = useDefault ? EndfieldLiquidFill : FrozenBrush(Tint(color, color, 0, .17));
            var meniscusBrush = useDefault ? EndfieldMeniscusBrush : FrozenBrush(Tint(color, color, 0, .85));
            var meniscus = CreateRoundPen(meniscusBrush, SphereSize * 1.4 / 72);
            dc.PushClip(new EllipseGeometry(center, r * .972, r * .972));
            dc.DrawRectangle(fillBrush, null, new Rect(center.X - r, level, r * 2, Math.Max(0, center.Y + r - level)));
            dc.DrawLine(meniscus, new Point(center.X - r, level), new Point(center.X + r, level));
            dc.Pop();
            return;
        }

        var wave = value is > 1 and < 99 && SystemParameters.ClientAreaAnimation ? r * .022 : 0;
        var phase = _clock.Elapsed.TotalSeconds * 1.4;
        Point WavePoint(int index) => new(
            center.X - r + index * r / 16,
            level + wave * Math.Sin(index * Math.PI / 16 + phase));

        var shape = new StreamGeometry();
        var surface = new StreamGeometry();
        using (var g = shape.Open())
        using (var edge = surface.Open())
        {
            var start = WavePoint(0);
            g.BeginFigure(start, true, true);
            edge.BeginFigure(start, false, false);
            for (var i = 1; i <= 32; i++)
            {
                var point = WavePoint(i);
                g.LineTo(point, true, false);
                edge.LineTo(point, true, true);
            }
            g.LineTo(new Point(center.X + r, center.Y + r + 1), true, false);
            g.LineTo(new Point(center.X - r, center.Y + r + 1), true, false);
        }
        shape.Freeze();
        surface.Freeze();

        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop(Tint(color, Colors.White, .28, .56), 0));
        fill.GradientStops.Add(new GradientStop(Tint(color, Colors.White, 0, .53), .40));
        fill.GradientStops.Add(new GradientStop(Tint(color, Color.FromRgb(12, 26, 48), .32, .62), 1));
        fill.Freeze();
        dc.PushClip(new EllipseGeometry(center, r, r));
        dc.DrawGeometry(fill, null, shape);
        dc.DrawGeometry(null, LiquidMeniscus, surface);
        dc.Pop();
    }

    private void DrawRings(DrawingContext dc, Point center)
    {
        if (!_options.RingsEnabled) return;
        var metrics = new List<(ResourceMetric Metric, string Color)>();
        if (_options.RingMemory) metrics.Add((ResourceMetric.Memory, _options.MemoryColor));
        if (_options.RingCpu) metrics.Add((ResourceMetric.Cpu, _options.CpuColor));
        if (_options.RingGpu) metrics.Add((ResourceMetric.Gpu, _options.GpuColor));
        if (metrics.Count == 0) return;
        var thickness = SphereSize * ResourceUsageGeometry.ThicknessPercent(_options.RingThicknessPercent) / 100;
        var radius = ResourceUsageGeometry.RingRadius(SphereSize, _options.RingThicknessPercent, IsEndfield);
        var strokeWidth = metrics.Count > 1 ? thickness * .9 : thickness;
        var sweep = ResourceUsageGeometry.SegmentSweep(metrics.Count, _options.RingThicknessPercent);
        var step = 360d / metrics.Count;
        var gap = step - sweep;
        var trackPen = CreateRoundPen(IsEndfield ? EndfieldRingTrack : RingTrack, strokeWidth);
        for (var i = 0; i < metrics.Count; i++)
        {
            var start = (IsEndfield ? -60 : -90) + i * step + gap / 2;
            DrawArc(dc, center, radius, start, sweep, trackPen);
            if (DisplayValue(metrics[i].Metric) is not { } value || value <= 0) continue;
            var color = UsageColor(metrics[i].Color, _sample.Get(metrics[i].Metric, _options.GpuDeviceId));
            if (IsEndfield)
            {
                color = EndfieldRingColor(metrics[i].Metric, metrics[i].Color, color);
                DrawArc(dc, center, radius, start, sweep * value / 100, CreateRoundPen(FrozenBrush(color), strokeWidth));
                continue;
            }
            var fill = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(center.X - radius, center.Y - radius),
                EndPoint = new Point(center.X + radius, center.Y + radius)
            };
            fill.GradientStops.Add(new GradientStop(Tint(color, Colors.White, .32, .96), 0));
            fill.GradientStops.Add(new GradientStop(color, .48));
            fill.GradientStops.Add(new GradientStop(Tint(color, Color.FromRgb(12, 26, 48), .18, .84), 1));
            fill.Freeze();
            DrawArc(dc, center, radius, start, sweep * value / 100, CreateRoundPen(fill, strokeWidth));
        }
    }

    private static void DrawArc(DrawingContext dc, Point c, double r, double start, double sweep, Pen pen)
    {
        if (sweep <= 0) return;
        if (sweep >= 359.999) { dc.DrawEllipse(null, pen, c, r, r); return; }
        Point At(double degrees) => new(c.X + r * Math.Cos(degrees * Math.PI / 180), c.Y + r * Math.Sin(degrees * Math.PI / 180));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(start), false, false);
            g.ArcTo(At(start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze(); dc.DrawGeometry(null, pen, geometry);
    }

    private static Pen CreateRoundPen(Brush brush, double width)
    {
        var pen = new Pen(brush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Color Tint(Color color, Color tint, double amount, double opacity)
    {
        byte Blend(byte first, byte second) => (byte)Math.Round(first + (second - first) * amount);
        return Color.FromArgb((byte)Math.Round(color.A * opacity),
            Blend(color.R, tint.R), Blend(color.G, tint.G), Blend(color.B, tint.B));
    }

    private static bool IsDefaultColor(string color, string defaultColor) =>
        string.Equals(color, defaultColor, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(color, "#FF" + defaultColor[1..], StringComparison.OrdinalIgnoreCase);

    private static Color EndfieldRingColor(ResourceMetric metric, string configured, Color custom) => metric switch
    {
        ResourceMetric.Memory when IsDefaultColor(configured, DefaultColors.MemoryColor) => Color.FromRgb(0xF7, 0xE3, 0x18),
        ResourceMetric.Cpu when IsDefaultColor(configured, DefaultColors.CpuColor) => Color.FromRgb(0x38, 0xD2, 0xE8),
        ResourceMetric.Gpu when IsDefaultColor(configured, DefaultColors.GpuColor) => Color.FromRgb(0xE8, 0xEC, 0xEF),
        _ => custom
    };

    private static Color UsageColor(string text, double? percent)
    {
        if (percent is { } p && ResourceUsageGeometry.IsWarning(p)) return Color.FromRgb(255, 76, 83);
        try { return (Color)ColorConverter.ConvertFromString(text); }
        catch { return Color.FromRgb(89, 196, 166); }
    }
    private static SolidColorBrush FrozenBrush(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }
}
