using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Assistant;
using FloatDesk.App.Views;
using FloatDesk.Core.Assistant;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;
using Button = System.Windows.Controls.Button;
using Panel = System.Windows.Controls.Panel;
using Popup = System.Windows.Controls.Primitives.Popup;
using Brushes = System.Windows.Media.Brushes;
using Application = System.Windows.Application;

namespace SettingsWindowProbe;

internal static partial class Program
{
    /// <summary>
    /// Visual checks for the assistant chrome that no property assertion can prove: the empty
    /// conversation state, the borderless icon toolbar, the glass send disc, the ring stop button,
    /// and whether every popup opened from that toolbar lands on the floating surface style.
    /// </summary>
    private static async Task VerifyAssistantAppearanceAsync()
    {
        var output = Path.Combine(Environment.CurrentDirectory, "artifacts", "assistant-ui-refresh-1.4.42-evidence");
        Directory.CreateDirectory(output);
        var paths = new AppDataPaths(Path.Combine(output, "isolated-profile-" + Guid.NewGuid().ToString("N"))); paths.EnsureCreated();
        var baseline = AppSettings.CreateDefault();
        var settings = baseline with
        {
            General = baseline.General with { Theme = AppTheme.Dark },
            Assistant = new() { Enabled = true, Endpoint = "http://127.0.0.1:9/v1", Model = "appearance-probe" }
        };
        var coordinator = new AssistantProbeCoordinator(settings);
        using var store = new AssistantStore(Path.Combine(paths.Root, "assistant", "assistant.db"));
        using var http = AssistantApiClient.CreateHttpClient();
        using var runtime = new AssistantRuntime(() => coordinator.Current.Assistant, store, new AssistantApiClient(http), new AssistantProbeCredentials());
        using var window = new AssistantWindow(paths, coordinator, store, runtime, () => { });
        try
        {
            ThemeService.Apply(AppTheme.Dark);
            window.Show(); await Task.Delay(900);
            window.UpdateLayout();
            AssertAssistantShellPalette(window);

            var emptyState = (FrameworkElement)Field(window, "_emptyState")!;
            if (emptyState.Visibility != Visibility.Visible) throw new InvalidOperationException("A fresh conversation still shows chrome instead of the empty state.");
            if (((Panel)emptyState).Children.Count != 3) throw new InvalidOperationException("The empty state lost its mark, title or hint.");
            CaptureProbeWindow(window, Path.Combine(output, "assistant-empty-Dark.png"));
            Console.WriteLine("assistant.appearance.emptyState=PASS");

            var send = (Button)Field(window, "_send")!;
            var stop = (Button)Field(window, "_stop")!;
            AssertDisc(send, "发送");
            AssertDisc(stop, "停止");
            Console.WriteLine("assistant.appearance.circularSendStop=PASS");

            var iconStyle = (Style)window.FindResource("IconButtonStyle");
            var icons = Descendants(window).OfType<Button>().Where(button => Equals(button.Style, iconStyle)).ToArray();
            if (icons.Length < 6) throw new InvalidOperationException("Expected the ghost icon style to drive the toolbar, found " + icons.Length + ".");
            foreach (var icon in icons)
            {
                if (icon.BorderThickness.Left != 0 || !Equals(icon.Background, Brushes.Transparent))
                    throw new InvalidOperationException("Icon button '" + AutomationProperties.GetName(icon) + "' still paints a frame.");
            }
            Console.WriteLine("assistant.appearance.borderlessIcons=PASS;count=" + icons.Length);

            var target = Descendants(window).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "任务对象：自动 / 主桌面 / 分身");
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(400);
            var menu = target.ContextMenu;
            if (menu is not { IsOpen: true }) throw new InvalidOperationException("The target menu did not open.");
            var surface = FloatingSurface(menu) ?? throw new InvalidOperationException("The target menu draws no floating surface.");
            AssertSurface(surface, "任务对象菜单", 12);
            if (menu.ActualWidth > 40) CaptureProbeElement(menu, Path.Combine(output, "assistant-menu-target.png"));
            menu.IsOpen = false;
            Console.WriteLine("assistant.appearance.targetMenuSurface=PASS;width=" + menu.ActualWidth.ToString("0", System.Globalization.CultureInfo.InvariantCulture));

            var skill = Descendants(window).OfType<Button>().Single(button => AutomationProperties.GetName(button).StartsWith("@ 调用Skill", StringComparison.Ordinal));
            skill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(400);
            var skillMenu = skill.ContextMenu;
            if (skillMenu is null || !skillMenu.IsOpen) throw new InvalidOperationException("The Skill menu did not open.");
            if (FloatingSurface(skillMenu) is not { } skillSurface) throw new InvalidOperationException("The Skill menu draws no floating surface.");
            AssertSurface(skillSurface, "Skill菜单", 12);
            skillMenu.IsOpen = false;
            Console.WriteLine("assistant.appearance.skillMenuSurface=PASS");

            var opacityAnchor = Descendants(window).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "窗口透明度");
            opacityAnchor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(400);
            var popup = (Popup?)Field(window, "_opacityPopup");
            if (popup is not { IsOpen: true, Child: Border card }) throw new InvalidOperationException("The opacity popup did not open onto a card.");
            AssertSurface(card, "不透明度弹层", 12);
            if (card.ActualWidth > 40) CaptureProbeElement(card, Path.Combine(output, "assistant-popup-opacity.png"));
            popup.IsOpen = false;
            Console.WriteLine("assistant.appearance.opacityCardSurface=PASS");

