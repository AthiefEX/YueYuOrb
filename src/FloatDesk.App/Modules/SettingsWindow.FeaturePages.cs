using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using FloatDesk.Core.Assistant;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;
using FloatDesk.Windows.Network;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private readonly HashSet<string> _featurePageIds = new(StringComparer.Ordinal);

    private void InitializeFeaturePages(
        SteamNetworkController? steamNetwork,
        IAssistantStore? assistantStore,
        IAssistantCredentialStore? assistantCredentials,
        Action? openAssistant,
        Action? openBrowser,
        FileLogger? diagnosticLogger,
        Func<IReadOnlyDictionary<string, object?>>? supportInfo,
        CompatibilityService? compatibilityService)
    {
        InitializeDesktopSessionsSettings();
        InitializeAutomationSettings();
        OrganizeSettingsNavigation();
        InitializeNetworkSettings(steamNetwork);
        InitializeUserDataAndBackgroundSettings();
        InitializeAssistantSettings(assistantStore, assistantCredentials, openAssistant);
        InitializeDiagnosticSettings(diagnosticLogger, supportInfo);
        InitializeEnvironmentRepairPage(openAssistant, openBrowser);
        InitializeCompatibilitySettings(compatibilityService);
        ConsolidateDiagnosticsNavigation();
        GroupNavigationItems();
    }

    internal TabItem AddFeaturePage(string id, string title, FrameworkElement content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(content);
        if (!_featurePageIds.Add(id))
            throw new InvalidOperationException($"Duplicate settings page: {id}.");

        var tab = new TabItem
        {
            Header = NavigationHeader(title, id switch
            {
                "network" => "\uE968",
                "assistant" => "\uE99A",
                _ => "\uE713"
            }),
            Content = content,
            Style = (Style)FindResource("NavigationTabItemStyle")
        };
        AutomationProperties.SetName(tab, title);
        SettingsTabControl.Items.Insert(Math.Max(0, SettingsTabControl.Items.Count - 1), tab);
        return tab;
    }

    private StackPanel NavigationHeader(string title, string icon)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        var symbol = new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("SettingsIconFont"),
            FontSize = 15, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        symbol.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), 1)
        });
        header.Children.Add(symbol);
        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), 1)
        });
        header.Children.Add(label);
        return header;
    }

    private void GroupNavigationItems()
    {
        var tabs = SettingsTabControl.Items.OfType<TabItem>().ToArray();
        var groups = new (string Title, string[] Pages)[]
        {
            ("通用", ["常规", "悬浮球与轮盘"]),
            ("核心工具", ["悬浮浏览器", "实时翻译", "音频", "亮度", "桌面分身", "自动任务"]),
            ("AI 与系统", ["AI助手", "网络加速", "诊断与修复", "关于"])
        };
        var index = 0;
        foreach (var (title, pages) in groups)
        {
            var grouped = pages.Select(name => tabs.FirstOrDefault(tab => AutomationProperties.GetName(tab) == name))
                .OfType<TabItem>().ToArray();
            if (grouped.Length == 0) continue;
            grouped[0].Tag = title;
            foreach (var tab in grouped)
            {
                if (SettingsTabControl.Items.IndexOf(tab) != index)
                {
                    SettingsTabControl.Items.Remove(tab);
                    SettingsTabControl.Items.Insert(index, tab);
                }
                index++;
            }
        }
    }
}
