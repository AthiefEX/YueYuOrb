namespace FloatDesk.Core.Models;

/// <summary>
/// How the wheel opens. <see cref="Radial"/> grows every row out of the sphere along its own
/// radius; <see cref="Fan"/> stacks the rows on a hinge under the sphere and swings them upwards,
/// the way a folding fan opens. Both are transform-only, so the choice cannot change frame cost.
/// </summary>
public enum WheelUnfoldStyle
{
    Radial = 0,
    Fan = 1
}

/// <summary>
/// Layout of each wheel row: <see cref="UnifiedPill"/> fuses the icon and label into one frosted
/// capsule; <see cref="RefinedDual"/> keeps a detached disc and frameless light-glass label;
/// <see cref="ClassicGlass"/> preserves the original high-gloss sheen and hairline outline.
/// </summary>
public enum WheelRowStyle
{
    UnifiedPill = 0,
    RefinedDual = 1,
    ClassicGlass = 2
}

/// <summary>
/// Surface treatment of each circular icon badge inside the wheel.
/// </summary>
public enum WheelIconStyle
{
    SatinMorandi = 0,
    MinimalGlass = 1,
    ClassicBead = 2
}

/// <summary>
/// Everything about the look of the wheel that the user can tune. Geometry lives here as plain
/// numbers so the panel and the settings window never disagree about a limit, and the label colours
/// carry one value per theme because the capsules sit on glass that changes with the theme.
/// </summary>
public sealed record WheelSettings
{
    public const int MinimumVisibleRows = 4;
    public const int MaximumVisibleRows = 8;
    public const int MinimumLabelSizePercent = 80;
    public const int MaximumLabelSizePercent = 130;
    public const int MinimumOrbGap = 0;
    public const int MaximumOrbGap = 90;
    public const int MaximumLabelOpacityPercent = 100;

    /// <summary>
    /// Rows the drawer shows before it starts hiding content. Anything beyond this still lives in
    /// the wheel and is reached by scrolling through the faded top and bottom of the drawer.
    /// </summary>
    public int VisibleRows { get; init; } = 7;

    public WheelUnfoldStyle UnfoldStyle { get; init; } = WheelUnfoldStyle.Radial;

    public WheelRowStyle RowStyle { get; init; } = WheelRowStyle.UnifiedPill;

    public WheelIconStyle IconStyle { get; init; } = WheelIconStyle.SatinMorandi;

    public bool ShowLabels { get; init; } = true;

    /// <summary>Scale of the name capsule as a percentage; the label text follows it.</summary>
    public int LabelSizePercent { get; init; } = 100;

    /// <summary>Distance in DIP between the orb and the wheel's near edge.</summary>
    public int OrbGap { get; init; } = 22;

    public string LabelColorLight { get; init; } = "#FFFFFF";
    public string LabelColorDark { get; init; } = "#2A3541";
    public int LabelOpacityLight { get; init; } = 72;
    public int LabelOpacityDark { get; init; } = 70;
    public string LabelTextColorLight { get; init; } = "#18345B";
    public string LabelTextColorDark { get; init; } = "#F4F8FF";
}
