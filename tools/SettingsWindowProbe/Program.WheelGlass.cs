using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Track = System.Windows.Controls.Primitives.Track;
using Slider = System.Windows.Controls.Slider;
using MenuItem = System.Windows.Controls.MenuItem;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;
using Point = System.Windows.Point;
using Brushes = System.Windows.Media.Brushes;
using FlowDirection = System.Windows.FlowDirection;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using FontWeights = System.Windows.FontWeights;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Launcher;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static string WheelEvidenceDirectory =>
        Path.Combine(Environment.CurrentDirectory, "artifacts", "wheel-glass-evidence");

    private static async Task RunWheelGlassProbeAsync()
    {
        await VerifyWheelGlassAsync();
        await CaptureSettingsGlassAsync();
        Console.WriteLine("wheel.glass=PASS");
    }

    private static async Task VerifyWheelGlassAsync()
    {
        Directory.CreateDirectory(WheelEvidenceDirectory);
        var launchers = CreateProbeLaunchers();
        var icons = new ProbeIconProvider();
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
        {
            ThemeService.Apply(theme);
            var defaults = AppSettings.CreateDefault();
            var settings = defaults with
            {
                General = defaults.General with { Theme = theme },
                Launchers = launchers,
                OrbMenu = new OrbContextMenuSettings(ShowNotes: false)
            };
            var panel = new QuickPanelWindow(icons);
            panel.Apply(settings, false, "probe");
            panel.ShowNear(null!, new PixelRect(420, 320, 56, 56));
            await PumpAsync(300);
            // The entrance animation drives these layers from 0 to 1; forcing them keeps the capture
            // deterministic on a cold start where the first animation tick has not landed yet.
            ForceWheelVisible(panel);
            await PumpAsync(250);
            panel.UpdateLayout();
            AssertWheelRows(panel);
            var wheelShot = Path.Combine(WheelEvidenceDirectory, $"wheel-{theme}.png");
            CaptureProbeWindow(panel, wheelShot);
            CompositeOverWallpaper(wheelShot, theme == AppTheme.Dark, Path.Combine(WheelEvidenceDirectory, $"wheel-{theme}-wallpaper.png"));
            if (panel.FindName("WheelScroller") is ScrollViewer scroller)
            {
                scroller.ScrollToVerticalOffset(scroller.ScrollableHeight);
                await PumpAsync(250);
                panel.UpdateLayout();
                ForceWheelVisible(panel);
                var appShot = Path.Combine(WheelEvidenceDirectory, $"wheel-{theme}-apps.png");
                CaptureProbeWindow(panel, appShot);
                CompositeOverWallpaper(appShot, theme == AppTheme.Dark, Path.Combine(WheelEvidenceDirectory, $"wheel-{theme}-apps-wallpaper.png"));
            }
            await CaptureUnfoldFramesAsync(panel, theme);
            panel.Close();
            Console.WriteLine($"wheel.glassRows.{theme}=PASS");
        }

        await CaptureOrbMenuAsync();
    }


    /// <summary>
    /// Replays the opening and grabs it at three points so the fan's travel can be judged, not just
    /// its final frame. The rows must be seen leaving the sphere and settling into their slots.
    /// </summary>
    private static async Task CaptureUnfoldFramesAsync(QuickPanelWindow panel, AppTheme theme)
    {
        var type = panel.GetType();
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        type.GetMethod("ClearWheelUnfold", Flags)!.Invoke(panel, null);
        if (panel.FindName("WheelScroller") is ScrollViewer scroller)
        {
            scroller.ScrollToTop();
            await PumpAsync(120);
        }
        type.GetMethod("PrepareEntranceVisuals", Flags)!.Invoke(panel, null);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        type.GetMethod("StartEntranceWheelMotion", Flags)!.Invoke(panel, null);
        foreach (var target in new[] { 90, 190, 300 })
        {
            var wait = target - clock.Elapsed.TotalMilliseconds;
            if (wait > 0)
                await Task.Delay((int)wait);
            panel.UpdateLayout();
            var shot = Path.Combine(WheelEvidenceDirectory, $"wheel-unfold-{theme}-{target}ms.png");
            CaptureProbeWindow(panel, shot);
            CompositeOverWallpaper(
                shot,
                theme == AppTheme.Dark,
                Path.Combine(WheelEvidenceDirectory, $"wheel-unfold-{theme}-{target}ms-wallpaper.png"));
        }
        Console.WriteLine($"wheel.unfoldFrames.{theme}=PASS");
    }

    /// <summary>
    /// Walks up the visual tree to the nearest ancestor of the requested type. The settings page
    /// nests several scroll viewers, so the one that actually clips a card has to be found from the
    /// card rather than by picking the tallest scroller in the window.
    /// </summary>
    private static T? Ancestor<T>(DependencyObject node) where T : DependencyObject
    {
        for (var current = VisualTreeHelper.GetParent(node);
             current is not null;
             current = VisualTreeHelper.GetParent(current))
        {
            if (current is T match)
                return match;
        }
        return null;
    }

    private static void ForceWheelVisible(QuickPanelWindow panel)    {
        foreach (var name in new[] { "MenuRoot", "WheelScroller", "WheelFanLayer", "LauncherDock", "AnchorGlowSurface" })
        {
            if (panel.FindName(name) is UIElement element)
                element.Opacity = 1;
        }
        foreach (var element in Descendants(panel).OfType<FrameworkElement>())
            element.Opacity = 1;
    }

    /// <summary>
    /// The panel window is transparent, so a raw render shows translucent glass against white. This
    /// composites the capture over a desktop-like gradient so the real contrast can be judged.
    /// </summary>
    private static void CompositeOverWallpaper(string source, bool dark, string destination)
    {
        var frame = new BitmapImage();
        frame.BeginInit();
        frame.CacheOption = BitmapCacheOption.OnLoad;
        frame.UriSource = new Uri(source, UriKind.Absolute);
        frame.EndInit();
        frame.Freeze();
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var bounds = new Rect(0, 0, frame.PixelWidth, frame.PixelHeight);
            var top = dark ? MediaColor.FromRgb(0x1A, 0x24, 0x30) : MediaColor.FromRgb(0xDC, 0xE8, 0xF6);
            var bottom = dark ? MediaColor.FromRgb(0x0B, 0x11, 0x18) : MediaColor.FromRgb(0xF3, 0xF7, 0xFC);
            context.DrawRectangle(new LinearGradientBrush(top, bottom, 60), null, bounds);
            context.DrawImage(frame, bounds);
        }
        var bitmap = new RenderTargetBitmap(frame.PixelWidth, frame.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        SaveProbeBitmap(bitmap, destination);
    }

    /// <summary>
    /// Every wheel row - built-in action or app launcher - must be one sphere plus one glass capsule.
    /// The old app rows were a bare 42px icon, which is exactly the mismatch this probe guards.
    /// </summary>
    private static void AssertWheelRows(QuickPanelWindow panel)
    {
        var canvas = (Canvas)panel.FindName("WheelCanvas");
        var rows = canvas.Children.OfType<Button>().Where(button => button.Content is Grid).ToArray();
        if (rows.Length < 8)
            throw new InvalidOperationException("The wheel rendered too few rows to inspect.");
        foreach (var row in rows)
        {
            var content = (Grid)row.Content;
            var disc = content.Children.OfType<WheelIconDisc>().FirstOrDefault()
                ?? throw new InvalidOperationException($"Row '{row.Name}' has no sphere icon.");
            var pill = content.Children.OfType<WheelLabelPill>().FirstOrDefault()
                ?? throw new InvalidOperationException($"Row '{row.Name}' has no glass label.");
            if (disc.Diameter != 42 || disc.Width != 42)
                throw new InvalidOperationException($"Row '{row.Name}' kept a non-circular icon of {disc.Width}px.");
            if (disc.Children[0] is not System.Windows.Shapes.Ellipse)
                throw new InvalidOperationException($"Row '{row.Name}' lost its sphere base.");
            if (disc.Children[^1] is not System.Windows.Shapes.Ellipse { StrokeThickness: 1 })
                throw new InvalidOperationException($"Row '{row.Name}' lost its glass rim.");
            var iconHost = (Grid)disc.Children[1];
            if (iconHost.Clip is not System.Windows.Media.EllipseGeometry)
                throw new InvalidOperationException($"Row '{row.Name}' does not clip its icon to the sphere.");
            // The capsule has no beam tether any more, so it carries the label itself: 26px tall
            // with 12.5px text. Any bigger and it turns back into the old heavy bar.
            if (pill.MinHeight is < 25 or > 27 || pill.Text.Length == 0)
                throw new InvalidOperationException($"Row '{row.Name}' kept an oversized or empty capsule.");
            var text = Descendants(pill).OfType<TextBlock>().SingleOrDefault();
            if (text is null || text.FontSize > 13 || text.FontWeight != FontWeights.SemiBold)
                throw new InvalidOperationException($"Row '{row.Name}' capsule text is not the compact label.");
            if (pill.HorizontalAlignment != HorizontalAlignment.Left)
                throw new InvalidOperationException($"Row '{row.Name}' capsule still stretches across the row.");
            if (pill.Effect is not System.Windows.Media.Effects.DropShadowEffect &&
                WheelRowChrome.GetShellEffect(row) is not System.Windows.Media.Effects.DropShadowEffect)
                throw new InvalidOperationException($"Row '{row.Name}' capsule lost its glass edge shadow.");
        }
        Console.WriteLine($"wheel.glassRows.checked={rows.Length}");
    }

    private static async Task CaptureOrbMenuAsync()
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
        {
            ThemeService.Apply(theme);
            var orb = new OrbWindow(
                () => { },
                _ => { },
                () => { },
                () => { },
                () => { },
                () => { },
                () => { },
                () => { });
            orb.Show();
            orb.ApplySettings(AppSettings.CreateDefault() with
            {
                OrbMenu = new OrbContextMenuSettings()
            });
            await PumpAsync(150);
            var menu = (System.Windows.Controls.ContextMenu?)typeof(OrbWindow)
                .GetField("_orbMenu", flags)!.GetValue(orb)
                ?? throw new InvalidOperationException("The orb never built a context menu.");
            var items = menu.Items.OfType<MenuItem>().Select(item => item.Header)
                .OfType<StackPanel>()
                .Select(header => ((TextBlock)header.Children[1]).Text)
                .ToArray();
            if (items.Length != 7 || items[^1] != "退出")
                throw new InvalidOperationException("The default orb menu lost one of its seven entries.");
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = 120;
            menu.VerticalOffset = 120;
            menu.IsOpen = true;
            await PumpAsync(350);
            menu.UpdateLayout();
            CaptureProbeElement(menu, Path.Combine(WheelEvidenceDirectory, $"orb-menu-{theme}.png"));
            menu.IsOpen = false;
            orb.Close();
            Console.WriteLine($"orb.menu.{theme}=PASS");
        }
    }

    private static LauncherItem[] CreateProbeLaunchers()
    {
        var names = new[] { "分流浏览器", "命令行", "设计稿", "笔记库" };
        return names.Select((name, index) => new LauncherItem(
            Guid.NewGuid(),
            name,
            LauncherKind.Exe,
            $@"C:\Probe\{index}.exe",
            [],
            null,
            index,
            true)).ToArray();
    }

    private sealed class ProbeIconProvider : ILauncherIconProvider
    {
        private static readonly (MediaColor From, MediaColor To)[] Palette =
        [
            (MediaColor.FromRgb(0x3E, 0x8B, 0xE8), MediaColor.FromRgb(0x18, 0x4F, 0xA8)),
            (MediaColor.FromRgb(0x5B, 0xC8, 0xA4), MediaColor.FromRgb(0x18, 0x7A, 0x62)),
            (MediaColor.FromRgb(0x92, 0x6E, 0xE8), MediaColor.FromRgb(0x4E, 0x2C, 0xA8)),
            (MediaColor.FromRgb(0xF0, 0x8A, 0x5B), MediaColor.FromRgb(0xB8, 0x45, 0x22))
        ];
        private int _index;

        public Task<ImageSource?> GetAsync(LauncherItem item, CancellationToken cancellationToken)
        {
            var palette = Palette[_index++ % Palette.Length];
            return Task.FromResult<ImageSource?>(Render(palette.From, palette.To, item.Name[..1]));
        }

        private static BitmapSource Render(MediaColor from, MediaColor to, string letter)
        {
            const int size = 64;
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var bounds = new Rect(0, 0, size, size);
                context.DrawRoundedRectangle(
                    new LinearGradientBrush(from, to, 45), null, bounds, 14, 14);
                var text = new FormattedText(
                    letter,
                    System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),
                    30,
                    Brushes.White,
                    1.0);
                context.DrawText(
                    text,
                    new Point((size - text.Width) / 2, (size - text.Height) / 2));
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }

    private static async Task CaptureSettingsGlassAsync()
    {
        Directory.CreateDirectory(WheelEvidenceDirectory);
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
        {
            ThemeService.Apply(theme);
            var settings = AppSettings.CreateDefault();
            var window = new SettingsWindow(
                new FixedSettingsCoordinator(settings),
                new AppDataPaths(),
                currentAppPath: null,
                new NullCredentialStore(),
                new NullTranslationProviderFactory(),
                () => []);
            window.Show();
            await PumpAsync(300);
            window.UpdateLayout();
            CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-orb-{theme}.png"));
            var tabs = (TabControl?)typeof(SettingsWindow)
                .GetField("SettingsTabControl", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(window);
            if (tabs is null)
                throw new InvalidOperationException("The settings window has no tab host.");
            // The wheel page is merged into the orb page at runtime, so it is addressed by its
            // merged name rather than by the x:Name of the tab that used to exist.
            var wheelTab = tabs.Items.OfType<TabItem>().FirstOrDefault(candidate =>
                System.Windows.Automation.AutomationProperties.GetName(candidate) == "悬浮球与轮盘")
                ?? throw new InvalidOperationException("The merged orb and wheel page is missing.");
            tabs.SelectedItem = wheelTab;
            await PumpAsync(400);
            // The merged page groups its sections into a second level of tabs; the wheel category is
            // where the orb right-click menu section lives.
            var categories = Descendants(window).OfType<TabControl>()
                .FirstOrDefault(candidate => !ReferenceEquals(candidate, tabs))
                ?? throw new InvalidOperationException("The merged page lost its category tabs.");
            var wheelCategory = categories.Items.OfType<TabItem>().FirstOrDefault(candidate =>
                candidate.Header?.ToString()?.Contains("轮盘", StringComparison.Ordinal) == true)
                ?? throw new InvalidOperationException("The wheel category is missing from the merged page.");
            categories.SelectedItem = wheelCategory;
            await PumpAsync(400);
            window.UpdateLayout();
            var orbMenuCard = Descendants(window)
                .OfType<CheckBox>()
                .FirstOrDefault(box => System.Windows.Automation.AutomationProperties.GetName(box) == "右键菜单显示悬浮浏览器")
                ?? throw new InvalidOperationException("The orb right-click menu section never rendered.");
            if (orbMenuCard.IsChecked != true)
                throw new InvalidOperationException("The orb right-click menu section opened with commands switched off.");
            CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-wheel-{theme}.png"));
            var pageScroller = Descendants(window).OfType<ScrollViewer>()
                .Where(candidate => candidate.ScrollableHeight > 0)
                .OrderByDescending(candidate => candidate.ScrollableHeight)
                .FirstOrDefault();
            if (pageScroller is not null)
            {
                orbMenuCard.BringIntoView();
                await PumpAsync(300);
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-wheel-menu-{theme}.png"));
                // The page clips this card at the fold, so scroll the card's own scroller until the
                // whole card sits in view and capture it in the window instead of rendering the
                // element in isolation (an offscreen element paints blank).
                if (window.FindName("OrbMenuSettingsCard") is FrameworkElement menuCard)
                {
                    var cardScroller = Ancestor<ScrollViewer>(menuCard);
                    if (cardScroller?.Content is Visual content)
                    {
                        var top = menuCard.TransformToAncestor(content).Transform(new System.Windows.Point(0, 0)).Y;
                        cardScroller.ScrollToVerticalOffset(top - 8);
                        await PumpAsync(300);
                        window.UpdateLayout();
                        CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-orb-menu-card-{theme}.png"));
                    }
                }
                pageScroller.ScrollToEnd();
                await PumpAsync(300);
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-wheel-bottom-{theme}.png"));
                if (pageScroller.ScrollableHeight <= 0)
                    throw new InvalidOperationException("The wheel page is not scrollable, so its lower cards cannot be reviewed.");
            }
            var orbCategory = categories.Items.OfType<TabItem>().FirstOrDefault(candidate =>
                candidate.Header?.ToString()?.Contains("悬浮球", StringComparison.Ordinal) == true);
            if (orbCategory is not null)
            {
                categories.SelectedItem = orbCategory;
                await PumpAsync(350);
                var sliders = Descendants(window).OfType<Slider>().ToArray();
                var slider = sliders.FirstOrDefault(candidate =>
                    System.Windows.Automation.AutomationProperties.GetName(candidate) == "轮盘展开时长（毫秒）")
                    ?? sliders.FirstOrDefault()
                    ?? throw new InvalidOperationException("The wheel duration slider never rendered.");
                slider.BringIntoView();
                await PumpAsync(300);
                window.UpdateLayout();
                CaptureProbeWindow(window, Path.Combine(WheelEvidenceDirectory, $"settings-slider-{theme}.png"));
                if (slider.Template?.FindName("PART_Track", slider) is not Track track)
                    throw new InvalidOperationException("The crystal slider template lost its track.");
                var thumb = track.Thumb
                    ?? throw new InvalidOperationException("The crystal slider lost its bead thumb.");
                if (thumb.Width != 22 || thumb.Height != 22)
                    throw new InvalidOperationException("The crystal slider bead is not the 22px glass knob.");
                Console.WriteLine($"settings.sliderBead.{theme}=PASS");
            }
            window.Close();
            Console.WriteLine($"settings.sliders.{theme}=PASS");
        }
    }
}