            // The confirmation dialog is modal, so capture it from a timer that fires inside its
            // nested message loop and then closes it with a negative answer.
            var confirm = Path.Combine(output, "assistant-confirm-dialog.png");
            var captured = false;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(candidate => candidate.Title == "确认本次外发" && candidate.IsVisible);
                if (dialog is null) return;
                CaptureProbeWindow(dialog, confirm);
                captured = dialog.ActualWidth > 300;
                dialog.DialogResult = false;
            };
            timer.Start();
            var dialogType = typeof(AssistantWindow).Assembly.GetType("FloatDesk.App.Views.AssistantTextDialog")!;
            var show = dialogType.GetMethod("Show", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
            var answer = (string?)show.Invoke(null, [window, "确认本次外发", "目标：api.deepseek.com\n模型：deepseek-flash\n\n以下是实际外发的消息和工具内容：\n请把工具栏的按钮改成没有外框的图标。", true, false, CancellationToken.None]);
            if (answer is not null) throw new InvalidOperationException("Cancelling the confirmation dialog returned content.");
            if (!captured) throw new InvalidOperationException("The confirmation dialog never rendered for capture.");
            Console.WriteLine("assistant.appearance.confirmDialog=PASS");

            // A message that arrives through the same entry point streaming uses must retire the
            // empty state; reading the store again would hit the runtime's per-session cache.
            var sessionId = window.CurrentSessionId ?? throw new InvalidOperationException("The window never selected a session.");
            var addMessage = typeof(AssistantWindow).GetMethod("AddMessageView", BindingFlags.NonPublic | BindingFlags.Instance)!;
            addMessage.Invoke(window, [new AssistantMessage(Guid.NewGuid(), sessionId, "user", "请把工具栏的按钮改成没有外框的图标，发送改成圆形。", DateTimeOffset.UtcNow)]);
            addMessage.Invoke(window, [new AssistantMessage(Guid.NewGuid(), sessionId, "assistant", "已改好：图标按钮不再画外框，发送与停止都是圆形；弹窗统一为圆角浮层。", DateTimeOffset.UtcNow)]);
            window.UpdateLayout();
            if (emptyState.Visibility != Visibility.Collapsed) throw new InvalidOperationException("The empty state survived a conversation with content.");
            CaptureProbeWindow(window, Path.Combine(output, "assistant-message-Dark.png"));
            Console.WriteLine("assistant.appearance.emptyStateRetires=PASS");

            ThemeService.Apply(AppTheme.Light);
            await coordinator.UpdateAsync(current => current with { General = current.General with { Theme = AppTheme.Light } }, CancellationToken.None);
            await Task.Delay(450); window.UpdateLayout();
            AssertAssistantShellPalette(window);
            CaptureProbeWindow(window, Path.Combine(output, "assistant-message-Light.png"));
            AssertDisc(send, "发送");
            Console.WriteLine("assistant.appearance.lightTheme=PASS");
        }
        finally { window.Dispose(); }
    }

    private static void AssertAssistantShellPalette(Window window)
    {
        var expected = (SolidColorBrush)Application.Current.FindResource("ToolWindowContentBrush");
        if (window.Content is not Border { Background: SolidColorBrush background } || background.Color != expected.Color)
            throw new InvalidOperationException("The assistant shell background is out of sync with the application palette.");
    }

    /// <summary>Proves the control is built from ellipses rather than a rounded rectangle.</summary>
    private static void AssertDisc(Button button, string name)
    {
        button.ApplyTemplate();
        if (Math.Abs(button.ActualWidth - button.ActualHeight) > 0.51)
            throw new InvalidOperationException(name + " is not square, so it cannot read as a circle.");
        var ellipses = Descendants(button).OfType<System.Windows.Shapes.Ellipse>().ToArray();
        if (ellipses.Length == 0) throw new InvalidOperationException(name + " has no circular surface.");
        if (Descendants(button).OfType<Border>().Any(border => border.CornerRadius.TopLeft > 0))
            throw new InvalidOperationException(name + " still draws a rounded rectangle behind the glyph.");
    }

    private static Border? FloatingSurface(DependencyObject root) =>
        Descendants(root).OfType<Border>()
            .Where(border => border.CornerRadius.TopLeft >= 12 && border.Effect is not null)
            .OrderByDescending(border => border.ActualWidth)
            .FirstOrDefault();

    private static void AssertSurface(Border border, string name, double minimumRadius)
    {
        if (border.CornerRadius.TopLeft < minimumRadius) throw new InvalidOperationException(name + " kept square corners.");
        if (border.Effect is not System.Windows.Media.Effects.DropShadowEffect) throw new InvalidOperationException(name + " floats without a shadow.");
        if (border.Background is not SolidColorBrush surface) throw new InvalidOperationException(name + " is not painted with the themed popup surface.");
        if (surface.Color.A < 200) throw new InvalidOperationException(name + " is translucent enough to lose the menu text.");
    }

    private static object? Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(instance);
}
