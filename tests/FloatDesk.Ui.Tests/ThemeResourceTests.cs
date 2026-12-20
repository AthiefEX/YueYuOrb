using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class ThemeResourceTests
{
    [Fact]
    public void PrimaryButtonHoverBackgroundIsBrush()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var resources = LoadApplicationResources();
                var style = Assert.IsType<Style>(
                    resources["PrimaryButtonStyle"]);
                var trigger = Assert.Single(
                    style.Triggers.OfType<Trigger>(),
                    candidate =>
                        candidate.Property == UIElement.IsMouseOverProperty &&
                        Equals(candidate.Value, true));
                var setter = Assert.Single(
                    trigger.Setters.OfType<Setter>(),
                    candidate =>
                        candidate.Property == Control.BackgroundProperty);

                if (setter.Value is DynamicResourceExtension dynamicResource)
                {
                    Assert.Equal("AccentDarkBrush", dynamicResource.ResourceKey);
                }
                else
                {
                    Assert.IsAssignableFrom<Brush>(setter.Value);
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
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact]
    public void DarkAndLightThemesReplaceEverySemanticBrush()
    {
        var resources = LoadApplicationResources();
        var keys = new[]
        {
            "AccentBrush",
            "AccentDarkBrush",
            "SurfaceBrush",
            "SurfaceRaisedBrush",
            "InkBrush",
            "MutedInkBrush",
            "SettingsCardBrush",
            "SettingsCardSubtleBrush",
            "SettingsFieldBrush",
            "SettingsLineBrush",
            "SettingsHoverBrush",
            "SettingsPressedBrush",
            "MenuLabelBrush",
            "MenuStrongBrush",
            "MenuMutedBrush",
            "MenuDockGlassBrush",
            "MenuPillGlassBrush",
            "MenuPillBorderBrush"
        };

        ThemeService.ApplyToResources(
            resources,
            AppTheme.Dark,
            highContrast: false,
            systemUsesDarkTheme: false);
        var dark = keys.ToDictionary(
            key => key,
            key => GetColor(resources, key));

        ThemeService.ApplyToResources(
            resources,
            AppTheme.Light,
            highContrast: false,
            systemUsesDarkTheme: true);
        var light = keys.ToDictionary(
            key => key,
            key => GetColor(resources, key));

        foreach (var key in keys)
        {
            Assert.NotEqual(light[key], dark[key]);
        }
        Assert.True(Brightness(dark["SurfaceBrush"]) < Brightness(light["SurfaceBrush"]));
        Assert.True(Brightness(dark["InkBrush"]) > Brightness(light["InkBrush"]));
    }

    [Fact]
    public void RuntimeObservesWindowsThemePreferenceChanges()
    {
        var source = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/AppRuntime.cs"));

        Assert.Contains(
            "UserPreferenceChanged +=",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "UserPreferenceChanged -=",
            source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TranslationCaptureLifecycleIsWiredAcrossCoordinatorAndDisplayChanges()
    {
        var runtime = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/AppRuntime.cs"));
        var capture = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/Coordination/AppRuntime.Capture.cs"));
        var translation = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/Translation/AppRuntime.Translation.cs"));
        var coordinator = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/Coordination/WindowCoordinator.cs"));
        var subtitle = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/Translation/SubtitleTranslationController.cs"));
        var overlay = File.ReadAllText(FindRepoFile(
            "src/FloatDesk.App/Views/TranslationOverlayWindow.xaml.cs"));

        Assert.Contains(
            "RegisterCaptureHiddenWindow(_translationOverlay)",
            translation,
            StringComparison.Ordinal);
        Assert.Contains(
            "HandleDisplayTopologyChanged()",
            runtime,
            StringComparison.Ordinal);
        Assert.Contains(
            "PauseForCapture()",
            capture,
            StringComparison.Ordinal);
        Assert.Contains(
            "ResumeAfterCapture()",
            capture,
            StringComparison.Ordinal);
        Assert.Contains(
            "_captureHiddenWindows",
            coordinator,
            StringComparison.Ordinal);
        Assert.Contains(
            "PrepareSubtitleCaptureRegion",
            subtitle,
            StringComparison.Ordinal);
        Assert.Contains(
            "SubtitleOverlayPlacementPolicy.PlaceAnchored",
            overlay,
            StringComparison.Ordinal);
        Assert.Contains(
            "_subtitleCaptureRegion",
            overlay,
            StringComparison.Ordinal);
        Assert.Contains(
            "Intersects(",
            overlay,
            StringComparison.Ordinal);
    }

    [Fact]
    public void BrowserThemeChangesAlwaysReachOpenPopups()
    {
        var source = File.ReadAllText(FindRepoFile(
                "src/FloatDesk.App/Views/AiBrowserWindow.xaml.cs"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var applySettings = SliceBetween(
            source,
            "public void ApplySettings",
            "public async Task ShowAndEnsureAsync");
        var ensureBrowser = SliceBetween(
            source,
            "private async Task EnsureBrowserAsync",
            "private async void OnSiteSelectionChanged");

        Assert.DoesNotContain(
            "_browser.ZoomFactor = _zoomPercent / 100.0;\n" +
            "            _ = ApplyThemeAsync();",
            applySettings,
            StringComparison.Ordinal);
        Assert.Contains(
            "ZoomText.Text = $\"{_zoomPercent}%\";\n" +
            "        _ = ApplyThemeAsync();",
            applySettings,
            StringComparison.Ordinal);
        Assert.Contains(
            "await ApplyThemeAsync();",
            ensureBrowser,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TranslationOverlayFollowsDynamicThemeBrushes()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var light = Color.FromRgb(242, 248, 255);
                var dark = Color.FromRgb(24, 37, 52);
                var window = new TranslationOverlayWindow();
                try
                {
                    window.Resources["SettingsCardBrush"] =
                        new SolidColorBrush(light);
                    var operation = window.BeginOperation();
                    window.ShowStatus(
                        operation,
                        "主题测试",
                        new FloatDesk.Core.Geometry.PixelPoint(20, 20));
                    window.UpdateLayout();

                    var card = Assert.IsType<Border>(
                        window.FindName("OverlayCard"));
                    Assert.Equal(
                        light,
                        Assert.IsType<SolidColorBrush>(
                            card.Background).Color);

                    window.Resources["SettingsCardBrush"] =
                        new SolidColorBrush(dark);
                    window.UpdateLayout();
                    Assert.Equal(
                        dark,
                        Assert.IsType<SolidColorBrush>(
                            card.Background).Color);
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(
            thread.Join(TimeSpan.FromSeconds(8)),
            "STA test thread timed out.");
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact(Timeout = 10_000)]
    public async Task WheelLauncherLabelsUseTheConfiguredThemePair()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new FloatDesk.App.Views.QuickPanelWindow();
                var launcher = new LauncherItem(
                    Guid.NewGuid(),
                    "主题测试应用",
                    LauncherKind.Exe,
                    @"C://Apps//theme.exe",
                    [],
                    null,
                    0,
                    ShowInWheel: true);

                // The shipped defaults are exactly the capsule colours the theme brushes used to
                // carry, so an untouched install looks like it always did.
                window.Apply(
                    AppSettings.CreateDefault() with
                    {
                        General = new GeneralSettings(false, AppTheme.Light),
                        Launchers = [launcher]
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                AssertWheelLabelColors(
                    window,
                    Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF),
                    Color.FromRgb(0x18, 0x34, 0x5B));

                window.Apply(
                    AppSettings.CreateDefault() with
                    {
                        General = new GeneralSettings(false, AppTheme.Dark),
                        Launchers = [launcher]
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                AssertWheelLabelColors(
                    window,
                    Color.FromArgb(0xB3, 0x2A, 0x35, 0x41),
                    Color.FromRgb(0xF4, 0xF8, 0xFF));

                // A custom colour pair replaces the theme pair, and the opacity dial multiplies the
                // colour's own alpha instead of overriding it.
                window.Apply(
                    AppSettings.CreateDefault() with
                    {
                        General = new GeneralSettings(false, AppTheme.Dark),
                        Launchers = [launcher],
                        Wheel = new WheelSettings
                        {
                            LabelColorDark = "#FF5A6E",
                            LabelOpacityDark = 40,
                            LabelTextColorDark = "#FFF3F6"
                        }
                    },
                    manualLockEnabled: false,
                    inputStatus: "等待前台应用");
                AssertWheelLabelColors(
                    window,
                    Color.FromArgb(102, 0xFF, 0x5A, 0x6E),
                    Color.FromRgb(0xFF, 0xF3, 0xF6));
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

    internal static ResourceDictionary LoadApplicationResources()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        FileInfo? appXaml = null;
        while (directory is not null)
        {
            var candidate = new FileInfo(Path.Combine(
                directory.FullName,
                "src",
                "FloatDesk.App",
                "App.xaml"));
            if (candidate.Exists)
            {
                appXaml = candidate;
                break;
            }
            directory = directory.Parent;
        }
        Assert.NotNull(appXaml);

        var document = XDocument.Load(appXaml.FullName);
        var resources = document.Root?.Elements().Single(
            element => element.Name.LocalName == "Application.Resources");
        Assert.NotNull(resources);
        var innerXaml = string.Concat(
            resources.Nodes().Select(
                node => node.ToString(SaveOptions.DisableFormatting)));
        var resourceDictionaryXaml =
            "<ResourceDictionary " +
            "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            innerXaml +
            "</ResourceDictionary>";
        return Assert.IsType<ResourceDictionary>(
            XamlReader.Parse(resourceDictionaryXaml));
    }

    private static Color GetColor(
        ResourceDictionary resources,
        string key) =>
        Assert.IsType<SolidColorBrush>(resources[key]).Color;

    private static void AssertWheelLabelColors(
        FloatDesk.App.Views.QuickPanelWindow window,
        Color expectedBackground,
        Color expectedForeground)
    {
        var canvas = Assert.IsType<Canvas>(window.FindName("WheelCanvas"));
        var button = Assert.Single(
            canvas.Children.OfType<Button>(),
            candidate =>
                candidate.Tag is LauncherItem
                {
                    Name: "主题测试应用"
                });
        var content = Assert.IsType<Grid>(button.Content);
        var pill = Assert.Single(
            content.Children.OfType<FloatDesk.App.Views.WheelLabelPill>(),
            candidate => Grid.GetColumn(candidate) == 1);
        var glass = Assert.IsType<Border>(pill.Children[0]);
        var text = Assert.IsType<TextBlock>(
            Assert.IsType<Grid>(glass.Child).Children.OfType<TextBlock>().Single());

        // In UnifiedPill the frosted fill lives on the shared RowShell (WheelRowChrome.ShellBackground)
        // while RefinedDual and ClassicGlass paint directly on the inner label border.
        var fill = Assert.IsType<SolidColorBrush>(
            glass.Background is SolidColorBrush { Color.A: 0 }
                ? FloatDesk.App.Views.WheelRowChrome.GetShellBackground(button)
                : glass.Background);
        Assert.Equal(expectedBackground, fill.Color);
        Assert.True(fill.Color.A < byte.MaxValue, "the capsule fill must stay translucent");
        Assert.Equal(
            expectedForeground,
            Assert.IsType<SolidColorBrush>(text.Foreground).Color);
    }

    private static double Brightness(Color color) =>
        ((0.2126 * color.R) + (0.7152 * color.G) + (0.0722 * color.B)) /
        byte.MaxValue;

    private static string FindRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException(
            $"Could not find repository file '{relativePath}'.");
    }

    private static string SliceBetween(
        string source,
        string startMarker,
        string endMarker)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing source marker '{startMarker}'.");
        var end = source.IndexOf(
            endMarker,
            start + startMarker.Length,
            StringComparison.Ordinal);
        Assert.True(end > start, $"Missing source marker '{endMarker}'.");
        return source[start..end];
    }
}
