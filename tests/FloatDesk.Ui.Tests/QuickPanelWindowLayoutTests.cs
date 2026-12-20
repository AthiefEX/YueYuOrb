using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App.Launcher;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;
using FloatDesk.Windows.Windows;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class QuickPanelWindowLayoutTests
{
    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WheelNeverDrawsAHaloAroundTheOrb(bool crystal)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var panel = new QuickPanelWindow();
            try
            {
                var defaults = (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) });
                var settings = crystal
                    ? defaults with { Orb = defaults.Orb with { DisplayMode = OrbDisplayMode.Crystal, SizeDip = 128 } }
                    : defaults;
                panel.Apply(settings, false, "");
                var anchorSurface = Assert.IsType<Grid>(panel.FindName("AnchorGlowSurface"));
                Assert.Empty(anchorSurface.Children);
                Assert.False(anchorSurface.IsHitTestVisible);
                Assert.Null(panel.FindName("AnchorHalo"));
                Assert.Null(panel.FindName("AnchorOrbitOuter"));

                var work = DisplayTopology.GetMonitors().First(m => m.IsPrimary).WorkArea;
                var bounds = new PixelRect(
                    work.Left + 40,
                    work.Top + 250,
                    crystal ? 128 : 56,
                    crystal ? 128 : 56);

                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(panel);
                panel.ShowNear(panel, bounds);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(panel.IsPanelOpen);
                Assert.Empty(anchorSurface.Children);

                panel.HideAnimated();
                PumpDispatcherUntil(() => !panel.IsPanelOpen);
                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(panel);
                panel.ShowNear(panel, bounds);
                Assert.Empty(anchorSurface.Children);

                panel.Apply(defaults, false, "");
                Assert.Empty(anchorSurface.Children);
                panel.Apply(settings, false, "");
                Assert.Empty(anchorSurface.Children);
                Assert.Equal(Visibility.Visible, Assert.IsType<ScrollViewer>(panel.FindName("WheelScroller")).Visibility);
            }
            catch (Exception e) { failure = e; }
            finally { panel.Close(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(8)), "STA halo test timed out.");
        await Task.CompletedTask;
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelSupportsSwitchingRowStylesAndIconStylesAndDistinguishesAssistantIcon()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var panel = new QuickPanelWindow();
            try
            {
                var defaults = AppSettings.CreateDefault();
                var aiButton = Assert.IsType<Button>(panel.FindName("AiButton"));
                var assistantButton = Assert.IsType<Button>(panel.FindName("AssistantButton"));
                var aiDisc = Assert.Single(Assert.IsType<Grid>(aiButton.Content).Children.OfType<WheelIconDisc>());
                var assistantDisc = Assert.Single(Assert.IsType<Grid>(assistantButton.Content).Children.OfType<WheelIconDisc>());
                Assert.NotEqual(aiDisc.Glyph, assistantDisc.Glyph);

                foreach (var rowStyle in Enum.GetValues<WheelRowStyle>())
                foreach (var iconStyle in Enum.GetValues<WheelIconStyle>())
                {
                    panel.Apply(defaults with
                    {
                        Wheel = defaults.Wheel with { RowStyle = rowStyle, IconStyle = iconStyle }
                    }, false, "");

                    var expectedAlign = rowStyle == WheelRowStyle.UnifiedPill
                        ? HorizontalAlignment.Left
                        : HorizontalAlignment.Stretch;
                    Assert.Equal(expectedAlign, aiButton.HorizontalContentAlignment);
                    Assert.Equal(42d, aiDisc.Diameter);
                    Assert.Same(panel.FindResource("MenuVioletBrush"), aiDisc.BaseBrush);
                    Assert.Same(panel.FindResource("MenuCyanIndigoBrush"), assistantDisc.BaseBrush);
                }
            }
            catch (Exception e) { failure = e; }
            finally { panel.Close(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(8)), "STA wheel styles test timed out.");
        await Task.CompletedTask;
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static readonly string[] FixedActionNames =
    [
        "RegionCaptureButton",
        "WindowCaptureButton",
        "MonitorCaptureButton",
        "AiButton",
        "NotesButton",
        "InputLockButton",
        "SettingsButton",
        "TranslateSelectionButton",
        "TranslateRegionButton",
        "TranslateSubtitlesButton",
        "ExtractRegionTextButton"
    ];
    [Fact(Timeout = 10_000)]
    public async Task ActionsUseUniformGeometryWithoutSelectionBorder()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                foreach (var name in FixedActionNames)
                {
                    var button = Assert.IsType<Button>(
                        window.FindName(name));
                    Assert.Equal(196, button.Width);
                    Assert.Equal(48, button.Height);
                    Assert.Null(button.FocusVisualStyle);
                }

                AssertNoKeyboardFocusTrigger(
                    window,
                    "RadialActionButtonStyle");
                AssertNoKeyboardFocusTrigger(
                    window,
                    "DockLauncherButtonStyle");

            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task EmptyDockHidesAndTopLeftCardsAreRemoved()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");

                Assert.Null(window.FindName("BrandChip"));
                Assert.Null(window.FindName("StatusChip"));

                var dock = Assert.IsType<Border>(
                    window.FindName("LauncherDock"));
                Assert.Equal(Visibility.Collapsed, dock.Visibility);
                Assert.Equal(480, dock.Width);
                Assert.Equal(64, dock.Height);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task LauncherDockVisibilityCanBeDisabledWithoutHidingWheelApps()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                var wheelApp = new LauncherItem(
                    Guid.NewGuid(),
                    "轮盘应用",
                    LauncherKind.Exe,
                    @"C:\Apps\wheel.exe",
                    [],
                    null,
                    0,
                    ShowInWheel: true);
                var dockApp = new LauncherItem(
                    Guid.NewGuid(),
                    "底部应用",
                    LauncherKind.Exe,
                    @"C:\Apps\dock.exe",
                    [],
                    null,
                    1);
                var settings = (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                {
                    Launchers = [wheelApp, dockApp],
                    ShowLauncherDock = true
                };

                window.Apply(settings, false, "等待前台应用");
                var dock = Assert.IsType<Border>(
                    window.FindName("LauncherDock"));
                Assert.Equal(Visibility.Visible, dock.Visibility);

                window.Apply(
                    settings with { ShowLauncherDock = false },
                    false,
                    "等待前台应用");

                Assert.Equal(Visibility.Collapsed, dock.Visibility);
                var canvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                Assert.Contains(
                    canvas.Children.OfType<Button>(),
                    button => button.Tag is LauncherItem item &&
                              item.Id == wheelApp.Id);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task LauncherSurfacesUseIconPresenterAtWheelAndDockSizes()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow(
                    new NullIconProvider());
                var wheelApp = new LauncherItem(
                    Guid.NewGuid(),
                    "轮盘图标",
                    LauncherKind.Exe,
                    @"C:\Apps\wheel.exe",
                    [],
                    null,
                    0,
                    ShowInWheel: true);
                var dockApp = new LauncherItem(
                    Guid.NewGuid(),
                    "应用坞图标",
                    LauncherKind.Exe,
                    @"C:\Apps\dock.exe",
                    [],
                    null,
                    1);
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = [wheelApp, dockApp]
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");

                var wheelCanvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                var wheelButton = Assert.Single(
                    wheelCanvas.Children.OfType<Button>(),
                    button => button.Tag is LauncherItem item &&
                              item.Id == wheelApp.Id);
                var wheelContent = Assert.IsType<Grid>(wheelButton.Content);
                var wheelDisc = Assert.Single(wheelContent.Children.OfType<WheelIconDisc>());
                Assert.Equal(42d, wheelDisc.Diameter);
                var wheelIcon = Assert.IsType<LauncherIconView>(wheelDisc.IconContent);

                var launcherPanel = Assert.IsType<StackPanel>(
                    window.FindName("LauncherPanel"));
                var dockButton = Assert.Single(
                    launcherPanel.Children.OfType<Button>(),
                    button => button.ToolTip is string path &&
                              path.EndsWith(
                                  "dock.exe",
                                  StringComparison.OrdinalIgnoreCase));
                var dockIcon = Assert.Single(
                    Assert.IsType<Grid>(dockButton.Content)
                        .Children
                        .OfType<LauncherIconView>());

                Assert.Equal(42, wheelIcon.IconSize);
                Assert.Equal(24, dockIcon.IconSize);
                Assert.Equal(wheelApp.Id, wheelIcon.Launcher?.Id);
                Assert.Equal(dockApp.Id, dockIcon.Launcher?.Id);
                Assert.NotNull(wheelIcon.IconProvider);
                Assert.NotNull(dockIcon.IconProvider);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelAppsUseUnifiedWheelAndOnlyDockItemsOpenDock()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                var launchers = Enumerable.Range(0, 16)
                    .Select(index => new LauncherItem(
                        Guid.NewGuid(),
                        $"应用 {index + 1}",
                        LauncherKind.Exe,
                        $@"C:\Apps\app{index}.exe",
                        [],
                        null,
                        index,
                        ShowInWheel: true))
                    .ToList();
                launchers.Add(new LauncherItem(
                    Guid.NewGuid(),
                    "应用坞",
                    LauncherKind.Exe,
                    @"C:\Apps\dock.exe",
                    [],
                    null,
                    launchers.Count));
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = launchers
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(
                    window,
                    new Point(37, 280),
                    opensLeft: false);
                window.Show();
                window.UpdateLayout();

                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                var canvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                var dock = Assert.IsType<Border>(
                    window.FindName("LauncherDock"));

                Assert.Equal(Visibility.Visible, scroller.Visibility);
                Assert.Equal(
                    FixedActionNames.Length + 17,
                    canvas.Children
                        .OfType<Button>()
                        .Count(button => button.Visibility == Visibility.Visible));
                Assert.Equal(Visibility.Visible, dock.Visibility);

                scroller.Measure(new Size(380, 420));
                scroller.Arrange(new Rect(0, 0, 380, 420));
                scroller.UpdateLayout();
                Assert.True(
                    scroller.ScrollableHeight > 0,
                    "Overflowing wheel applications must be scrollable.");

                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = launchers
                            .Where(item => item.ShowInWheel)
                            .ToArray(),
                        ShowLauncherDock = true
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                Assert.Equal(Visibility.Visible, dock.Visibility);

                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = launchers
                            .Where(item => item.ShowInWheel)
                            .ToArray(),
                        ShowLauncherDock = false
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                Assert.Equal(Visibility.Collapsed, dock.Visibility);
                window.Hide();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelMenuHasNoBackgroundGuideLines()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                Assert.Null(window.FindName("ConnectorPath"));
                Assert.Null(window.FindName("FanHighlight"));
                Assert.Null(window.FindName("FanRim"));
                Assert.Null(window.FindName("AnchorRing"));
                Assert.Null(window.FindName("AnchorOrbitSmall"));
                Assert.Null(window.FindName("AnchorOrbitLarge"));

                var action = Assert.IsType<Button>(
                    window.FindName("RegionCaptureButton"));
                var content = Assert.IsType<Grid>(action.Content);
                // The row is now a sphere plus a glass capsule, so no flat bordered panel should be
                // painted straight into the wheel layout: those panels were what read as guide lines.
                Assert.Empty(content.Children.OfType<Border>());
                Assert.Single(content.Children.OfType<WheelIconDisc>());
                Assert.Single(content.Children.OfType<WheelLabelPill>());
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DrawerClipsRowsToItsViewportAndKeepsTheDockOutside(
        bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                var launchers = new[]
                {
                    new LauncherItem(
                        Guid.NewGuid(),
                        "轮盘应用",
                        LauncherKind.Exe,
                        @"C://Apps//wheel.exe",
                        [],
                        null,
                        0,
                        ShowInWheel: true),
                    new LauncherItem(
                        Guid.NewGuid(),
                        "底栏应用",
                        LauncherKind.Exe,
                        @"C://Apps//dock.exe",
                        [],
                        null,
                        1)
                };
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = launchers
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(
                    window,
                    new Point(opensLeft ? 623 : 37, 280),
                    opensLeft);

                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                // One rounded rectangle replaces the hand-built fan outline: it keeps the same
                // silhouette at this size and costs the render thread nothing to hold.
                var clip = Assert.IsType<RectangleGeometry>(scroller.Clip);
                Assert.Equal(0, clip.Rect.X);
                Assert.Equal(0, clip.Rect.Y);
                Assert.Equal(scroller.Width, clip.Rect.Width);
                Assert.Equal(scroller.Height, clip.Rect.Height);
                Assert.True(clip.RadiusX >= 12);
                // A viewport-wide opacity mask used to fade the drawer's top and bottom. It forced
                // an intermediate surface that had to be rebuilt on every scroll frame, so the fade
                // now lives on the rows themselves.
                Assert.Null(scroller.OpacityMask);
                var firstRow = Assert.IsType<Button>(
                    window.FindName("RegionCaptureButton"));
                Assert.True(
                    firstRow.Opacity is > 0 and < 1,
                    $"An overflowing drawer must fade its edge row, but it is at {firstRow.Opacity}.");
                Assert.Equal(1d, Assert.IsType<Button>(
                    window.FindName("AiButton")).Opacity, 2);

                string[] surfaces =
                [
                    "RegionCaptureButton",
                    "WindowCaptureButton",
                    "MonitorCaptureButton",
                    "AiButton",
                    "NotesButton",
                    "InputLockButton",
                    "SettingsButton",
                    "TranslateSelectionButton",
                    "TranslateRegionButton",
                    "TranslateSubtitlesButton"
                ];
                var viewport = new Rect(
                    Canvas.GetLeft(scroller),
                    Canvas.GetTop(scroller),
                    scroller.Width,
                    scroller.Height);
                foreach (var name in surfaces.Where(name =>
                             IsFullyInsideWheelViewport(window, name)))
                {
                    var element = Assert.IsAssignableFrom<FrameworkElement>(
                        window.FindName(name));
                    var bounds = WheelSurfaceBounds(window, element, inset: 4);
                    Assert.True(
                        viewport.Contains(bounds),
                        $"{name} must stay inside the drawer viewport.");
                }

                var dock = Assert.IsType<Border>(
                    window.FindName("LauncherDock"));
                var dockBounds = SurfaceBounds(dock, inset: 4);
                Assert.False(
                    viewport.IntersectsWith(dockBounds),
                    "The separate quick-app dock must keep its own surface.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WheelWithoutAppsKeepsItsActionRowsOnTheStandardCadence(bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(
                    window,
                    new Point(opensLeft ? 623 : 37, 280),
                    opensLeft);

                var wheelCanvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                // With no application rows the drawer falls back to the built-in actions alone: the
                // canvas must still wrap them at the standard 55px cadence, never squeeze the rows
                // into a shorter drawer.
                Assert.True(
                    wheelCanvas.Height >= scroller.Height,
                    "The drawer must not shrink below its viewport.");

                var rows = wheelCanvas.Children
                    .OfType<Button>()
                    .Where(button => button.Visibility == Visibility.Visible)
                    .OrderBy(Canvas.GetTop)
                    .ToArray();
                Assert.True(
                    rows.Length >= FixedActionNames.Length,
                    "Every built-in action should be laid out on the wheel.");
                for (var index = 1; index < rows.Length; index++)
                {
                    Assert.Equal(
                        55,
                        Canvas.GetTop(rows[index]) - Canvas.GetTop(rows[index - 1]),
                        1);
                }
                var last = rows[^1];
                Assert.True(
                    Canvas.GetTop(last) + last.Height <= wheelCanvas.Height + 0.1,
                    "The drawer must be tall enough for its last row.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WheelRowsFollowACurvedArcWithoutBeamsOrRings(bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(
                    window,
                    new Point(opensLeft ? 623 : 37, 280),
                    opensLeft);

                // The tether beams and the orbit rings were removed on purpose: the rows now read as
                // a fan that grows out of the sphere, so any leftover beam would be a visual relic.
                Assert.Null(window.FindName("ActionBeamsLayer"));
                Assert.Null(window.FindName("AnchorHalo"));
                Assert.Null(window.FindName("AnchorOrbitOuter"));

                var top = Assert.IsType<Button>(
                    window.FindName("RegionCaptureButton"));
                var middle = Assert.IsType<Button>(
                    window.FindName("AiButton"));
                // The arc is a render transform, so the curve shows up on the arc slot rather than
                // in the canvas position: a scroll must not push the drawer back through layout.
                var rail = WheelMetrics.RowRail;
                foreach (var row in new[] { top, middle })
                    Assert.Equal(rail, Canvas.GetLeft(row), 1);
                Assert.True(
                    Math.Abs(RowArcOffset(middle) - RowArcOffset(top)) >= 40,
                    "Actions must follow a visibly curved radial arc.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task OrbAnchorSurfaceStaysOnTheMainWindowSurface()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var anchor = new Point(12, 280);
                InvokeArrangeMenu(
                    window,
                    anchor,
                    opensLeft: false);

                var surface = Assert.IsType<Grid>(
                    window.FindName("AnchorGlowSurface"));
                var windowSurface = Assert.IsType<Canvas>(
                    window.FindName("WindowSurface"));

                // The surface keeps no artwork, but the window margin and the orb-centred
                // placement are still measured from it, so it must stay in the visual tree.
                Assert.Empty(surface.Children);
                Assert.True(
                    windowSurface.IsAncestorOf(surface),
                    "The anchor must share the main window composition surface.");
                Assert.Null(window.FindName("AnchorGlowPopup"));
                Assert.Equal(236, surface.Width);
                Assert.Equal(236, surface.Height);
                Assert.Equal(
                    anchor.X,
                    Canvas.GetLeft(surface));
                Assert.Equal(
                    anchor.Y,
                    Canvas.GetTop(surface));
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task OrbAnchorStaysCenteredOnOrbAtScreenEdge()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                var orb = new PixelRect(
                    workArea.Right - 56,
                    workArea.Top + 400,
                    56,
                    56);
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(350));

                var surface = Assert.IsType<Grid>(
                    window.FindName("AnchorGlowSurface"));
                var actual = surface.PointToScreen(new Point(
                    surface.Width / 2,
                    surface.Height / 2));
                var expected = new Point(
                    orb.Left + (orb.Width / 2.0),
                    orb.Top + (orb.Height / 2.0));

                Assert.InRange(Math.Abs(actual.X - expected.X), 0, 2.5);
                Assert.InRange(Math.Abs(actual.Y - expected.Y), 0, 2.5);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelDrawsNoTetherBeamsOrFanBackdrop()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(
                    window,
                    new Point(37, 280),
                    opensLeft: false);

                // The rows used to be tethered to the orb by translucent white beams, with a fan
                // wash behind them. Both are gone: the capsule now stands on its own and the fan
                // shape is carried by the rows themselves.
                Assert.Null(window.FindName("FanWash"));
                Assert.Null(window.FindName("ActionBeamsLayer"));
                Assert.Null(window.FindName("WheelEntranceLayer"));

                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                Assert.IsType<RectangleGeometry>(scroller.Clip);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task FunctionsAndApplicationsShareOneScrollableWheel()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                var wheelApps = Enumerable.Range(0, 16)
                    .Select(index => new LauncherItem(
                        Guid.NewGuid(),
                        $"轮盘应用 {index + 1}",
                        LauncherKind.Exe,
                        $@"C:\Apps\wheel{index}.exe",
                        [],
                        null,
                        index,
                        ShowInWheel: true))
                    .ToList();
                var dockApp = new LauncherItem(
                    Guid.NewGuid(),
                    "底栏应用",
                    LauncherKind.Exe,
                    @"C:\Apps\dock.exe",
                    [],
                    null,
                    wheelApps.Count);
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
                    {
                        Launchers = [.. wheelApps, dockApp]
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
                window.Show();
                window.UpdateLayout();
                window.Measure(new Size(660, 560));
                window.Arrange(new Rect(0, 0, 660, 560));
                window.UpdateLayout();

                Assert.Null(window.FindName("WheelLauncherScroller"));
                Assert.Null(window.FindName("WheelLauncherPanel"));
                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                var canvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                scroller.ApplyTemplate();
                var wheelButtons = canvas.Children
                    .OfType<Button>()
                    .Where(button => button.Visibility == Visibility.Visible)
                    .ToArray();

                Assert.Equal(FixedActionNames.Length + 17, wheelButtons.Length);
                Assert.Contains(
                    wheelButtons,
                    button => ReferenceEquals(
                        button,
                        window.FindName("RegionCaptureButton")));
                Assert.Contains(
                    wheelButtons,
                    button => button.Tag is LauncherItem item &&
                              item.Name == "轮盘应用 16");
                Assert.DoesNotContain(
                    wheelButtons,
                    button => button.Tag is LauncherItem item &&
                              item.Name == "底栏应用");

                scroller.Measure(new Size(380, 420));
                scroller.Arrange(new Rect(0, 0, 380, 420));
                scroller.UpdateLayout();
                Assert.True(
                    scroller.ScrollableHeight > 0,
                    "The unified wheel must scroll when all entries do not fit. " +
                    $"CanvasHeight={canvas.Height}, " +
                    $"ExtentHeight={scroller.ExtentHeight}, " +
                    $"ViewportHeight={scroller.ViewportHeight}, " +
                    $"ActualHeight={scroller.ActualHeight}, " +
                    $"ActualWidth={scroller.ActualWidth}, " +
                    $"Visibility={scroller.Visibility}.");
                scroller.ScrollToVerticalOffset(140);
                scroller.UpdateLayout();
                Assert.True(scroller.VerticalOffset > 0);
                window.Hide();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelScrollEasesThroughIntermediateFrames()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var scroller = CreateScrollableWheelWindow(out var window);
                var expectedOffset = Math.Min(
                    120,
                    scroller.ScrollableHeight);
                Assert.True(expectedOffset > 20);

                // Every offset the glide visits, so the test can prove the drawer travelled through
                // the gap instead of jumping to the end. Sampling a single instant would depend on
                // how long one dispatcher pump happens to take.
                var offsets = new List<double>();
                scroller.ScrollChanged += (_, _) => offsets.Add(scroller.VerticalOffset);

                InvokeSmoothWheelScroll(window, delta: -120);
                if (!SystemParameters.ClientAreaAnimation)
                {
                    Assert.Equal(expectedOffset, scroller.VerticalOffset, 1);
                    return;
                }

                Assert.Equal(0, scroller.VerticalOffset, 1);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(350));
                scroller.UpdateLayout();
                Assert.Equal(
                    expectedOffset,
                    scroller.VerticalOffset,
                    1);
                Assert.True(
                    offsets.Any(offset => offset > 1 && offset < expectedOffset - 1),
                    "Expected at least one intermediate offset between 0 and " +
                    $"{expectedOffset}, but the glide visited " +
                    $"[{string.Join(", ", offsets.Select(offset => offset.ToString("0.#")))}].");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task RapidWheelInputsConvergeOnTheLatestCombinedTarget()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var scroller = CreateScrollableWheelWindow(out var window);
                var expectedOffset = Math.Min(
                    240,
                    scroller.ScrollableHeight);

                InvokeSmoothWheelScroll(window, delta: -120);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(45));
                InvokeSmoothWheelScroll(window, delta: -120);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(400));
                scroller.UpdateLayout();

                Assert.Equal(
                    expectedOffset,
                    scroller.VerticalOffset,
                    1);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(WheelActionKind.RegionCapture, false)]
    [InlineData(WheelActionKind.WindowCapture, false)]
    [InlineData(WheelActionKind.MonitorCapture, false)]
    [InlineData(WheelActionKind.AiBrowser, false)]
    [InlineData(WheelActionKind.Notes, false)]
    [InlineData(WheelActionKind.InputLock, false)]
    [InlineData(WheelActionKind.Settings, false)]
    [InlineData(WheelActionKind.TranslateSelection, false)]
    [InlineData(WheelActionKind.TranslateRegion, false)]
    [InlineData(WheelActionKind.TranslateSubtitles, false)]
    [InlineData(WheelActionKind.ExtractRegionText, false)]
    public async Task DisabledBuiltInWheelActionIsHidden(
        WheelActionKind action,
        bool enabled)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var settings = (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) });
                var enabledActions = settings.WheelActions
                    .Where(item => item != action)
                    .ToArray();
                var window = new QuickPanelWindow();
                window.Apply(
                    settings with { WheelActions = enabledActions },
                    manualLockEnabled: enabled,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

                var canvas = Assert.IsType<Canvas>(
                    window.FindName("WheelCanvas"));
                var visibleActions = canvas.Children
                    .OfType<Button>()
                    .Where(button => button.Visibility == Visibility.Visible)
                    .ToArray();
                Assert.Equal(FixedActionNames.Length, visibleActions.Length);
                Assert.DoesNotContain(
                    visibleActions,
                    button => button.Name == action switch
                    {
                        WheelActionKind.RegionCapture => "RegionCaptureButton",
                        WheelActionKind.WindowCapture => "WindowCaptureButton",
                        WheelActionKind.MonitorCapture => "MonitorCaptureButton",
                        WheelActionKind.AiBrowser => "AiButton",
                        WheelActionKind.Notes => "NotesButton",
                        WheelActionKind.InputLock => "InputLockButton",
                        WheelActionKind.Settings => "SettingsButton",
                        WheelActionKind.TranslateSelection =>
                            "TranslateSelectionButton",
                        WheelActionKind.TranslateRegion =>
                            "TranslateRegionButton",
                        WheelActionKind.TranslateSubtitles =>
                            "TranslateSubtitlesButton",
                        WheelActionKind.ExtractRegionText =>
                            "ExtractRegionTextButton",
                        _ => throw new ArgumentOutOfRangeException(nameof(action))
                    });
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task TranslationWheelButtonsRaiseDistinctEvents()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                var raised = new List<string>();
                window.TranslateSelectionRequested +=
                    () => raised.Add("selection");
                window.TranslateRegionRequested +=
                    () => raised.Add("region");
                window.TranslateSubtitlesRequested +=
                    () => raised.Add("subtitles");
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");

                foreach (var (name, expected) in new[]
                         {
                             ("TranslateSelectionButton", "selection"),
                             ("TranslateRegionButton", "region"),
                             ("TranslateSubtitlesButton", "subtitles")
                         })
                {
                    var button = Assert.IsType<Button>(
                        window.FindName(name));
                    Assert.False(string.IsNullOrWhiteSpace(
                        System.Windows.Automation.AutomationProperties
                            .GetName(button)));
                    button.RaiseEvent(
                        new RoutedEventArgs(Button.ClickEvent));
                    Assert.Contains(expected, raised);
                }

                Assert.Equal(
                    ["selection", "region", "subtitles"],
                    raised);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task TranslationWheelButtonsUseDistinctBlueGreenAndSlateIcons()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");

                var expectedBrushes = new[]
                {
                    ("TranslateSelectionButton", "MenuBlueBrush"),
                    ("TranslateRegionButton", "MenuGreenBrush"),
                    ("TranslateSubtitlesButton", "MenuSlateBrush")
                };
                foreach (var (name, brushKey) in expectedBrushes)
                {
                    var button = Assert.IsType<Button>(
                        window.FindName(name));
                    var content = Assert.IsType<Grid>(button.Content);
                    // Every wheel row now paints through one sphere control, so the colour that used
                    // to sit on a flat Border has to reach the disc's base brush instead.
                    var icon = Assert.IsType<WheelIconDisc>(
                        content.Children[0]);
                    Assert.Same(
                        window.FindResource(brushKey),
                        icon.BaseBrush);
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task EmptyUnifiedWheelCollapsesWithoutCrashing()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with { WheelActions = [], ShowAudioInWheel = false },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                Assert.Equal(Visibility.Collapsed, scroller.Visibility);
                // An empty wheel has nothing to open: no row is visible, and the opening motion has
                // nothing to animate.
                Assert.Empty(
                    Assert.IsType<Canvas>(window.FindName("WheelCanvas"))
                        .Children
                        .OfType<Button>()
                        .Where(button => button.Visibility == Visibility.Visible));
                InvokePlayEntranceAnimation(window);
                Assert.Equal(Visibility.Collapsed, scroller.Visibility);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task OpeningWheelAddsOutwardPerItemTransition()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
                InvokePlayEntranceAnimation(window);

                var button = Assert.IsType<Button>(
                    window.FindName("RegionCaptureButton"));
                var transforms = Assert.IsType<TransformGroup>(
                    button.RenderTransform);

                // Three slots, in order: the fold tilt, the opening offset and the arc that bends
                // the fan. The arc is separate so a scroll never has to compete with the opening
                // animation for the same property.
                Assert.Equal(3, transforms.Children.Count);
                Assert.IsType<RotateTransform>(transforms.Children[0]);
                Assert.IsType<TranslateTransform>(transforms.Children[1]);
                Assert.IsType<TranslateTransform>(transforms.Children[2]);
                Assert.Equal(
                    new Point(0.5, 0.5),
                    button.RenderTransformOrigin);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpeningWheelFansOutFromTheOrb(bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var anchor = new Point(opensLeft ? 623 : 37, 280);
                InvokeArrangeMenu(window, anchor, opensLeft);
                InvokePlayEntranceAnimation(window);
                InvokeStartEntranceWheelMotion(window);

                var fanLayer = Assert.IsType<Canvas>(
                    window.FindName("WheelFanLayer"));
                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                Assert.True(fanLayer.IsAncestorOf(scroller));

                // The whole fan is measured from the sphere, so the opening scale pivots on the orb
                // instead of the drawer's bottom edge.
                Assert.Equal(
                    anchor.X / 660,
                    fanLayer.RenderTransformOrigin.X,
                    3);
                Assert.Equal(
                    anchor.Y / 560,
                    fanLayer.RenderTransformOrigin.Y,
                    3);

                // Rows travel from the orb outward on render transforms: nothing is re-positioned on
                // the canvas, so opening the wheel cannot invalidate a layout pass per frame.
                var viewportTop = Canvas.GetTop(scroller);
                var viewportBottom = viewportTop + scroller.Height;
                var rows = WheelRowButtons(window)
                    .Where(button =>
                    {
                        var bounds = WheelSurfaceBounds(window, button, inset: 0);
                        return bounds.Bottom >= viewportTop + 8 &&
                               bounds.Top <= viewportBottom - 8;
                    })
                    .ToArray();
                Assert.NotEmpty(rows);
                foreach (var row in rows)
                {
                    var translate = RowFoldTransform(row);
                    Assert.Equal(0, row.Opacity);
                    var toOrb = new Vector(
                        anchor.X - (Canvas.GetLeft(scroller) + Canvas.GetLeft(row) + (row.Width / 2)),
                        anchor.Y - (Canvas.GetTop(scroller) + Canvas.GetTop(row) + (row.Height / 2)));
                    var offset = new Vector(translate.X, translate.Y);
                    Assert.True(
                        offset.Length > 0,
                        $"Every row in the visible band must start pulled toward the orb ({row.Name}: {offset}).");
                    Assert.True(
                        Vector.Multiply(offset, toOrb) > 0,
                        "The starting offset must point at the sphere, not away from it.");
                }
                window.PrepareForScreenCapture();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task EntranceStartsAllVisualsOnlyAfterFirstComposition()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                window.Show();
                window.UpdateLayout();
                InvokeArrangeMenu(
                    window,
                    new Point(37, 280),
                    opensLeft: false);

                var menuRoot = Assert.IsType<Grid>(
                    window.FindName("MenuRoot"));
                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                var fanLayer = Assert.IsType<Canvas>(
                    window.FindName("WheelFanLayer"));
                var rendered = false;
                double menuOpacity = -1;
                double scrollerOpacity = -1;
                double fanOpacity = -1;
                EventHandler? onRendering = null;
                onRendering = (_, _) =>
                {
                    if (rendered)
                        return;
                    rendered = true;
                    menuOpacity = menuRoot.Opacity;
                    scrollerOpacity = scroller.Opacity;
                    fanOpacity = fanLayer.Opacity;
                    CompositionTarget.Rendering -= onRendering;
                };
                CompositionTarget.Rendering += onRendering;

                InvokePlayEntranceAnimation(window);
                PumpDispatcherUntil(() => rendered);

                Assert.True(rendered, "The first composition frame was not observed.");
                Assert.InRange(menuOpacity, 0, 0.01);
                Assert.InRange(fanOpacity, 0, 0.01);
                // The drawer used to fade on its own on top of the menu fade. One alpha pass is
                // enough, so the drawer now stays at full opacity inside the fading menu.
                Assert.Equal(1, scrollerOpacity);

                PumpDispatcherFor(TimeSpan.FromMilliseconds(320));
                Assert.True(
                    fanLayer.Opacity > 0.01,
                    "The fan must start only after the first composition frame.");
                Assert.All(
                    Assert.IsType<Canvas>(window.FindName("WheelCanvas"))
                        .Children
                        .OfType<Button>(),
                    row => Assert.True(row.Opacity >= 0));
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task ReopeningPanelReusesVisibleTransparentComposition()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                var orb = new PixelRect(
                    workArea.Left + 120,
                    workArea.Top + 320,
                    56,
                    56);

                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsVisible);
                Assert.True(window.IsPanelOpen);

                InvokeAnimatedHide(window);
                PumpDispatcherUntil(() => !window.IsPanelOpen);
                Assert.True(
                    window.IsVisible,
                    "The transparent composition surface must stay alive " +
                    "so DWM cannot replay the previous wheel frame.");
                Assert.False(window.IsPanelOpen);
                Assert.False(window.IsHitTestVisible);
                Assert.InRange(
                    Assert.IsType<Grid>(window.FindName("MenuRoot")).Opacity,
                    0,
                    0.001);
                Assert.InRange(
                    Assert.IsType<Grid>(
                        window.FindName("AnchorGlowSurface")).Opacity,
                    0,
                    0.001);
                Assert.InRange(
                    Assert.IsType<Canvas>(
                        window.FindName("WheelFanLayer")).Opacity,
                    0,
                    0.001);

                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsVisible);
                Assert.True(window.IsPanelOpen);
                Assert.True(window.IsHitTestVisible);
                Assert.InRange(
                    Assert.IsType<Canvas>(
                        window.FindName("WheelFanLayer")).Opacity,
                    0.999,
                    1);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task DeactivatedPanelCompletesWithTransparentComposition()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(
                    window,
                    new PixelRect(
                        workArea.Left + 120,
                        workArea.Top + 320,
                        56,
                        56));
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));

                InvokeDeactivated(window);
                PumpDispatcherUntil(() => !window.IsPanelOpen);

                Assert.True(window.IsVisible);
                Assert.False(window.IsPanelOpen);
                Assert.False(window.IsHitTestVisible);
                Assert.InRange(
                    Assert.IsType<Grid>(window.FindName("MenuRoot")).Opacity,
                    0,
                    0.001);
                Assert.InRange(
                    Assert.IsType<Grid>(
                        window.FindName("AnchorGlowSurface")).Opacity,
                    0,
                    0.001);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task TogglingOpenPanelCollapsesItInsteadOfReplayingEntrance()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                var orb = new PixelRect(
                    workArea.Left + 120,
                    workArea.Top + 320,
                    56,
                    56);

                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsPanelOpen);

                window.ToggleNear(window, orb);
                PumpDispatcherUntil(() => !window.IsPanelOpen);

                Assert.False(window.IsPanelOpen);
                Assert.InRange(
                    Assert.IsType<Canvas>(
                        window.FindName("WheelFanLayer")).Opacity,
                    0,
                    0.001);

                window.ToggleNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsPanelOpen);
                Assert.InRange(
                    Assert.IsType<Canvas>(
                        window.FindName("WheelFanLayer")).Opacity,
                    0.999,
                    1);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task ToggleStartedWhileOpenDoesNotReopenAfterDeactivation()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            QuickPanelWindow? window = null;
            try
            {
                window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                var orb = new PixelRect(
                    workArea.Left + 120,
                    workArea.Top + 320,
                    56,
                    56);

                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(window, orb);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsPanelOpen);

                InvokeDeactivated(window);
                PumpDispatcherUntil(() => !window.IsPanelOpen);
                Assert.False(window.IsPanelOpen);

                window.ToggleNear(
                    window,
                    orb,
                    panelWasOpenAtPress: true);
                PumpDispatcherFor(TimeSpan.FromMilliseconds(350));

                Assert.False(
                    window.IsPanelOpen,
                    "The release must honor the state captured on mouse-down.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task AnimatedCloseLeavesOnlyATransparentCompositionSurface()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var workArea = DisplayTopology.GetMonitors()
                    .First(monitor => monitor.IsPrimary)
                    .WorkArea;
                // A running instance of the app (or any other window) would otherwise close the
                // panel mid-test simply by taking activation.
                SuspendPanelAutoHide(window);
                window.ShowNear(
                    window,
                    new PixelRect(
                        workArea.Left + 120,
                        workArea.Top + 320,
                        56,
                        56));
                PumpDispatcherFor(TimeSpan.FromMilliseconds(500));
                Assert.True(window.IsVisible);
                Assert.True(window.IsPanelOpen);

                InvokeAnimatedHide(window);
                PumpDispatcherUntil(() => !window.IsPanelOpen);

                Assert.True(window.IsVisible);
                Assert.False(window.IsPanelOpen);
                Assert.False(
                    window.IsHitTestVisible,
                    "The quick panel must leave hit testing after its " +
                    "closing transition completes.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(5)),
            "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public async Task VisibleRowCountResizesTheDrawer(int rows)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    SettingsWithLaunchers(12) with
                    {
                        Wheel = new WheelSettings { VisibleRows = rows }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

                var scroller = Assert.IsType<ScrollViewer>(
                    window.FindName("WheelScroller"));
                Assert.Equal(WheelMetrics.ViewportHeight(rows), scroller.Height, 3);
                // Whatever the drawer's height, it stops short of the launcher dock.
                var bottom = Canvas.GetTop(scroller) + scroller.Height;
                Assert.True(bottom <= 488, $"The drawer reached {bottom}, past the dock at 488.");
                var clip = Assert.IsType<RectangleGeometry>(scroller.Clip);
                Assert.Equal(scroller.Height, clip.Rect.Height, 3);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task HidingTheLabelsCollapsesTheCapsuleAndCentresTheIcon()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    SettingsWithLaunchers(2) with
                    {
                        Wheel = new WheelSettings { ShowLabels = true }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
                var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
                var grid = Assert.IsType<Grid>(button.Content);
                var pill = Assert.Single(
                    grid.Children.OfType<FloatDesk.App.Views.WheelLabelPill>());
                Assert.Equal(50, grid.ColumnDefinitions[0].Width.Value);
                Assert.Equal(Visibility.Visible, ((Border)pill.Children[0]).Visibility);

                window.Apply(
                    SettingsWithLaunchers(2) with
                    {
                        Wheel = new WheelSettings { ShowLabels = false }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
                grid = Assert.IsType<Grid>(button.Content);
                // The icon column takes the whole row, so the disc centres itself instead of
                // hugging the left edge of an otherwise empty button.
                Assert.Equal(GridUnitType.Star, grid.ColumnDefinitions[0].Width.GridUnitType);
                Assert.Equal(
                    Visibility.Collapsed,
                    ((Border)Assert.Single(
                        grid.Children.OfType<FloatDesk.App.Views.WheelLabelPill>()).Children[0]).Visibility);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrbGapPushesTheDrawerAwayFromTheSphere(bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    SettingsWithLaunchers(2),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var anchor = new Point(opensLeft ? 623 : 37, 280);
                InvokeArrangeMenu(window, anchor, opensLeft);
                var scroller = Assert.IsType<ScrollViewer>(window.FindName("WheelScroller"));
                var before = Canvas.GetLeft(scroller);

                window.Apply(
                    SettingsWithLaunchers(2) with
                    {
                        Wheel = new WheelSettings { OrbGap = 80 }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, anchor, opensLeft);
                var after = Canvas.GetLeft(scroller);

                // More gap always means further from the orb: rightwards when the wheel is on the
                // left of the sphere, leftwards when it is on the right.
                Assert.Equal(
                    80 - WheelMetrics.DefaultOrbGap,
                    opensLeft ? before - after : after - before,
                    3);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Theory(Timeout = 10_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WheelBandRunsFromTheSphereRimToTheCapsules(bool opensLeft)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    SettingsWithLaunchers(2),
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                InvokeArrangeMenu(window, new Point(opensLeft ? 623 : 37, 280), opensLeft);

                var scroller = Assert.IsType<ScrollViewer>(window.FindName("WheelScroller"));
                var band = Assert.IsType<Border>(window.FindName("WheelInputBand"));
                Assert.Equal(Canvas.GetTop(scroller), Canvas.GetTop(band), 1);
                Assert.Equal(scroller.Height, band.Height, 1);
                var anchorX = opensLeft ? 623 : 37;
                var expected = WheelMetrics.InputBand(
                    anchorX,
                    orbHalfWidth: 28,
                    opensLeft,
                    Canvas.GetLeft(scroller));
                Assert.Equal(expected.Left, Canvas.GetLeft(band), 1);
                Assert.Equal(expected.Width, band.Width, 1);
                if (opensLeft)
                {
                    // The sphere is on the right, so the band starts at the drawer's far edge and ends
                    // on the sphere's rim.
                    Assert.Equal(Canvas.GetLeft(scroller), Canvas.GetLeft(band), 1);
                    Assert.Equal(623 - 28, Canvas.GetLeft(band) + band.Width, 1);
                }
                else
                {
                    // Mirror image: starts on the sphere's rim, ends with the drawer's far edge.
                    Assert.Equal(37 + 28, Canvas.GetLeft(band), 1);
                    Assert.Equal(
                        Canvas.GetLeft(scroller) + WheelMetrics.ViewportWidth,
                        Canvas.GetLeft(band) + band.Width,
                        1);
                    Assert.True(
                        Canvas.GetLeft(band) + band.Width >=
                        Canvas.GetLeft(scroller) + WheelMetrics.RowRail + WheelMetrics.RowWidth,
                        "The band must cover the capsules.");
                }
                Assert.True(
                    band.Background is not null &&
                    band.Background is not System.Windows.Media.SolidColorBrush { Color.A: 0 },
                    "The band has to paint a pixel: a layered window with zero alpha is not on screen " +
                    "as far as Windows is concerned, so it could not take a wheel notch.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task TheEmptyGlassAroundTheRowsStillTakesTheWheel()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var scroller = CreateScrollableWheelWindow(out var window);
                var band = Assert.IsType<Border>(window.FindName("WheelInputBand"));
                var notch = new System.Windows.Input.MouseWheelEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice,
                    Environment.TickCount,
                    -120)
                {
                    RoutedEvent = UIElement.PreviewMouseWheelEvent
                };

                band.RaiseEvent(notch);

                // Claiming the notch is the point: an unhandled one falls through to the desktop and
                // the strip between the sphere and the icons reads as dead.
                Assert.True(notch.Handled, "The band must claim the wheel notch.");
                PumpDispatcherFor(TimeSpan.FromMilliseconds(400));
                scroller.UpdateLayout();
                Assert.True(
                    scroller.VerticalOffset > 1,
                    $"The drawer should have scrolled, but the offset is {scroller.VerticalOffset}.");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    /// <summary>
    /// Windows hit tests a per-pixel-alpha layered window by the alpha of the composited pixel, so a
    /// region that paints nothing is not there: the wheel notch and the click both go to whatever is
    /// behind the panel. Every pixel of the band therefore has to carry a non-zero alpha — one step is
    /// enough and invisible — or the glass between the rows reads as dead input.
    /// </summary>
    [Fact(Timeout = 20_000)]
    public async Task TheWholeWheelBandIsPaintedSoTheOsCanDeliverInput()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                try
                {
                    window.Apply(
                        SettingsWithLaunchers(6),
                        manualLockEnabled: false,
                        inputStatus: "等待前台应用");
                    InvokeArrangeMenu(window, new Point(37, 240), opensLeft: false);
                    window.Show();
                    window.UpdateLayout();
                    var band = Assert.IsType<Border>(window.FindName("WheelInputBand"));
                    // The entrance animation is clock-driven and does not run in a test, so the layers
                    // are lifted by hand: what is measured is the painted surface, not the fade.
                    Assert.IsType<Grid>(window.FindName("MenuRoot")).Opacity = 1;
                    Assert.IsType<Canvas>(window.FindName("WheelFanLayer")).Opacity = 1;
                    window.UpdateLayout();
                    var bandBounds = band
                        .TransformToAncestor(window)
                        .TransformBounds(new Rect(0, 0, band.Width, band.Height));
                    Assert.True(bandBounds.Width > 200 && bandBounds.Height > 300,
                        $"The band should span the wheel, but it is {bandBounds.Width:0}x{bandBounds.Height:0}.");

                    var root = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
                    window.Content = null;
                    root.Measure(new Size(896, 796));
                    root.Arrange(new Rect(0, 0, 896, 796));
                    root.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        896,
                        796,
                        96,
                        96,
                        PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var stride = 896 * 4;
                    var pixels = new byte[stride * 796];
                    bitmap.CopyPixels(pixels, stride, 0);

                    var holes = new List<string>();
                    for (var y = (int)bandBounds.Top + 2; y < bandBounds.Bottom - 2; y += 6)
                    {
                        for (var x = (int)bandBounds.Left + 2; x < bandBounds.Right - 2; x += 6)
                        {
                            var alpha = pixels[(y * stride) + (x * 4) + 3];
                            if (alpha == 0)
                                holes.Add($"{x},{y}");
                        }
                    }
                    Assert.True(
                        holes.Count == 0,
                        $"{holes.Count} pixels of the wheel band are fully transparent, so Windows would " +
                        $"route the wheel and the clicks past the panel there. First: " +
                        $"{string.Join(" ", holes.Take(8))}.");
                }
                finally
                {
                    // The window has to be gone before this thread ends: a half-closed one keeps its
                    // handle, and the next test's panel is deactivated by it as soon as it activates.
                    window.Close();
                    PumpDispatcherFor(TimeSpan.FromMilliseconds(150));
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    /// <summary>
    /// A click has to land anywhere on a row, not only on the disc or the capsule. The template used to
    /// be a Grid with no background, which is invisible to hit testing, so the seam between the icon and
    /// its name and the margins around the capsule swallowed the click and the app never launched.
    /// </summary>
    [Fact(Timeout = 20_000)]
    public async Task EveryPointOfARowBelongsToTheRow()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                try
                {
                    window.Apply(
                        SettingsWithLaunchers(6),
                        manualLockEnabled: false,
                        inputStatus: "等待前台应用");
                    InvokeArrangeMenu(window, new Point(37, 240), opensLeft: false);
                    window.Show();
                    window.UpdateLayout();
                    var scroller = Assert.IsType<ScrollViewer>(window.FindName("WheelScroller"));
                var drawer = scroller
                    .TransformToAncestor(window)
                    .TransformBounds(new Rect(0, 0, scroller.Width, scroller.Height));
                var rows = WheelRowButtons(window).ToArray();
                Assert.True(rows.Length >= 4, "The wheel needs rows to measure.");

                var misses = new List<string>();
                foreach (var row in rows)
                {
                    var bounds = row
                        .TransformToAncestor(window)
                        .TransformBounds(new Rect(0, 0, row.Width, row.Height));
                    bounds.Intersect(drawer);
                    if (bounds.Width < 40 || bounds.Height < 20)
                        continue;
                    // Nine points: both edges, the middle and the diagonals of the visible part.
                    foreach (var fractionX in new[] { 0.03, 0.5, 0.97 })
                    {
                        foreach (var fractionY in new[] { 0.05, 0.5, 0.95 })
                        {
                            var point = new Point(
                                bounds.Left + (bounds.Width * fractionX),
                                bounds.Top + (bounds.Height * fractionY));
                            var hit = window.InputHitTest(point) as DependencyObject;
                            if (!BelongsTo(hit, row))
                            {
                                misses.Add(
                                    $"{row.Name}@{point.X:0},{point.Y:0} -> {hit?.GetType().Name ?? "null"}");
                            }
                        }
                    }
                }
                    Assert.True(
                        misses.Count == 0,
                        $"{misses.Count} points on a row do not reach the row's button, so a click " +
                        $"there does nothing: {string.Join("; ", misses.Take(6))}.");
                }
                finally
                {
                    // Same teardown as above: a window that is only asked to close still holds a handle
                    // on this thread, and the next test's panel loses activation to it.
                    window.Close();
                    PumpDispatcherFor(TimeSpan.FromMilliseconds(150));
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static bool BelongsTo(DependencyObject? hit, DependencyObject ancestor)
    {
        for (var node = hit; node is not null; node = Parent(node))
        {
            if (ReferenceEquals(node, ancestor))
                return true;
        }
        return false;
    }

    private static DependencyObject? Parent(DependencyObject node) =>
        node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
            ? System.Windows.Media.VisualTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);

    [Fact(Timeout = 10_000)]
    public async Task FoldOpeningStacksEveryRowOnAHingeBelowTheOrb()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new QuickPanelWindow();
                window.Apply(
                    SettingsWithLaunchers(6) with
                    {
                        Wheel = new WheelSettings
                        {
                            UnfoldStyle = WheelUnfoldStyle.Fan,
                            VisibleRows = 8
                        }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                var anchor = new Point(37, 240);
                InvokeArrangeMenu(window, anchor, opensLeft: false);
                InvokePlayEntranceAnimation(window);
                InvokeStartEntranceWheelMotion(window);

                var scroller = Assert.IsType<ScrollViewer>(window.FindName("WheelScroller"));
                var viewportTop = Canvas.GetTop(scroller);
                var viewportBottom = viewportTop + scroller.Height;
                var rows = WheelRowButtons(window)
                    .Where(button =>
                    {
                        var bounds = WheelSurfaceBounds(window, button, inset: 0);
                        return bounds.Bottom >= viewportTop + 8 &&
                               bounds.Top <= viewportBottom - 8;
                    })
                    .ToArray();
                Assert.True(rows.Length >= 4, "The fan needs several rows to be worth measuring.");

                // The hinge is the bottom row's slot: the whole fan starts stacked there.
                var hingeY = rows.Max(row =>
                    Canvas.GetTop(scroller) + Canvas.GetTop(row) + (row.Height / 2));
                for (var index = 0; index < rows.Length; index++)
                {
                    var row = rows[index];
                    var center = new Point(
                        Canvas.GetLeft(scroller) + Canvas.GetLeft(row) + (row.Width / 2),
                        Canvas.GetTop(scroller) + Canvas.GetTop(row) + (row.Height / 2));
                    var fold = RowFoldTransform(row);
                    Assert.True(
                        Math.Abs(hingeY - (center.Y + fold.Y)) < 1,
                        $"Row {index} ('{row.Name}') should start on the hinge: " +
                        $"slotY={center.Y:0.##}, foldY={fold.Y:0.##}, " +
                        $"landed={center.Y + fold.Y:0.##}, hinge={hingeY:0.##}.");
                    // The bottom row is the hinge itself, so it is the only blade that neither
                    // travels nor turns; every other blade swings in from below.
                    if (Math.Abs(center.Y - hingeY) > 1)
                    {
                        Assert.True(fold.Y > 0, "Rows above the hinge start below their slot.");
                        Assert.NotEqual(0, ((RotateTransform)
                            Assert.IsType<TransformGroup>(row.RenderTransform).Children[0]).Angle);
                    }
                    Assert.True(
                        fold.HasAnimatedProperties,
                        "Every blade has to be carried by its own animation, not parked on the hinge.");
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static void SuspendPanelAutoHide(QuickPanelWindow window) =>
        typeof(QuickPanelWindow)
            .GetField(
                "_autoHideOnDeactivate",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!
            .SetValue(window, false);

    private static AppSettings SettingsWithLaunchers(int count) =>
        AppSettings.CreateDefault() with
        {
            Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false),
            Launchers = Enumerable.Range(0, count)
                .Select(index => new LauncherItem(
                    Guid.NewGuid(),
                    $"应用 {index + 1}",
                    LauncherKind.Exe,
                    $@"C:/Apps/row{index}.exe",
                    [],
                    null,
                    index,
                    ShowInWheel: true))
                .ToArray()
        };

    private static void InvokeArrangeMenu(
        QuickPanelWindow window,
        Point anchor,
        bool opensLeft)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "ArrangeMenu",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "ArrangeMenu was not found.");
        method.Invoke(window, [anchor, opensLeft]);
    }

    private static void InvokePlayEntranceAnimation(
        QuickPanelWindow window)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "PlayEntranceAnimation",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "PlayEntranceAnimation was not found.");
        method.Invoke(window, null);
    }

    private static void InvokeStartEntranceWheelMotion(
        QuickPanelWindow window)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "StartEntranceWheelMotion",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "StartEntranceWheelMotion was not found.");
        method.Invoke(window, null);
    }

    private static void InvokeAnimatedHide(QuickPanelWindow window)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "HideAnimated",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public)
            ?? throw new InvalidOperationException(
                "HideAnimated was not found.");
        method.Invoke(window, null);
    }

    private static void InvokeDeactivated(QuickPanelWindow window)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "OnDeactivated",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic,
            binder: null,
            types: [typeof(object), typeof(EventArgs)],
            modifiers: null)
            ?? throw new InvalidOperationException(
                "OnDeactivated was not found.");
        var autoHide = typeof(QuickPanelWindow).GetField("_autoHideOnDeactivate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var previous = autoHide.GetValue(window);
        // Unrelated native activation remains suspended, but this explicit event
        // must exercise the production auto-hide path rather than the test guard.
        autoHide.SetValue(window, true);
        try { method.Invoke(window, [window, EventArgs.Empty]); }
        finally { autoHide.SetValue(window, previous); }
    }

    private static void InvokeSmoothWheelScroll(
        QuickPanelWindow window,
        int delta)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "BeginSmoothWheelScroll",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "BeginSmoothWheelScroll was not found.");
        method.Invoke(window, [delta]);
    }

    private static ScrollViewer CreateScrollableWheelWindow(
        out QuickPanelWindow window)
    {
        window = new QuickPanelWindow();
        var wheelApps = Enumerable.Range(0, 16)
            .Select(index => new LauncherItem(
                Guid.NewGuid(),
                $"滚动应用 {index + 1}",
                LauncherKind.Exe,
                $@"C:\Apps\scroll{index}.exe",
                [],
                null,
                index,
                ShowInWheel: true))
            .ToArray();
        window.Apply(
            (AppSettings.CreateDefault() with { Brightness = new(ShowBrightnessInWheel: false, ShowNightModeInWheel: false) }) with
            {
                Launchers = wheelApps
            },
            manualLockEnabled: false,
            inputStatus: "等待前台应用");
        InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
        window.Show();
        window.Measure(new Size(660, 560));
        window.Arrange(new Rect(0, 0, 660, 560));
        window.UpdateLayout();

        var scroller = Assert.IsType<ScrollViewer>(
            window.FindName("WheelScroller"));
        scroller.ApplyTemplate();
        scroller.Measure(new Size(380, 420));
        scroller.Arrange(new Rect(0, 0, 380, 420));
        scroller.UpdateLayout();
        Assert.True(
            scroller.ScrollableHeight > 120,
            "The test wheel must have enough overflow for smooth scrolling.");
        return scroller;
    }

    private static void PumpDispatcherFor(TimeSpan duration)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (stopwatch.Elapsed < duration)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(
                DispatcherPriority.Background,
                Dispatcher.CurrentDispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }

    private static void PumpDispatcherUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(
                DispatcherPriority.Background,
                Dispatcher.CurrentDispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }

    /// <summary>
    /// Every row that can appear in the wheel: the built-in actions live in the window's canvas and
    /// the launcher, audio and brightness rows live in the drawer's canvas.
    /// </summary>
    private static Button[] WheelRowButtons(QuickPanelWindow window)
    {
        string[] fixedRows =
        [
            "RegionCaptureButton",
            "WindowCaptureButton",
            "MonitorCaptureButton",
            "AiButton",
            "AssistantButton",
            "NotesButton",
            "InputLockButton",
            "SettingsButton",
            "TranslateSelectionButton",
            "TranslateRegionButton",
            "TranslateSubtitlesButton",
            "ExtractRegionTextButton",
            "DesktopSessionsButton",
            "RunDesktopTaskButton"
        ];
        var actions = fixedRows
            .Select(name => window.FindName(name))
            .OfType<Button>()
            .Where(button => button.Visibility == Visibility.Visible);
        var dynamicRows = Assert.IsType<Canvas>(window.FindName("WheelCanvas"))
            .Children
            .OfType<Button>()
            .Where(button => button.Visibility == Visibility.Visible);
        return [.. actions, .. dynamicRows];
    }

    private static TranslateTransform RowFoldTransform(Button row) =>
        Assert.IsType<TransformGroup>(row.RenderTransform)
            .Children
            .OfType<TranslateTransform>()
            .First();

    private static TranslateTransform RowArcTransform(Button row) =>
        Assert.IsType<TransformGroup>(row.RenderTransform)
            .Children
            .OfType<TranslateTransform>()
            .Last();

    private static double RowArcOffset(Button row) => RowArcTransform(row).X;

    private static Rect SurfaceBounds(
        FrameworkElement element,
        double inset)
    {
        var width = element.Width;
        var height = element.Height;
        if (double.IsNaN(width))
            width = element.ActualWidth;
        if (double.IsNaN(height))
            height = element.ActualHeight;
        var left = Canvas.GetLeft(element);
        var top = Canvas.GetTop(element);
        Assert.False(double.IsNaN(left));
        Assert.False(double.IsNaN(top));
        return new Rect(
            left + inset,
            top + inset,
            Math.Max(1, width - (inset * 2)),
            Math.Max(1, height - (inset * 2)));
    }

    private static Rect WheelSurfaceBounds(
        QuickPanelWindow window,
        FrameworkElement element,
        double inset)
    {
        var scroller = Assert.IsType<ScrollViewer>(
            window.FindName("WheelScroller"));
        var left = Canvas.GetLeft(scroller) +
                   Canvas.GetLeft(element) -
                   scroller.HorizontalOffset;
        var top = Canvas.GetTop(scroller) +
                  Canvas.GetTop(element) -
                  scroller.VerticalOffset;
        return new Rect(
            left + inset,
            top + inset,
            Math.Max(1, element.Width - (inset * 2)),
            Math.Max(1, element.Height - (inset * 2)));
    }

    private static bool IsFullyInsideWheelViewport(
        QuickPanelWindow window,
        string elementName)
    {
        var element = Assert.IsAssignableFrom<FrameworkElement>(
            window.FindName(elementName));
        var scroller = Assert.IsType<ScrollViewer>(
            window.FindName("WheelScroller"));
        var top = Canvas.GetTop(element);
        var height = element.Height;
        var viewportTop = scroller.VerticalOffset;
        var viewportBottom = viewportTop + scroller.Height;
        return top >= viewportTop - 0.1 &&
               top + height <= viewportBottom + 0.1;
    }

    private static void AssertNoKeyboardFocusTrigger(
        FrameworkElement owner,
        string styleKey)
    {
        var style = Assert.IsType<Style>(owner.FindResource(styleKey));
        var templateSetter = Assert.Single(
            style.Setters.OfType<Setter>(),
            setter => setter.Property == Control.TemplateProperty);
        var template = Assert.IsType<ControlTemplate>(templateSetter.Value);
        Assert.DoesNotContain(
            template.Triggers.OfType<Trigger>(),
            trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty);
    }

    private sealed class NullIconProvider : ILauncherIconProvider
    {
        public Task<ImageSource?> GetAsync(
            LauncherItem item,
            CancellationToken cancellationToken) =>
            Task.FromResult<ImageSource?>(null);
    }
}
