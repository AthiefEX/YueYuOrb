using System.Windows;
using System.Windows.Media;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

/// <summary>
/// The wheel's tunables are plain data plus a little arithmetic, so most of it can be pinned without
/// a window: the capsule colours per theme, the drawer's height for a row count, and the arc of the
/// fan. Anything that needs layout is exercised in <see cref="QuickPanelWindowLayoutTests"/>.
/// </summary>
public sealed class WheelAppearanceTests
{
    [Fact]
    public void CapsuleColoursComeFromTheThemePairInUse()
    {
        var settings = new WheelSettings
        {
            LabelColorLight = "#112233",
            LabelColorDark = "#445566",
            LabelOpacityLight = 50,
            LabelOpacityDark = 25,
            LabelTextColorLight = "#AABBCC",
            LabelTextColorDark = "#DDEEFF"
        };

        var light = WheelPillAppearance.From(settings, dark: false);
        Assert.Equal(Color.FromArgb(128, 0x11, 0x22, 0x33), light.Fill);
        Assert.Equal(Color.FromRgb(0xAA, 0xBB, 0xCC), light.Text);

        var dark = WheelPillAppearance.From(settings, dark: true);
        Assert.Equal(Color.FromArgb(64, 0x44, 0x55, 0x66), dark.Fill);
        Assert.Equal(Color.FromRgb(0xDD, 0xEE, 0xFF), dark.Text);
    }

    [Fact]
    public void OpacityMultipliesTheColoursOwnAlpha()
    {
        var appearance = WheelPillAppearance.From(
            new WheelSettings
            {
                LabelColorDark = "#80FF0000",
                LabelOpacityDark = 50
            },
            dark: true);

        // 0x80 (128) halved is 64, not 128 and not 0: the dial dims the colour instead of replacing
        // the alpha the picker wrote.
        Assert.Equal(64, appearance.Fill.A);
        Assert.Equal(0xFF, appearance.Fill.R);
        Assert.Equal(0, appearance.Fill.G);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("not-a-colour")]
    [InlineData("#12345")]
    public void AnUnreadableColourFallsBackToTheDefault(string value)
    {
        var appearance = WheelPillAppearance.From(
            new WheelSettings
            {
                LabelColorLight = value,
                LabelTextColorLight = value,
                LabelOpacityLight = 100
            },
            dark: false);

        Assert.Equal(Colors.White, appearance.Fill);
        Assert.Equal(Color.FromRgb(0x18, 0x34, 0x5B), appearance.Text);
    }

    [Fact]
    public void CapsuleScaleIsClampedAndCarriesTheLabelVisibility()
    {
        Assert.Equal(0.8, WheelPillAppearance.From(new WheelSettings { LabelSizePercent = 10 }, false).Scale);
        Assert.Equal(1.3, WheelPillAppearance.From(new WheelSettings { LabelSizePercent = 400 }, false).Scale);
        Assert.Equal(1.15, WheelPillAppearance.From(new WheelSettings { LabelSizePercent = 115 }, false).Scale);
        Assert.False(WheelPillAppearance.From(new WheelSettings { ShowLabels = false }, false).Visible);
        Assert.True(WheelPillAppearance.From(new WheelSettings(), false).Visible);
    }

