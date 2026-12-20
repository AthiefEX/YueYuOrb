using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using FloatDesk.App;
using FloatDesk.App.Launcher;
using FloatDesk.App.ViewModels;
using FloatDesk.App.Views;
using FloatDesk.Core;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;
using FloatDesk.Core.Translation;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class WheelCustomizationRegressionTests
{
    [Theory]
    [InlineData(WheelRowStyle.UnifiedPill, AppTheme.Light)]
    [InlineData(WheelRowStyle.UnifiedPill, AppTheme.Dark)]
    [InlineData(WheelRowStyle.RefinedDual, AppTheme.Light)]
    [InlineData(WheelRowStyle.RefinedDual, AppTheme.Dark)]
    public Task ZeroOpacityRemovesBorderSheenAndShadowCompletely(WheelRowStyle rowStyle, AppTheme theme) => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    General = new GeneralSettings(false, theme),
                    Wheel = new WheelSettings
                    {
                        RowStyle = rowStyle,
                        LabelOpacityLight = 0,
                        LabelOpacityDark = 0
                    }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

            var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
            var grid = Assert.IsType<Grid>(button.Content);
            var pill = Assert.Single(grid.Children.OfType<WheelLabelPill>());
            var glass = Assert.IsType<Border>(pill.Children[0]);
            var inner = Assert.IsType<Grid>(glass.Child);
            var sheen = Assert.IsType<Border>(inner.Children[0]);

            if (rowStyle == WheelRowStyle.UnifiedPill)
            {
                Assert.Equal(0, Assert.IsType<SolidColorBrush>(WheelRowChrome.GetShellBackground(button)).Color.A);
                Assert.Equal(0, Assert.IsType<SolidColorBrush>(WheelRowChrome.GetShellBorderBrush(button)).Color.A);
                Assert.Null(WheelRowChrome.GetShellEffect(button));
                Assert.True(Assert.IsType<SolidColorBrush>(WheelRowChrome.GetShellHoverBackground(button)).Color.A > 0);
            }
            else
            {
                Assert.Equal(0, Assert.IsType<SolidColorBrush>(glass.Background).Color.A);
                Assert.Equal(0, Assert.IsType<SolidColorBrush>(glass.BorderBrush).Color.A);
                Assert.Equal(new Thickness(0), glass.BorderThickness);
                Assert.Equal(Visibility.Collapsed, sheen.Visibility);
                Assert.Null(pill.Effect);
            }
        }
        finally { window.Close(); }
    });

    private static readonly int[] SizePercentSamples = [80, 100, 130];

    [Fact]
    public Task UnifiedPillScalesCapsuleHeightAndRadiusWithLabelSizePercent() => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            var heights = new List<double>();
            var radii = new List<double>();
            foreach (var sizePercent in SizePercentSamples)
            {
                window.Apply(
                    AppSettings.CreateDefault() with
                    {
                        Wheel = new WheelSettings
                        {
                            RowStyle = WheelRowStyle.UnifiedPill,
                            LabelSizePercent = sizePercent
                        }
                    },
                    manualLockEnabled: false,
                    inputStatus: "测试");
                InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

                var button = Assert.IsType<Button>(window.FindName("AiButton"));
                var disc = Assert.Single(Assert.IsType<Grid>(button.Content).Children.OfType<WheelIconDisc>());
                var height = WheelRowChrome.GetShellHeight(button);
                var radius = WheelRowChrome.GetShellCornerRadius(button).TopLeft;

                Assert.Equal(WheelMetrics.RowWidth, button.Width);
                Assert.Equal(WheelMetrics.RowHeight, button.Height);
                Assert.Equal(42, disc.Diameter);
                Assert.InRange(height, 36, WheelMetrics.RowHeight - 1);
                Assert.Equal(height / 2, radius, 3);
                heights.Add(height);
                radii.Add(radius);
            }

            Assert.True(heights[0] < heights[1] && heights[1] < heights[2],
                $"Expected strictly growing shell heights across 80/100/130%, got {string.Join(", ", heights)}.");
            Assert.True(radii[0] < radii[1] && radii[1] < radii[2]);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task MinimalGlassFollowsPillTintAndInsetsLauncherIcon() => RunSta(() =>
    {
        var launcher = new LauncherItem(
            Guid.NewGuid(),
            "测试应用",
            LauncherKind.Exe,
            @"C:\Apps\demo.exe",
            [],
            null,
            0,
            ShowInWheel: true);
        var window = new QuickPanelWindow();
        try
        {
            Color ReadBaseColor(string hex, int opacity)
            {
                window.Apply(
                    AppSettings.CreateDefault() with
                    {
                        General = new GeneralSettings(false, AppTheme.Dark),
                        Launchers = [launcher],
                        Wheel = new WheelSettings
                        {
                            RowStyle = WheelRowStyle.RefinedDual,
                            IconStyle = WheelIconStyle.MinimalGlass,
                            LabelColorDark = hex,
                            LabelOpacityDark = opacity
                        }
                    },
                    manualLockEnabled: false,
                    inputStatus: "测试");
                var canvas = Assert.IsType<Canvas>(window.FindName("WheelCanvas"));
                var launcherButton = Assert.Single(canvas.Children.OfType<Button>(), b => b.Tag is LauncherItem);
                var disc = Assert.Single(Assert.IsType<Grid>(launcherButton.Content).Children.OfType<WheelIconDisc>());
                var contentHost = Assert.IsType<Grid>(disc.Children[1]);
                var viewbox = Assert.IsType<Viewbox>(Assert.Single(contentHost.Children));
                Assert.Equal(Stretch.Uniform, viewbox.Stretch);
                Assert.InRange(viewbox.Width, 42 * 0.72, 42 * 0.80);
                Assert.Equal(viewbox.Width, viewbox.Height, 3);
                return Assert.IsType<SolidColorBrush>(Assert.IsType<Ellipse>(disc.Children[0]).Fill).Color;
            }

            var lowDark = ReadBaseColor("#0F1217", 20);
            var highCoral = ReadBaseColor("#FF5A6E", 85);

            Assert.True(highCoral.A > lowDark.A, "MinimalGlass fill alpha should respond to pill opacity.");
            Assert.True(highCoral.R > lowDark.R + 40, "MinimalGlass fill tint should respond to pill color.");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task HoverAppliesAndRestoresFillWhileKeepingThreeButtonTransforms() => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    General = new GeneralSettings(false, AppTheme.Dark),
                    Wheel = new WheelSettings
                    {
                        RowStyle = WheelRowStyle.UnifiedPill,
                        LabelOpacityDark = 0
                    }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

            var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
            button.ApplyTemplate();
            var shell = Assert.IsType<Border>(button.Template.FindName("RowShell", button));
            var motion = typeof(QuickPanelWindow)
                .GetMethod("EnsureRowMotion", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [button])!;
            var setHovered = typeof(QuickPanelWindow)
                .GetMethod("SetRowHovered", BindingFlags.Static | BindingFlags.NonPublic)!;

            setHovered.Invoke(null, [button, motion, true]);
            Assert.True(Assert.IsType<SolidColorBrush>(shell.Background).Color.A > 0);
            setHovered.Invoke(null, [button, motion, false]);
            Assert.Equal(0, Assert.IsType<SolidColorBrush>(shell.Background).Color.A);

            var group = Assert.IsType<TransformGroup>(button.RenderTransform);
            Assert.Equal(3, group.Children.Count);

            // Also check RefinedDual pill hover highlight & restore.
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    General = new GeneralSettings(false, AppTheme.Light),
                    Wheel = new WheelSettings
                    {
                        RowStyle = WheelRowStyle.RefinedDual,
                        LabelOpacityLight = 0
                    }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
            var pill = Assert.Single(Assert.IsType<Grid>(button.Content).Children.OfType<WheelLabelPill>());
            var glass = Assert.IsType<Border>(pill.Children[0]);
            pill.SetHovered(true);
            Assert.True(Assert.IsType<SolidColorBrush>(glass.Background).Color.A > 0);
            pill.SetHovered(false);
            Assert.Equal(0, Assert.IsType<SolidColorBrush>(glass.Background).Color.A);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task UnifiedPillAlignsTowardsArcIndicatorWhenOpeningLeft() => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    Wheel = new WheelSettings { RowStyle = WheelRowStyle.UnifiedPill }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));

            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
            Assert.Equal(HorizontalAlignment.Left, button.HorizontalContentAlignment);

            InvokeArrangeMenu(window, new Point(623, 280), opensLeft: true);
            Assert.Equal(HorizontalAlignment.Right, button.HorizontalContentAlignment);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(AppTheme.Light, false)]
    [InlineData(AppTheme.Dark, true)]
    public Task SettingsWindowAutoSelectsActiveWheelPillThemeTab(AppTheme theme, bool expectDark) => RunSta(() =>
    {
        EnsureApplicationResources(theme);
        var settings = AppSettings.CreateDefault() with
        {
            General = new GeneralSettings(false, theme)
        };
        var window = new SettingsWindow(
            new FixedCoordinator(settings),
            new AppDataPaths(),
            currentAppPath: null,
            new DummyCredentials(),
            new DummyProviders(),
            () => []);
        try
        {
            var tabs = Assert.IsType<TabControl>(window.FindName("WheelPillThemeTabs"));
            var lightTab = Assert.IsType<TabItem>(window.FindName("WheelPillLightTab"));
            var darkTab = Assert.IsType<TabItem>(window.FindName("WheelPillDarkTab"));

            Assert.Same(expectDark ? darkTab : lightTab, tabs.SelectedItem);
            Assert.Equal(expectDark ? "浅色模式" : "浅色模式（当前）", lightTab.Header);
            Assert.Equal(expectDark ? "深色模式（当前）" : "深色模式", darkTab.Header);

            var vm = Assert.IsType<SettingsViewModel>(window.DataContext);
            vm.ThemeIndex = (int)(expectDark ? AppTheme.Light : AppTheme.Dark);
            Assert.Same(expectDark ? lightTab : darkTab, tabs.SelectedItem);
            Assert.Equal(expectDark ? "浅色模式（当前）" : "浅色模式", lightTab.Header);
            Assert.Equal(expectDark ? "深色模式" : "深色模式（当前）", darkTab.Header);

            var otherTheme = expectDark ? AppTheme.Light : AppTheme.Dark;
            ThemeService.Apply(otherTheme);
            Assert.Same(expectDark ? lightTab : darkTab, tabs.SelectedItem);

            ThemeService.Apply(theme);
            Assert.Same(expectDark ? darkTab : lightTab, tabs.SelectedItem);
        }
        finally { window.Close(); }
    });

    private static void EnsureApplicationResources(AppTheme theme)
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (app.Resources.MergedDictionaries.Count == 0)
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Absolute)
            });
        }
        ThemeService.Apply(theme);
    }

    [Theory]
    [InlineData(OrbAppearanceStyle.CloudMoon)]
    [InlineData(OrbAppearanceStyle.ClassicEmerald)]
    public Task CrystalModeUsesTranslucentOpticalCoreAndHidesDuplicateCloudMoonRim(OrbAppearanceStyle style) => RunSta(() =>
    {
        var orb = new OrbWindow(
            () => { }, _ => { }, () => { }, () => { }, () => { },
            () => { }, () => { }, () => { },
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"missing-orb-{Guid.NewGuid():N}.png"));
        try
        {
            var defaults = AppSettings.CreateDefault();
            orb.ApplySettings(defaults with
            {
                Orb = defaults.Orb with
                {
                    DisplayMode = OrbDisplayMode.Crystal,
                    AppearanceStyle = style
                }
            });

            var circle = Assert.IsType<Ellipse>(orb.FindName("OrbCircle"));
            var fill = Assert.IsType<RadialGradientBrush>(circle.Fill);
            Assert.True(fill.GradientStops[0].Color.A < byte.MaxValue,
                "Crystal mode should use a translucent optical core gradient.");
            Assert.Equal(Visibility.Collapsed, Assert.IsType<Ellipse>(orb.FindName("CloudMoonRim")).Visibility);
        }
        finally { orb.Close(); }
    });

    [Fact]
    public Task FanUnfoldAnimatesLayerScaleBackToOneAndReleasesRowCacheOnFinish() => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    Wheel = new WheelSettings { UnfoldStyle = WheelUnfoldStyle.Fan }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
            typeof(QuickPanelWindow).GetMethod("PrepareEntranceVisuals", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            typeof(QuickPanelWindow).GetMethod("StartEntranceWheelMotion", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);

            var fanScale = Assert.IsType<ScaleTransform>(
                typeof(QuickPanelWindow).GetField("_wheelFanScale", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window));
            Assert.True(fanScale.HasAnimatedProperties, "Fan unfold must animate _wheelFanScale back to 1.0.");

            var regionButton = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
            Assert.IsType<BitmapCache>(regionButton.CacheMode);

            typeof(QuickPanelWindow).GetMethod("ClearWheelUnfold", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            Assert.False(fanScale.HasAnimatedProperties);
            Assert.Equal(1, fanScale.ScaleX, 4);
            Assert.Equal(1, fanScale.ScaleY, 4);
            Assert.Null(regionButton.CacheMode);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(WheelUnfoldStyle.Fan)]
    [InlineData(WheelUnfoldStyle.Radial)]
    public Task SymmetricDismissalAnimatesRowsAndArcThenCleansUp(WheelUnfoldStyle unfoldStyle) => RunSta(() =>
    {
        var launchers = Enumerable.Range(0, 12).Select(i => new LauncherItem(
            Guid.NewGuid(), $"应用 {i + 1}", LauncherKind.Exe, $@"C:\Apps\a{i}.exe", [], null, i, ShowInWheel: true)).ToArray();
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    Launchers = launchers,
                    Wheel = new WheelSettings { UnfoldStyle = unfoldStyle, VisibleRows = 5 }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
            typeof(QuickPanelWindow).GetMethod("SetPanelOpenState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [true]);
            typeof(QuickPanelWindow).GetMethod("ResetMotionVisuals", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);

            window.HideAnimated();
            if (!SystemParameters.ClientAreaAnimation)
            {
                Assert.False(window.IsPanelOpen);
                return;
            }

            var fanScale = Assert.IsType<ScaleTransform>(
                typeof(QuickPanelWindow).GetField("_wheelFanScale", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window));
            var arcScale = Assert.IsType<ScaleTransform>(
                typeof(QuickPanelWindow).GetField("_wheelArcScale", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window));
            var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
            var transforms = Assert.IsType<TransformGroup>(button.RenderTransform);
            var fold = Assert.IsType<TranslateTransform>(transforms.Children[1]);

            Assert.Equal(3, transforms.Children.Count);
            Assert.True(fanScale.HasAnimatedProperties);
            Assert.True(arcScale.HasAnimatedProperties);
            Assert.True(fold.HasAnimatedProperties);
            Assert.IsType<BitmapCache>(button.CacheMode);

            typeof(QuickPanelWindow).GetMethod("CompleteDismissal", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            Assert.False(window.IsPanelOpen);
            Assert.Equal(1, fanScale.ScaleX, 4);
            Assert.Equal(1, arcScale.ScaleY, 4);
            Assert.Null(button.CacheMode);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task OverflowingWheelAppliesSphericalDepthScaleOnRowShellWhileKeepingThreeButtonTransforms() => RunSta(() =>
    {
        var launchers = Enumerable.Range(0, 12).Select(i => new LauncherItem(
            Guid.NewGuid(), $"应用 {i + 1}", LauncherKind.Exe, $@"C:\Apps\d{i}.exe", [], null, i, ShowInWheel: true)).ToArray();
        var window = new QuickPanelWindow();
        try
        {
            window.Apply(
                AppSettings.CreateDefault() with
                {
                    Launchers = launchers,
                    Wheel = new WheelSettings { VisibleRows = 5 }
                },
                manualLockEnabled: false,
                inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);
            window.Show();
            window.UpdateLayout();

            var buttons = ((Button[])typeof(QuickPanelWindow)
                .GetMethod("GetVisibleWheelButtons", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(window, null)!).Take(5).ToArray();
            var topButton = buttons[0];
            var midButton = buttons[2];
            topButton.ApplyTemplate();
            midButton.ApplyTemplate();
            typeof(QuickPanelWindow).GetMethod("UpdateWheelForScroll", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);

            Assert.Equal(3, Assert.IsType<TransformGroup>(topButton.RenderTransform).Children.Count);
            var topShell = Assert.IsType<Border>(topButton.Template.FindName("RowShell", topButton));
            var midShell = Assert.IsType<Border>(midButton.Template.FindName("RowShell", midButton));
            var topDepth = Assert.IsType<ScaleTransform>(Assert.IsType<TransformGroup>(topShell.RenderTransform).Children[0]);
            var midDepth = Assert.IsType<ScaleTransform>(Assert.IsType<TransformGroup>(midShell.RenderTransform).Children[0]);

            Assert.True(topDepth.ScaleX < midDepth.ScaleX,
                $"Expected edge row depth scale ({topDepth.ScaleX:F3}) < center row ({midDepth.ScaleX:F3}).");
            Assert.InRange(topDepth.ScaleX, 0.90, 0.99);
            Assert.InRange(midDepth.ScaleX, 0.99, 1.001);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task OrbSetPanelOpenVisualTriggersOpenPulseWhenAnimated() => RunSta(() =>
    {
        var orb = new OrbWindow(
            () => { }, _ => { }, () => { }, () => { }, () => { },
            () => { }, () => { }, () => { },
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"missing-orb-{Guid.NewGuid():N}.png"));
        try
        {
            orb.ApplySettings(AppSettings.CreateDefault());
            var scale = Assert.IsType<ScaleTransform>(orb.FindName("OrbDragScale"));
            orb.SetPanelOpenVisual(true);
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
                Assert.True(scale.HasAnimatedProperties, "Opening the panel should play the orb open pulse on OrbDragScale.");
            orb.SetPanelOpenVisual(false);
        }
        finally { orb.Close(); }
    });

    [Fact]
    public void SpringOutStartsAtZeroOvershootsLightlyAndEndsAtOne()
    {
        Assert.Equal(0, WheelFoldMotion.SpringOut(0), 6);
        Assert.Equal(1, WheelFoldMotion.SpringOut(1), 6);
        var max = Enumerable.Range(1, 99).Select(i => WheelFoldMotion.SpringOut(i / 100d)).Max();
        Assert.InRange(max, 1.005, 1.04);
    }

    [Fact]
    public Task LauncherDockShowsWheelAppsWhenEnabledAndNoDockOnlyAppsExist() => RunSta(() =>
    {
        var wheelLaunchers = new[]
        {
            new LauncherItem(Guid.NewGuid(), "哔哩哔哩", LauncherKind.Exe, @"C:\Apps\bili.exe", [], null, 0, ShowInWheel: true),
            new LauncherItem(Guid.NewGuid(), "Steam", LauncherKind.Exe, @"C:\Apps\steam.exe", [], null, 1, ShowInWheel: true)
        };
        var window = new QuickPanelWindow();
        try
        {
            var settings = AppSettings.CreateDefault() with
            {
                Launchers = wheelLaunchers,
                ShowLauncherDock = true
            };
            window.Apply(settings, manualLockEnabled: false, inputStatus: "测试");
            var dock = Assert.IsType<Border>(window.FindName("LauncherDock"));
            var dockPanel = Assert.IsType<StackPanel>(window.FindName("LauncherPanel"));
            var countText = Assert.IsType<TextBlock>(window.FindName("LauncherCountText"));

            Assert.Equal(Visibility.Visible, dock.Visibility);
            Assert.Equal("2 个项目", countText.Text);
            Assert.Equal(3, dockPanel.Children.Count); // 2 apps + "+ 添加应用"

            // Turning the toggle off hides the dock while keeping the apps in the wheel.
            window.Apply(settings with { ShowLauncherDock = false }, manualLockEnabled: false, inputStatus: "测试");
            Assert.Equal(Visibility.Collapsed, dock.Visibility);

            // Re-enabling while panel is open makes the dock immediately opaque.
            typeof(QuickPanelWindow).GetMethod("SetPanelOpenState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [true]);
            window.Apply(settings with { ShowLauncherDock = true }, manualLockEnabled: false, inputStatus: "测试");
            Assert.Equal(Visibility.Visible, dock.Visibility);
            Assert.Equal(1, dock.Opacity, 3);
        }
        finally { window.Close(); }
    });

    private static void InvokeArrangeMenu(QuickPanelWindow window, Point anchor, bool opensLeft) =>
        typeof(QuickPanelWindow)
            .GetMethod("ArrangeMenu", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, [anchor, opensLeft]);

    private static async Task RunSta(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { action(); completion.TrySetResult(); }
            catch (Exception ex) { completion.TrySetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(thread.Join(TimeSpan.FromSeconds(2)));
    }

    private sealed class FixedCoordinator(AppSettings settings) : ISettingsCoordinator
    {
        public AppSettings Current { get; private set; } = settings;
        public event Action<AppSettings>? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<OperationResult> UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken)
        {
            Current = update(Current);
            return Task.FromResult(OperationResult.Ok());
        }
    }

    private sealed class DummyCredentials : ITranslationCredentialStore
    {
        public Task<bool> HasAsync(TranslationProviderKind provider, string endpoint, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<string?> GetAsync(TranslationProviderKind provider, string endpoint, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public Task SaveAsync(TranslationProviderKind provider, string endpoint, string apiKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(TranslationProviderKind provider, string endpoint, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class DummyProviders : ITranslationProviderFactory
    {
        public ITranslationProvider Create(TranslationSettings settings, string? apiKey) => throw new NotSupportedException();
    }
}
