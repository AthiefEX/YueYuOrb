using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

public partial class QuickPanelWindow
{
    // Rows closest to the sphere barely move; rows at the far edge of the fan travel further, so the
    // wheel reads as opening outward from the orb instead of sliding in as one block.
    private const double WheelUnfoldNearTravel = 8;
    private const double WheelUnfoldFarTravel = 34;
    private const double WheelUnfoldLayerStartScale = 0.962;
    private const double WheelFanMinimumScale = 0.96;
    private const double WheelArcCollapsedScale = 0.35;
    private const int WheelDismissDurationMs = 165;
    private static readonly double[] WheelFoldKeyTimes =
        Enumerable.Range(0, 17).Select(index => index / 16d).ToArray();
    private WheelMotionRow[] _wheelTransitionRows = [];

    private readonly record struct WheelMotionRow(Button Button, Point Center, WheelRowMotion Motion);

    private Point WheelMotionAnchor() => double.IsFinite(_wheelAnchor.X) && double.IsFinite(_wheelAnchor.Y)
        ? _wheelAnchor
        : new Point(PanelWidth / 2, PanelHeight / 2);

    private WheelMotionRow[] GetWheelMotionRows() => GetVisibleWheelButtons()
        .Select(button => (Button: button, Bounds: GetWheelButtonMenuBounds(button)))
        .Where(row => IsInsideWheelViewport(row.Bounds))
        .Select(row => new WheelMotionRow(
            row.Button,
            new Point(row.Bounds.Left + (row.Bounds.Width / 2), row.Bounds.Top + (row.Bounds.Height / 2)),
            EnsureRowMotion(row.Button)))
        .ToArray();