    [Fact]
    public void TheShippedDefaultsReproduceTheOldThemeBrushes()
    {
        // MenuPillGlassBrush was #B8FFFFFF in light and #B32A3541 in dark, and the text colours were
        // MenuStrongBrush. An untouched install must still look like that.
        Assert.Equal(
            Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF),
            WheelPillAppearance.From(new WheelSettings(), dark: false).Fill);
        Assert.Equal(
            Color.FromArgb(0xB3, 0x2A, 0x35, 0x41),
            WheelPillAppearance.From(new WheelSettings(), dark: true).Fill);
        Assert.Equal(
            Color.FromRgb(0x18, 0x34, 0x5B),
            WheelPillAppearance.From(new WheelSettings(), dark: false).Text);
        Assert.Equal(
            Color.FromRgb(0xF4, 0xF8, 0xFF),
            WheelPillAppearance.From(new WheelSettings(), dark: true).Text);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(4, 4)]
    [InlineData(6, 6)]
    [InlineData(8, 8)]
    [InlineData(20, 8)]
    public void DrawerHeightFollowsTheVisibleRowCount(int requested, int expected)
    {
        var height = WheelMetrics.ViewportHeight(requested);

        Assert.Equal(
            (expected * WheelMetrics.RowStep) + WheelMetrics.ViewportBleed,
            height,
            3);
        // Every row must fit inside the drawer it is clipped by.
        Assert.True(
            ((expected - 1) * WheelMetrics.RowStep) + WheelMetrics.RowHeight <= height,
            "The last row has to fit inside the drawer.");
    }

    [Fact]
    public void TheDrawerNeverGrowsIntoTheLauncherDock()
    {
        // The dock starts at 488 DIP and the drawer is vertically centred on the sphere, so the
        // tallest drawer has to leave room for it at every anchor inside the panel.
        var tallest = WheelMetrics.ViewportHeight(WheelSettings.MaximumVisibleRows);
        var lowestTop = 488 - tallest - 8;
        Assert.True(lowestTop >= 20, "The tallest drawer cannot be placed without crossing the dock.");
    }

    [Fact]
    public void TheArcFlattensWithAShortDrawer()
    {
        var shortDrawer = WheelMetrics.ArcOffset(WheelMetrics.ViewportHeight(4));
        var tallDrawer = WheelMetrics.ArcOffset(WheelMetrics.ViewportHeight(8));

        Assert.True(shortDrawer < tallDrawer);
        Assert.True(tallDrawer <= WheelMetrics.MaximumArcOffset);
    }

    [Fact]
    public void OrbGapIsClampedToTheSettingRange()
    {
        Assert.Equal(WheelSettings.MinimumOrbGap, WheelMetrics.OrbGap(new WheelSettings { OrbGap = -40 }));
        Assert.Equal(WheelSettings.MaximumOrbGap, WheelMetrics.OrbGap(new WheelSettings { OrbGap = 400 }));
        Assert.Equal(WheelMetrics.DefaultOrbGap, WheelMetrics.OrbGap(new WheelSettings()));
    }

    [Fact]
    public void TheMinimumGapPutsTheRowsNextToTheSphere()
    {
        // A 56 DIP orb is the default size, so its rim is at x = 56 inside the panel. At the slider's
        // minimum the rows stop less than 40 DIP from that rim; the old rail reserved 142 and left 108,
        // which made the closest setting look like the wheel could not reach the ball at all.
        const double defaultOrbWidth = 56;
        var nearEdge = WheelMetrics.DrawerNearEdge(new WheelSettings { OrbGap = 0 }, defaultOrbWidth / 2);

        Assert.Equal(0, nearEdge);
        Assert.InRange(nearEdge + WheelMetrics.RowRail - defaultOrbWidth, 0, 40);
    }

    [Theory]
    [InlineData(56)]
    [InlineData(96)]
    [InlineData(128)]
    public void TheDrawerNeverSlidesOverTheSphere(double orbWidth)
    {
        // Whatever the user asks for, the fan is pushed out far enough to keep its first row clear of
        // the ball: a large orb must not swallow the wheel's inner edge.
        var nearEdge = WheelMetrics.DrawerNearEdge(new WheelSettings { OrbGap = 0 }, orbWidth / 2);
        var firstRowEdge = nearEdge + WheelMetrics.RowRail;

        Assert.True(
            firstRowEdge >= orbWidth + WheelMetrics.OrbClearance - 0.01,
            $"The first row edge ({firstRowEdge}) must clear the {orbWidth} DIP sphere.");
    }
}

/// <summary>
/// The folding fan's geometry. Its curves are what make the opening read as a fan rather than a
/// slide, so they are pinned here instead of only being judged from a screenshot.
/// </summary>
public sealed class WheelFoldMotionTests
{
    [Fact]
    public void TheBottomRowLeavesFirstAndTheTopRowLast()
    {
        var first = WheelFoldMotion.ItemProgress(0.25, 0, 6);
        var last = WheelFoldMotion.ItemProgress(0.25, 5, 6);

        Assert.True(first > last);
        Assert.Equal(0d, WheelFoldMotion.ItemProgress(0, 3, 6));
        Assert.Equal(1d, WheelFoldMotion.ItemProgress(1, 3, 6), 6);
    }

    [Fact]
    public void EveryRowStartsOnTheHingeAndEndsOnItsSlot()
    {
        var anchor = new Point(60, 280);
        var hinge = new Point(240, 470);
        var target = new Point(240, 200);

        Assert.Equal(hinge, WheelFoldMotion.Center(anchor, hinge, target, 0, left: false));
        Assert.Equal(target, WheelFoldMotion.Center(anchor, hinge, target, 1, left: false));

        // A quarter of the way in, the row is off the straight line between the two: that curve is
        // the fan.
        var quarter = WheelFoldMotion.Center(anchor, hinge, target, 0.25, left: false);
        var straightX = hinge.X + ((target.X - hinge.X) * 0.25);
        Assert.True(
            Math.Abs(quarter.X - straightX) > 1,
            "The path must bend around the orb instead of cutting the corner.");
    }

    [Fact]
    public void TheTiltTurnsTheRowTowardsItsSlotAndStaysReadable()
    {
        var anchor = new Point(60, 280);
        var hinge = new Point(240, 470);

        var above = WheelFoldMotion.TiltDegrees(anchor, hinge, new Point(240, 180), left: false);
        var below = WheelFoldMotion.TiltDegrees(anchor, hinge, new Point(240, 500), left: false);

        Assert.NotEqual(0, above);
        Assert.NotEqual(above, below);
        Assert.InRange(Math.Abs(above), 0, 32);
        Assert.InRange(Math.Abs(below), 0, 32);
    }

    [Fact]
    public void TheTiltFlipsWithTheSideTheWheelOpensOn()
    {
        // Mirror image across a vertical axis: the wheel opens to the right of the orb in one case
        // and to the left in the other, so the blade has to turn the other way.
        var right = WheelFoldMotion.TiltDegrees(
            new Point(60, 280),
            new Point(240, 470),
            new Point(240, 180),
            left: false);
        var left = WheelFoldMotion.TiltDegrees(
            new Point(600, 280),
            new Point(420, 470),
            new Point(420, 180),
            left: true);

        Assert.NotEqual(0, right);
        Assert.Equal(-right, left, 6);
    }
}
