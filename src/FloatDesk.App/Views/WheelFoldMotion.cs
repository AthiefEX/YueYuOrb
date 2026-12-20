using System.Windows;

namespace FloatDesk.App.Views;

/// <summary>
/// Geometry of the folding-fan opening. Every row starts stacked on a hinge under the sphere and
/// travels along an arc around the orb to its slot, so the drawer reads as a fan being opened from
/// the bottom upwards rather than as a list sliding in.
///
/// This is deliberately pure math: the panel samples it into keyframes and animates render
/// transforms, which keeps the motion off the layout thread.
/// </summary>
internal static class WheelFoldMotion
{
    /// <summary>
    /// Staggered progress of one row: the bottom row leaves first, the top row last, and the whole
    /// stagger, including the last row, fits inside one duration.
    /// </summary>
    internal static double ItemProgress(double progress, int index, int count) =>
        1 - Math.Pow(1 - ItemTime(progress, index, count), 3);

    internal static double ItemTime(double progress, int index, int count)
    {
        var delay = count > 1 ? .18 * index / (count - 1) : 0;
        return Math.Clamp((progress - delay) / (1 - delay), 0, 1);
    }

    internal static double SpringOut(double time)
    {
        if (time <= 0 || time >= 1)
            return Math.Clamp(time, 0, 1);

        // The damped step starts at rest and first overshoots by about two percent.
        const double damping = 12;
        const double frequency = 9.6;
        var phase = frequency * time;
        return 1 - (Math.Exp(-damping * time) *
            (Math.Cos(phase) + (damping / frequency * Math.Sin(phase))));
    }

    /// <summary>
    /// Where a row's centre sits at <paramref name="progress"/>. The row swings around the orb: the
    /// angle and the radius both interpolate, which is what makes the path curved instead of a
    /// straight slide from the hinge.
    /// </summary>
    internal static Point Center(Point anchor, Point bottom, Point target, double progress, bool left)
    {
        if (progress <= 0)
            return bottom;
        if (progress == 1)
            return target;
        var direction = left ? -1 : 1;
        var start = bottom - anchor;
        var end = target - anchor;
        var angle = Math.Atan2(start.Y, direction * start.X);
        var endAngle = Math.Atan2(end.Y, direction * end.X);
        var radius = start.Length + ((end.Length - start.Length) * progress);
        angle += (endAngle - angle) * progress;
        return anchor + new Vector(
            direction * Math.Cos(angle) * radius,
            Math.Sin(angle) * radius);
    }

    /// <summary>
    /// How far a row has to turn on its own centre to look hinged rather than dragged. The row ends
    /// upright, so the value is only ever used as the start of an animation towards zero.
    /// </summary>
    internal static double TiltDegrees(Point anchor, Point hinge, Point target, bool left)
    {
        var direction = left ? -1 : 1;
        var start = hinge - anchor;
        var end = target - anchor;
        var startAngle = Math.Atan2(start.Y, direction * start.X);
        var endAngle = Math.Atan2(end.Y, direction * end.X);
        var sweep = (startAngle - endAngle) * 180 / Math.PI;
        // The two sides are mirror images, so the turn has to flip with them; the atan2 above only
        // unwraps the angle, it does not carry the reflection.
        if (left)
            sweep = -sweep;
        // Rotating a 196px row by the full sweep would spin the label; a third of it reads as a
        // blade turning while keeping the text legible throughout.
        return Math.Clamp(sweep * 0.34, -32, 32);
    }
}