    /// <summary>
    /// Opens the wheel in whichever mode the settings ask for. Both modes are render-transform only:
    /// the previous folding version re-positioned real Canvas children on every frame, which forced a
    /// measure/arrange pass per row per tick and then cloned a clip and an opacity mask per row. At
    /// twenty rows that work no longer fit in a frame, which is what the stutter was.
    /// </summary>
    private void BeginWheelUnfold()
    {
        var rows = GetWheelMotionRows();
        if (rows.Length == 0)
            return;

        _wheelUnfoldRunning = true;
        CacheWheelMotionRows(rows);
        var anchor = WheelMotionAnchor();
        var layerScale = MotionAnimation(WheelUnfoldLayerStartScale, 1, 210, 0, new WheelSpringEase());
        _wheelFanScale.ScaleX = _wheelFanScale.ScaleY = WheelUnfoldLayerStartScale;
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleXProperty, layerScale);
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleYProperty, layerScale);
        if (_wheelStyle.UnfoldStyle == WheelUnfoldStyle.Fan)
            BeginWheelFanUnfold(anchor, rows);
        else
            BeginWheelRadialUnfold(anchor, rows);
    }

    /// <summary>
    /// The original opening: every row starts pulled along its own radius toward the orb and settles
    /// back into its slot, nearest row first, while the whole wheel scales up a few percent around
    /// the orb centre.
    /// </summary>
    private void BeginWheelRadialUnfold(Point anchor, WheelMotionRow[] source)
    {
        var rows = source
            .OrderBy(row => (row.Center - anchor).Length)
            .ToArray();
        var total = Math.Max(210, _wheelExpandDurationMs);
        // Each row needs most of the window to land, so the ripple is a short stagger on top of a
        // long row travel rather than a slow queue that would overrun the configured duration.
        var rowDuration = rows.Length > 1 ? Math.Max(170, total * 0.64) : total;
        var stagger = rows.Length > 1 ? (total - rowDuration) / (rows.Length - 1) : 0;
        var fadeEase = new ExponentialEase { Exponent = 3.2, EasingMode = EasingMode.EaseOut };
        var spring = new WheelSpringEase();

        for (var index = 0; index < rows.Length; index++)
        {
            var (button, center, motion) = rows[index];

            var radial = anchor - center;
            var distance = radial.Length;
            var reach = WheelUnfoldNearTravel +
                ((WheelUnfoldFarTravel - WheelUnfoldNearTravel) *
                 Math.Clamp(distance / 320, 0, 1));
            var direction = distance > 0.5 ? radial / distance : default;
            var delay = TimeSpan.FromMilliseconds(index * stagger);
            var reveal = WheelRowRevealFor(button);

            motion.Fold.X = direction.X * reach;
            motion.Fold.Y = direction.Y * reach;
            button.Opacity = 0;

            var opacity = WheelAnimation(0, reveal, rowDuration, delay, fadeEase);
            // The last row defines the end of the opening; from there the rows can go back to plain
            // identity transforms so a resting wheel carries no animation clock at all.
            if (index == rows.Length - 1)
                opacity.Completed += (_, _) => FinishWheelUnfold(source);
            button.BeginAnimation(OpacityProperty, opacity);
            motion.Fold.BeginAnimation(
                TranslateTransform.XProperty,
                WheelAnimation(motion.Fold.X, 0, rowDuration, delay, spring));
            motion.Fold.BeginAnimation(
                TranslateTransform.YProperty,
                WheelAnimation(motion.Fold.Y, 0, rowDuration, delay, spring));
        }
    }

    /// <summary>
    /// The folding fan: every row starts stacked on a hinge under the sphere and sweeps up along an
    /// arc around the orb, bottom row first, each blade turning back upright as it lands.
    /// </summary>
    private void BeginWheelFanUnfold(Point anchor, WheelMotionRow[] source)
    {
        var rows = source
            .OrderByDescending(row => row.Center.Y)
            .ToArray();
        var hinge = rows[0].Center;
        var total = Math.Max(220, _wheelExpandDurationMs);

        for (var index = 0; index < rows.Length; index++)
        {
            var (button, center, motion) = rows[index];

            var reveal = WheelRowRevealFor(button);
            var tilt = WheelFoldMotion.TiltDegrees(anchor, hinge, center, _wheelOpensLeft);
            double ProgressAt(double fraction) =>
                WheelFoldMotion.SpringOut(WheelFoldMotion.ItemTime(fraction, index, rows.Length));

            Point OffsetAt(double fraction)
            {
                var position = WheelFoldMotion.Center(anchor, hinge, center, ProgressAt(fraction), _wheelOpensLeft);
                return new Point(position.X - center.X, position.Y - center.Y);
            }

            // Seed the blade on the hinge before the clock starts. The keyframes carry the same
            // values, but a row that is only placed by its animation sits on its slot for the first
            // frame - or for good, if animations are switched off system-wide.
            var start = OffsetAt(0);
            motion.Fold.X = start.X;
            motion.Fold.Y = start.Y;
            motion.Rotate.Angle = tilt;

            button.Opacity = 0;
            var opacity = Keyframed(
                fraction =>
                {
                    var fade = Math.Min(1, WheelFoldMotion.ItemProgress(fraction, index, rows.Length) * 1.5);
                    return reveal * fade * fade * (3 - (2 * fade));
                },
                total);
            if (index == rows.Length - 1)
                opacity.Completed += (_, _) => FinishWheelUnfold(source);
            button.BeginAnimation(OpacityProperty, opacity);
            motion.Fold.BeginAnimation(
                TranslateTransform.XProperty,
                Keyframed(fraction => OffsetAt(fraction).X, total));
            motion.Fold.BeginAnimation(
                TranslateTransform.YProperty,
                Keyframed(fraction => OffsetAt(fraction).Y, total));
            motion.Rotate.BeginAnimation(
                RotateTransform.AngleProperty,
                Keyframed(fraction => tilt * (1 - ProgressAt(fraction)), total));
        }
    }

    private void BeginWheelDismissal(WheelMotionRow[] rows)
    {
        var anchor = WheelMotionAnchor();
        var fan = _wheelStyle.UnfoldStyle == WheelUnfoldStyle.Fan;
        var orderedRows = fan
            ? rows.OrderBy(row => row.Center.Y)
            : rows.OrderByDescending(row => (row.Center - anchor).LengthSquared);
        var starts = orderedRows.Select(row => (
            Row: row,
            Center: row.Center + new Vector(row.Motion.Fold.X, row.Motion.Fold.Y),
            Tilt: row.Motion.Rotate.Angle,
            Opacity: row.Button.Opacity)).ToArray();
        var scaleX = _wheelFanScale.ScaleX;
        var scaleY = _wheelFanScale.ScaleY;
        var menuOpacity = MenuRoot.Opacity;

        ClearWheelUnfold();
        CacheWheelMotionRows(rows);
        MenuRoot.BeginAnimation(OpacityProperty, null);
        MenuRoot.Opacity = menuOpacity;
        _wheelFanScale.ScaleX = scaleX;
        _wheelFanScale.ScaleY = scaleY;

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var scale = MotionAnimation(scaleX, WheelFanMinimumScale, WheelDismissDurationMs, 0, ease);
        scale.Completed += (_, _) =>
        {
            if (_hideTransitionPending && ReferenceEquals(_wheelTransitionRows, rows))
                CompleteDismissal();
        };
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            MotionAnimation(scaleY, WheelFanMinimumScale, WheelDismissDurationMs, 0, ease));

        if (LauncherDock.Visibility == Visibility.Visible)
        {
            LauncherDock.BeginAnimation(OpacityProperty,
                MotionAnimation(LauncherDock.Opacity, 0, WheelDismissDurationMs, 0, ease));
            _launcherDockShift.BeginAnimation(TranslateTransform.YProperty,
                MotionAnimation(_launcherDockShift.Y, 8, WheelDismissDurationMs, 0, ease));
        }
        if (WheelArcIndicator.Visibility == Visibility.Visible)
        {
            WheelArcIndicator.BeginAnimation(OpacityProperty,
                MotionAnimation(WheelArcIndicator.Opacity, 0, WheelDismissDurationMs, 0, ease));
            _wheelArcScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                MotionAnimation(_wheelArcScale.ScaleY, WheelArcCollapsedScale, WheelDismissDurationMs, 0, ease));
        }

        var hinge = fan ? starts[^1].Row.Center : default;
        var stagger = starts.Length > 1 ? 26d : 0;
        var duration = WheelDismissDurationMs - stagger;
        for (var index = 0; index < starts.Length; index++)
        {
            var (row, startCenter, tilt, opacity) = starts[index];
            var (button, center, motion) = row;
            var delay = TimeSpan.FromMilliseconds(starts.Length > 1 ? index * stagger / (starts.Length - 1) : 0);
            var offset = startCenter - center;
            // Seed each delayed blade with its current pose if the opening was interrupted.
            motion.Fold.X = offset.X;
            motion.Fold.Y = offset.Y;
            motion.Rotate.Angle = tilt;
            button.Opacity = opacity;
            button.BeginAnimation(OpacityProperty, WheelAnimation(opacity, 0, duration, delay, ease));

            if (fan)
            {
                Vector OffsetAt(double fraction) => WheelFoldMotion.Center(
                    anchor, startCenter, hinge, 0.68 * ease.Ease(fraction), _wheelOpensLeft) - center;

                motion.Fold.BeginAnimation(TranslateTransform.XProperty,
                    Keyframed(fraction => OffsetAt(fraction).X, duration, delay));
                motion.Fold.BeginAnimation(TranslateTransform.YProperty,
                    Keyframed(fraction => OffsetAt(fraction).Y, duration, delay));
                var endTilt = 0.55 * WheelFoldMotion.TiltDegrees(anchor, hinge, center, _wheelOpensLeft);
                motion.Rotate.BeginAnimation(RotateTransform.AngleProperty,
                    WheelAnimation(tilt, endTilt, duration, delay, ease));
            }
            else
            {
                var radial = anchor - startCenter;
                var pull = radial.Length > 0.5 ? radial * Math.Min(1, 28 / radial.Length) : default;
                motion.Fold.BeginAnimation(TranslateTransform.XProperty,
                    WheelAnimation(offset.X, offset.X + pull.X, duration, delay, ease));
                motion.Fold.BeginAnimation(TranslateTransform.YProperty,
                    WheelAnimation(offset.Y, offset.Y + pull.Y, duration, delay, ease));
            }
        }
    }

    private void FinishWheelUnfold(WheelMotionRow[] rows)
    {
        if (ReferenceEquals(_wheelTransitionRows, rows))
            ClearWheelUnfold();
    }

    /// <summary>
    /// Puts every row back on its slot and drops the animation clocks. Safe to call at any point,
    /// including halfway through the opening. Nothing happens when no opening is in flight, which is
    /// the usual case: scrolling calls this on the first notch only.
    /// </summary>
    private void ClearWheelUnfold()
    {
        if (!_wheelUnfoldRunning)
            return;
        _wheelUnfoldRunning = false;
        ResetWheelLayerScale();
        ClearWheelRowAnimations();
        foreach (var button in GetVisibleWheelButtons())
            button.Opacity = WheelRowRevealFor(button);
    }

    private void ClearWheelRowAnimations()
    {
        foreach (var (button, _, motion) in _wheelTransitionRows)
        {
            button.BeginAnimation(OpacityProperty, null);
            button.CacheMode = null;
            ResetRowAnimation(motion);
        }
        _wheelTransitionRows = [];
    }

    private void ResetWheelLayerScale()
    {
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _wheelFanScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _wheelFanScale.ScaleX = _wheelFanScale.ScaleY = 1;
    }

    private void CacheWheelMotionRows(WheelMotionRow[] rows)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (!double.IsFinite(dpi) || dpi <= 0)
            dpi = 1;
        if (_wheelRowCache is null || _wheelRowCache.RenderAtScale != dpi)
        {
            var cache = new BitmapCache(dpi)
            {
                EnableClearType = true,
                SnapsToDevicePixels = true
            };
            cache.Freeze();
            _wheelRowCache = cache;
        }

        _wheelTransitionRows = rows;
        foreach (var (button, _, _) in rows)
            button.CacheMode = _wheelRowCache;
    }

    private static DoubleAnimation WheelAnimation(
        double from,
        double to,
        double durationMilliseconds,
        TimeSpan delay,
        IEasingFunction ease) =>
        new(from, to, TimeSpan.FromMilliseconds(durationMilliseconds))
        {
            BeginTime = delay,
            EasingFunction = ease,
            FillBehavior = FillBehavior.HoldEnd
        };

    /// <summary>
    /// Uses matched slopes at the samples so the polar path has no corners between keyframes.
    /// </summary>
    private static DoubleAnimationUsingKeyFrames Keyframed(
        Func<double, double> valueAt,
        double durationMilliseconds,
        TimeSpan delay = default)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(durationMilliseconds),
            BeginTime = delay,
            FillBehavior = FillBehavior.HoldEnd
        };
        var values = WheelFoldKeyTimes.Select(valueAt).ToArray();
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(values[0], KeyTime.FromTimeSpan(TimeSpan.Zero)));
        for (var index = 1; index < values.Length; index++)
        {
            var delta = values[index] - values[index - 1];
            var previousDelta = index > 1 ? values[index - 1] - values[index - 2] : 0;
            var nextDelta = index < values.Length - 1 ? values[index + 1] - values[index] : 0;
            var startSlope = NormalizedSplineSlope(delta, previousDelta);
            var endSlope = NormalizedSplineSlope(delta, nextDelta);
            var spline = new KeySpline(1d / 3, startSlope / 3, 2d / 3, 1 - (endSlope / 3));
            var time = TimeSpan.FromMilliseconds(WheelFoldKeyTimes[index] * durationMilliseconds);
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(values[index], KeyTime.FromTimeSpan(time), spline));
        }
        return animation;
    }

    // A harmonic mean flattens local extrema and keeps every segment between its two samples.
    private static double NormalizedSplineSlope(double delta, double neighbor) =>
        delta * neighbor > 0 ? 2 * (neighbor / (delta + neighbor)) : 0;

    private sealed class WheelSpringEase : EasingFunctionBase
    {
        protected override double EaseInCore(double normalizedTime) => WheelFoldMotion.SpringOut(normalizedTime);

        protected override Freezable CreateInstanceCore() => new WheelSpringEase();
    }
}
