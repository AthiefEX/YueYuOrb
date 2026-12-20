using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using FloatDesk.App;
using FloatDesk.App.ViewModels;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class EndfieldDualThemeTests
{
    [Fact]
    public void GeneralSettingsDefaultsToCloudMoonGlassAndRoundTripsUiStyle()
    {
        var defaults = AppSettings.CreateDefault();
        Assert.Equal(UiVisualStyle.CloudMoonGlass, defaults.General.UiStyle);

        var endfield = defaults with
        {
            General = defaults.General with { UiStyle = UiVisualStyle.Endfield, Theme = AppTheme.Dark }
        };
        var json = JsonSerializer.Serialize(endfield);
        var roundTripped = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(UiVisualStyle.Endfield, roundTripped!.General.UiStyle);
        Assert.Equal(AppTheme.Dark, roundTripped.General.Theme);
    }

    [Fact]
    public void SettingsViewModelLoadsAndMergesUiStyleCleanly()
    {
        var baseline = AppSettings.CreateDefault();
        var vm = SettingsViewModel.From(baseline);
        Assert.Equal((int)UiVisualStyle.CloudMoonGlass, vm.UiStyleIndex);

        vm.UiStyleIndex = (int)UiVisualStyle.Endfield;
        var merged = vm.BuildCandidate(baseline);
        Assert.Equal(UiVisualStyle.Endfield, merged.General.UiStyle);

        var vm2 = SettingsViewModel.From(merged);
        Assert.Equal((int)UiVisualStyle.Endfield, vm2.UiStyleIndex);
        vm2.UiStyleIndex = (int)UiVisualStyle.CloudMoonGlass;
        var restored = vm2.BuildCandidate(merged);
        Assert.Equal(UiVisualStyle.CloudMoonGlass, restored.General.UiStyle);
    }

    [Theory]
    [InlineData(AppTheme.Dark, "#13161B", "#EBD638", "#EBD638")]
    [InlineData(AppTheme.Light, "#EFF2F5", "#15879C", "#FDF7D6")]
    public Task ThemeServiceAppliesEndfieldDarkLightAndRestoresCloudMoonAndHighContrast(
        AppTheme theme,
        string expectedSurface,
        string expectedAccent,
        string expectedPrimaryButton) => RunSta(() =>
    {
        var resources = new ResourceDictionary();
        ThemeService.ApplyToResources(resources, theme, highContrast: false, systemUsesDarkTheme: theme == AppTheme.Dark, UiVisualStyle.Endfield);

        Assert.Equal(true, resources["IsEndfieldStyle"]);
        Assert.Equal(UiVisualStyle.Endfield, resources["UiVisualStyle"]);
        Assert.Equal(new CornerRadius(6), resources["ToolWindowChromeCornerRadius"]);
        Assert.Equal(expectedSurface, BrushHex(resources, "SurfaceBrush"));
        Assert.Equal(expectedAccent, BrushHex(resources, "SettingsAccentBrush"));
        Assert.Equal(expectedPrimaryButton, BrushHex(resources, "EndfieldPrimaryButtonBrush"));

        var brandLogo = Assert.IsType<DrawingImage>(resources["EndfieldBrandLogoDrawingImage"]);
        Assert.True(brandLogo.IsFrozen);
        var sectionMarker = Assert.IsType<DrawingBrush>(resources["EndfieldSectionMarker"]);
        Assert.True(sectionMarker.IsFrozen);

        foreach (var textureKey in new[]
        {
            "EndfieldTopoBrush",
            "EndfieldDiagHatchBrush",
            "EndfieldCardTopoBrush",
            "EndfieldHoverTopoBrush",
            "EndfieldToolContentTopoBrush",
            "EndfieldTitleHatchBrush",
            "EndfieldDockBrush",
            "EndfieldOrbMenuBrush",
            "EndfieldTranslationResultBrush"
        })
        {
            var texture = Assert.IsAssignableFrom<Brush>(resources[textureKey]);
            Assert.True(texture.IsFrozen, $"Expected '{textureKey}' to be frozen.");
        }

        // High contrast always disables Endfield custom surfaces.
        ThemeService.ApplyToResources(resources, theme, highContrast: true, systemUsesDarkTheme: true, UiVisualStyle.Endfield);
        Assert.Equal(false, resources["IsEndfieldStyle"]);

        // Switching back to CloudMoonGlass restores CloudMoon palette and IsEndfieldStyle == false.
        ThemeService.ApplyToResources(resources, AppTheme.Light, highContrast: false, systemUsesDarkTheme: false, UiVisualStyle.CloudMoonGlass);
        Assert.Equal(false, resources["IsEndfieldStyle"]);
        Assert.Equal("#F5F9FF", BrushHex(resources, "SurfaceBrush"));
        Assert.Equal("#168FFF", BrushHex(resources, "SettingsAccentBrush"));
        Assert.Same(Brushes.Transparent, resources["EndfieldTopoBrush"]);
        Assert.Same(Brushes.Transparent, resources["EndfieldDiagHatchBrush"]);
    });

    [Theory]
    [InlineData(OrbDisplayMode.Classic)]
    [InlineData(OrbDisplayMode.Crystal)]
    public Task OrbWindowSwitchesBetweenEndfieldAndCloudMoonAndClipsStrictlyInsideSphere(OrbDisplayMode mode) => RunSta(() =>
    {
        var missingImage = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"missing-orb-{Guid.NewGuid():N}.png");
        var window = new OrbWindow(
            openPanel: () => { },
            positionChanged: _ => { },
            settingsRequested: () => { },
            aiRequested: () => { },
            notesRequested: () => { },
            captureRequested: () => { },
            toggleVisibility: () => { },
            exit: () => { },
            orbImagePath: missingImage);
        try
        {
            var defaults = AppSettings.CreateDefault();
            var endfieldSettings = defaults with
            {
                General = new GeneralSettings(false, AppTheme.Dark) { UiStyle = UiVisualStyle.Endfield },
                Orb = defaults.Orb with { SizeDip = 72, DisplayMode = mode, AppearanceStyle = OrbAppearanceStyle.CloudMoon }
            };
            window.ApplySettings(endfieldSettings);

            var endfieldSurface = Assert.IsType<Viewbox>(window.FindName("EndfieldOrbSurface"));
            var endfieldDial = Assert.IsType<Viewbox>(window.FindName("EndfieldOuterDial"));
            var cloudMoonSurface = Assert.IsType<Viewbox>(window.FindName("CloudMoonSurface"));
            Assert.Equal(Visibility.Visible, endfieldSurface.Visibility);
            Assert.Equal(Visibility.Visible, endfieldDial.Visibility);
            Assert.Equal(Visibility.Collapsed, cloudMoonSurface.Visibility);

            if (mode == OrbDisplayMode.Crystal)
            {
                var orbRoot = Assert.IsType<Grid>(window.FindName("OrbRoot"));
                orbRoot.Measure(new Size(72, 72));
                orbRoot.Arrange(new Rect(0, 0, 72, 72));
                orbRoot.UpdateLayout();
                var rtb = new RenderTargetBitmap(72, 72, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(orbRoot);
                var pixels = new byte[72 * 72 * 4];
                rtb.CopyPixels(pixels, 72 * 4, 0);
                // Corner pixels outside sphere radius must remain completely transparent (alpha == 0).
                Assert.Equal(0, pixels[3]);
                Assert.Equal(0, pixels[(71 * 4) + 3]);
                Assert.Equal(0, pixels[(71 * 72 * 4) + 3]);
                Assert.Equal(0, pixels[(71 * 72 + 71) * 4 + 3]);
            }

            // Switch back to CloudMoonGlass: Endfield surface & outer dial hide and CloudMoon surface restores.
            var cloudSettings = endfieldSettings with
            {
                General = endfieldSettings.General with { UiStyle = UiVisualStyle.CloudMoonGlass }
            };
            window.ApplySettings(cloudSettings);
            Assert.Equal(Visibility.Collapsed, endfieldSurface.Visibility);
            Assert.Equal(Visibility.Collapsed, endfieldDial.Visibility);
            Assert.Equal(Visibility.Visible, cloudMoonSurface.Visibility);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    public Task QuickPanelWindowAppliesEndfieldShellArcGapAndPreservesTransformInvariants(AppTheme theme) => RunSta(() =>
    {
        var window = new QuickPanelWindow();
        try
        {
            var settings = AppSettings.CreateDefault() with
            {
                General = new GeneralSettings(false, theme) { UiStyle = UiVisualStyle.Endfield },
                Wheel = new WheelSettings
                {
                    VisibleRows = 5,
                    RowStyle = WheelRowStyle.RefinedDual
                },
                ShowLauncherDock = true
            };
            window.Apply(settings, manualLockEnabled: false, inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(37, 280), opensLeft: false);

            var button = Assert.IsType<Button>(window.FindName("RegionCaptureButton"));
            // 3-transform RenderTransform invariant must stay untouched.
            var group = Assert.IsType<TransformGroup>(button.RenderTransform);
            Assert.Equal(3, group.Children.Count);

            // Endfield rows use chamfered/sleek 8px corner radius, double-frame porcelain shell, and frosted linear gradient.
            Assert.Equal(new CornerRadius(8), WheelRowChrome.GetShellCornerRadius(button));
            Assert.IsType<LinearGradientBrush>(WheelRowChrome.GetShellBackground(button));
            Assert.IsType<LinearGradientBrush>(WheelRowChrome.GetShellHoverBackground(button));
            Assert.NotEqual(Brushes.Transparent, WheelRowChrome.GetFrameBackground(button));
            Assert.NotEqual(Brushes.Transparent, WheelRowChrome.GetFrameHoverBorderBrush(button));

            // Arc scroll indicator must stay visible with >= 16px clearance from middle row and never enter orb dial.
            var arcIndicator = Assert.IsType<Canvas>(window.FindName("WheelArcIndicator"));
            Assert.Equal(Visibility.Visible, arcIndicator.Visibility);
            var arcTrack = Assert.IsType<System.Windows.Shapes.Path>(window.FindName("WheelArcTrack"));
            var geom = Assert.IsType<PathGeometry>(arcTrack.Data);
            var fig = Assert.Single(geom.Figures);
            var seg = Assert.IsType<QuadraticBezierSegment>(Assert.Single(fig.Segments));
            var midArcX = 0.5 * (fig.StartPoint.X + seg.Point1.X);
            var scroller = Assert.IsType<ScrollViewer>(window.FindName("WheelScroller"));
            var rowLeftAtMid = Canvas.GetLeft(scroller) + WheelMetrics.RowRail;
            Assert.True(rowLeftAtMid - midArcX >= 15.5, $"Expected >=16px clearance, got {rowLeftAtMid - midArcX:F1}px");
            Assert.True(fig.StartPoint.X >= 37 + 28 + 16, $"Arc endpoint {fig.StartPoint.X:F1} overlaps orb outer dial.");

            // Left-opening 8-row fan must also keep arc endpoints strictly outside the right-hand orb dial.
            var tallSettings = settings with { Wheel = settings.Wheel with { VisibleRows = 8 } };
            window.Apply(tallSettings, manualLockEnabled: false, inputStatus: "测试");
            InvokeArrangeMenu(window, new Point(623, 280), opensLeft: true);
            var tallGeom = Assert.IsType<PathGeometry>(arcTrack.Data);
            var tallFig = Assert.Single(tallGeom.Figures);
            Assert.True(tallFig.StartPoint.X <= 623 - 28 - 16, $"Left-open arc endpoint {tallFig.StartPoint.X:F1} overlaps orb outer dial.");

            // Endfield dock uses sleek 8px radius matching its 4px buttons.
            var dock = Assert.IsType<Border>(window.FindName("LauncherDock"));
            Assert.Equal(new CornerRadius(8), dock.CornerRadius);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task WheelIconDiscAdaptsContrastForDarkAppIconsAndLowOpacityGlyphs() => RunSta(() =>
    {
        var disc = new WheelIconDisc { Glyph = "\uE713" };
        var darkLowAlpha = Color.FromArgb(0x28, 0x21, 0x26, 0x2F);
        disc.ApplyStyle(WheelIconStyle.SatinMorandi, dark: true, darkLowAlpha, 42, Brushes.Transparent, Colors.White, endfield: true);

        var glyphField = typeof(WheelIconDisc).GetField("_glyph", BindingFlags.Instance | BindingFlags.NonPublic);
        var badgeField = typeof(WheelIconDisc).GetField("_endfieldBadge", BindingFlags.Instance | BindingFlags.NonPublic);
        var glyph = Assert.IsType<TextBlock>(glyphField!.GetValue(disc));
        var badge = Assert.IsType<Border>(badgeField!.GetValue(disc));

        Assert.Equal(Color.FromRgb(0xE8, 0xEC, 0xF2), Assert.IsType<SolidColorBrush>(glyph.Foreground).Color);

        disc.IconContent = new Border { Width = 16, Height = 16 };
        var appTray = Assert.IsType<SolidColorBrush>(badge.Background);
        Assert.Equal(Color.FromArgb(0x24, 0xE8, 0xEC, 0xF2), appTray.Color);
    });

    [Fact]
    public void SettingsWindowAndAssistantHaveNoKeycapsOrDiagonalWarningStripes()
    {
        var settingsXaml = File.ReadAllText(FindRepoFile("src/FloatDesk.App/Views/SettingsWindow.xaml"));
        var resourcesXaml = File.ReadAllText(FindRepoFile("src/FloatDesk.App/Resources/SettingsWindowResources.xaml"));
        var assistantCs = File.ReadAllText(FindRepoFile("src/FloatDesk.App/Views/AssistantWindow.cs"));

        Assert.Contains("x:Name=\"UiStyleComboBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("云月柔雾玻璃（默认）", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("终末地工业（和谐版）", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("EndfieldToggleSwitchTemplate", resourcesXaml, StringComparison.Ordinal);
        Assert.Contains("ToggleSwitchTemplate", resourcesXaml, StringComparison.Ordinal);
        Assert.Contains("EndfieldSliderTemplate", resourcesXaml, StringComparison.Ordinal);
        Assert.Contains("EndfieldCaptionButtonTemplate", resourcesXaml, StringComparison.Ordinal);
        Assert.Contains("AddEndfieldAccent", assistantCs, StringComparison.Ordinal);
        Assert.DoesNotContain("HazardStripe", resourcesXaml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DiagonalStripe", resourcesXaml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Value=\"999\"", resourcesXaml, StringComparison.Ordinal);
    }

    private static string BrushHex(ResourceDictionary resources, string key)
    {
        var brush = Assert.IsType<SolidColorBrush>(resources[key]);
        var c = brush.Color;
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private static void InvokeArrangeMenu(QuickPanelWindow window, Point anchor, bool opensLeft)
    {
        var method = typeof(QuickPanelWindow).GetMethod(
            "ArrangeMenu",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method!.Invoke(window, [anchor, opensLeft]);
    }

    private static Task RunSta(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static string FindRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not find repository file '{relativePath}'.");
    }
}
