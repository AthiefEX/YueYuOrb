using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Settings;
using TextBox = System.Windows.Controls.TextBox;
using CheckBox = System.Windows.Controls.CheckBox;
using ListBox = System.Windows.Controls.ListBox;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifySettingsSharingAsync()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "settings-sharing-evidence");
        var root = Path.Combine(output, "isolated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var paths = Enumerable.Range(0, 16).Select(index => Path.Combine(root, "folder-" + index)).ToArray();
        foreach (var path in paths) Directory.CreateDirectory(path);
        var profile = EnvironmentProfile.CreateDefault() with { Id = Guid.NewGuid(), Name = "共享验证环境", Backend = DesktopSessionBackendKind.HyperV,
            BackendProfileId = Guid.NewGuid().ToString(), HostSharingEnabled = true, HostSharedPaths = paths };
        using var store = new JsonSettingsStore(root);
        using var coordinator = new SettingsCoordinator(store);
        await coordinator.InitializeAsync(CancellationToken.None);
        var initial = await coordinator.UpdateAsync(settings => settings with { DesktopSessions = settings.DesktopSessions with { Environments = [profile] } }, CancellationToken.None);
        if (!initial.Success) throw new InvalidOperationException(initial.Message);
        var calls = 0;
        var window = new SettingsWindow(coordinator, new AppDataPaths(root), null, new NullCredentialStore(), new NullTranslationProviderFactory(), () => [],
            refreshSharedDrives: (id, token) => { if (id != profile.Id) throw new InvalidOperationException("Wrong shared environment."); calls++; return Task.Delay(100, token); });
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(SettingsWindow).GetField(name, flags)!.GetValue(window)!;
        try
        {
            window.Width = 1050; window.Height = 580; window.Show(); await PumpAsync(250);
            var tested = 0;
            var mainTabs = (TabControl)window.FindName("SettingsTabControl");
            foreach (var tab in mainTabs.Items.OfType<TabItem>())
            {
                mainTabs.SelectedItem = tab; window.UpdateLayout();
                var categories = Descendants(window).OfType<TabControl>().FirstOrDefault(item => item != mainTabs && item.IsVisible);
                var pages = categories?.Items.OfType<TabItem>().ToArray() ?? [tab];
                foreach (var page in pages)
                {
                    if (categories is not null) categories.SelectedItem = page;
                    window.UpdateLayout();
                    var scroll = Descendants(window).OfType<ScrollViewer>().FirstOrDefault(item => item.IsVisible && item.ScrollableHeight > 5);
                    if (scroll is null) continue;
                    scroll.ScrollToTop(); window.UpdateLayout();
                    var target = Descendants(scroll).OfType<FrameworkElement>().FirstOrDefault(item => item is Slider or TextBox or CheckBox) ?? scroll;
                    target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = target });
                    window.UpdateLayout();
                    if (scroll.VerticalOffset <= 0) throw new InvalidOperationException("Settings wheel did not move over control: " + page.Header);
                    tested++;
                }
            }
            if (tested < 6) throw new InvalidOperationException("Insufficient settings pages covered.");
            window.SelectDesktopSessionsPage(); window.UpdateLayout();
            Field<ListBox>("_desktopEnvironmentList").SelectedItem = Field<ListBox>("_desktopEnvironmentList").Items.Cast<EnvironmentProfile>().Single();
            Field<TextBox>("_desktopEnvironmentName").Text = "尚未保存的名称";
            var popup = Field<Popup>("_desktopAdvancedPopup");
            var panel = Field<Border>("_desktopAdvancedPanel"); panel.Width = 850; panel.Height = 350; panel.Visibility = Visibility.Visible;
            Field<TabControl>("_desktopAdvancedTabs").SelectedIndex = 1; popup.IsOpen = true;
            await PumpAsync(200);
            var scrollPopup = Descendants(panel).OfType<ScrollViewer>().First(item => item.IsVisible && item.ScrollableHeight > 0);
            var toggle = Descendants(Field<StackPanel>("_desktopHostSharedPaths")).OfType<CheckBox>().First();
            toggle.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = toggle });
            panel.UpdateLayout();
            if (scrollPopup.VerticalOffset <= 0) throw new InvalidOperationException("Popup wheel routing failed.");
            toggle.IsChecked = false; toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (Field<Grid>("_desktopEnvironmentColumns").IsEnabled) throw new InvalidOperationException("Environment mutations were not blocked during reconnect.");
            for (var index = 0; index < 100 && (calls == 0 || Field<bool>("_sharingBusy")); index++) await PumpAsync(20);
            if (calls != 1 || !coordinator.Current.DesktopSessions.Environments.Single().DisabledHostSharedPaths.Contains(paths[0]))
                throw new InvalidOperationException("Sharing switch did not immediately persist and refresh.");
            if (Field<TextBox>("_desktopEnvironmentName").Text != "尚未保存的名称") throw new InvalidOperationException("Sharing discarded an unsaved name.");
            if (coordinator.Current.DesktopSessions.Environments.Single().Name != profile.Name) throw new InvalidOperationException("Sharing persisted unrelated draft fields.");
            var disk = await store.LoadAsync(CancellationToken.None);
            if (!disk.DesktopSessions.Environments.Single().DisabledHostSharedPaths.Contains(paths[0])) throw new InvalidOperationException("Sharing not saved on disk.");
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(panel);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(output, "sharing-list.png"))) png.Save(file);
            Console.WriteLine(FormattableString.Invariant($"settings.scrollPages={tested};popupWheel=PASS;sharingSwitchPersistence=PASS;refreshCallback=PASS;unsavedDraftPreserved=PASS"));
        }
        finally { window.Hide(); window.Close(); }
    }
}
