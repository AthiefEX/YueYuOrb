using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private TabItem _diagnosticsTab = null!;
    private Task? _unifiedInspection;
    private TabControl _diagnosticCategories = null!;
    private readonly TextBlock _diagnosticsSummary = new() { Text = "待检查", FontSize = 12 };
    private Border _diagnosticsBadge = null!;

    private void ConsolidateDiagnosticsNavigation()
    {
        var about = SettingsTabControl.Items.OfType<TabItem>()
            .Single(tab => AutomationProperties.GetName(tab) == "关于");
        var categories = (TabControl)about.Content;
        var sections = categories.Items.OfType<TabItem>().ToDictionary(
            item => item.Header?.ToString() ?? string.Empty, StringComparer.Ordinal);

        var description = new StackPanel { Margin = new Thickness(20, 12, 20, 20), MaxWidth = 1080 };
        foreach (var name in new[] { "关于", "软件说明", "数据与隐私", "兼容性说明" })
        {
            if (!sections.TryGetValue(name, out var section)) continue;
            var body = DetachBody(section);
            if (body is FrameworkElement card) card.Margin = new Thickness(0, 0, 0, 12);
            description.Children.Add(body);
        }
        about.Content = new ScrollViewer
        {
            Content = description, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var diagnostics = new DockPanel { Margin = new Thickness(20, 12, 20, 20) };
        var controls = new StackPanel();
        var title = new DockPanel { LastChildFill = true };
        _diagnosticsBadge = StatusBadge(_diagnosticsSummary, "Warning");
        DockPanel.SetDock(_diagnosticsBadge, Dock.Right);
        title.Children.Add(_diagnosticsBadge);
        title.Children.Add(SectionTitle("诊断与修复"));
        controls.Children.Add(title);
        controls.Children.Add(_compatibilityStatus);
        controls.Children.Add(ButtonRow(_repairAll, _repairRefresh, ActionMenu("···", "更多诊断操作",
            MenuAction("全部确认", (_, _) => SetAllCompatibilityRisks(CompatibilityRiskDecision.Confirmed)),
            MenuAction("全部跳过", (_, _) => SetAllCompatibilityRisks(CompatibilityRiskDecision.Skipped)),
            MenuAction("已确认项", (_, _) => ShowCompatibilityWhitelist()),
            MenuAction("验证实际连接", async (_, _) => await VerifyDesktopConnectionAsync()),
            MenuAction("导出检查报告", async (_, _) => await ExportCompatibilityAsync()),
            MenuAction("导出故障档案", async (_, _) => await ExportCompatibilityIncidentAsync()),
            _diagnosticExportItem)));
        var banner = SettingsGroup(controls);
        DockPanel.SetDock(banner, Dock.Top);
        diagnostics.Children.Add(banner);

        _diagnosticCategories = CategoryTabs();
        AddCategory(_diagnosticCategories, "检查结果", DetachBody(sections["诊断与修复"]));
        AddCategory(_diagnosticCategories, "系统环境", DetachBody(sections["环境修复"]));
        AddCategory(_diagnosticCategories, "日志与导出", DetachBody(sections["诊断日志"]));
        diagnostics.Children.Add(_diagnosticCategories);
        _diagnosticsTab = new TabItem
        {
            Header = NavigationHeader("诊断与修复", "\uE9CE"),
            Style = (Style)FindResource("NavigationTabItemStyle"),
            Content = diagnostics
        };
        AutomationProperties.SetName(_diagnosticsTab, "诊断与修复");
        SettingsTabControl.Items.Insert(SettingsTabControl.Items.IndexOf(about), _diagnosticsTab);
        SettingsTabControl.SelectionChanged += async (_, args) =>
        {
            if (!_suppressRepairRefresh && ReferenceEquals(args.Source, SettingsTabControl) &&
                ReferenceEquals(SettingsTabControl.SelectedItem, _diagnosticsTab))
                await RunUnifiedInspectionAsync();
        };
    }

    private void UpdateDiagnosticsBadge(string status, string tone)
    {
        if (_diagnosticsBadge is null) return;
        _diagnosticsSummary.Text = status;
        SetStatusBadgeTone(_diagnosticsBadge, _diagnosticsSummary, tone);
    }

    private static UIElement DetachBody(TabItem item)
    {
        if (item.Content is not ScrollViewer { Content: UIElement body } host)
            throw new InvalidOperationException("InvalidDiagnosticsCategory");
        host.Content = null;
        return body;
    }

    private Task RunUnifiedInspectionAsync()
    {
        if (_unifiedInspection is { IsCompleted: false } running) return running;
        return _unifiedInspection = InspectUnifiedCoreAsync();
    }

    private async Task InspectUnifiedCoreAsync()
    {
        if (_repairBusy || _compatibilityRepairBusy) return;
        if (await CheckCompatibilityAsync() is { Environment: { } environment }) await RenderEnvironmentFactsAsync(environment);
    }

    private Task RunUnifiedRepairAsync() => RunUnifiedRepairCoreAsync(null, CancellationToken.None);
}
