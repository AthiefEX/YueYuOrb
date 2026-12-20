using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Infrastructure.Diagnostics;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private CompatibilityService _compatibility = null!;
    private StackPanel _compatibilityItems = null!;
    private TextBlock _compatibilityStatus = null!;
    private TabItem _compatibilityTab = null!;
    private bool _compatibilityBusy;
    private static readonly JsonSerializerOptions CompatibilityExportJson = new() { WriteIndented = true };
    private bool _compatibilityRepairBusy;
    private IncidentArchive _compatibilityIncidents = null!;
    private Guid? _lastCompatibilityIncident;
    private readonly CompatibilityRiskDecisionStore _riskDecisions = new();
    private CompatibilityWhitelist _compatibilityWhitelist = null!;
    private bool IsCompatibilityRiskAccepted(CompatibilityReport report, CompatibilityFinding finding) =>
        _compatibilityWhitelist.IsConfirmed(finding) ||
        finding.RequiresAcknowledgement && _riskDecisions.For(report) == CompatibilityRiskDecision.Confirmed;
    internal Func<bool, Task<bool>>? InstallationRiskGate { get; set; }

    private void InitializeCompatibilitySettings(CompatibilityService? service)
    {
        _compatibility = service ?? new CompatibilityService(_paths.Root, _settings, _diagnosticLogger);
        _compatibilityWhitelist = new CompatibilityWhitelist(_paths.Root);
        _compatibilityIncidents = new IncidentArchive(Path.Combine(_paths.Root, "incidents"), Path.Combine(_paths.Root, "logs"));
        var about = SettingsTabControl.Items.OfType<TabItem>().Single(tab => AutomationProperties.GetName(tab) == "关于");
        var categories = (TabControl)about.Content;
        var body = new StackPanel();
        var description = new StackPanel();
        description.Children.Add(SectionTitle("兼容性检查"));
        description.Children.Add(Description("检查权限、虚拟化、服务、设备错误及近 7 天的系统异常记录。"));
        body.Children.Add(SettingsGroup(description));
        _compatibilityStatus = Description("尚未检查。安装虚拟机前将自动执行检查。");
        _compatibilityItems = new StackPanel();
        body.Children.Add(_compatibilityItems);
        AddCategory(categories, "诊断与修复", body); _compatibilityTab = (TabItem)categories.Items[categories.Items.Count - 1];
    }

    public void SelectCompatibilityPage()
    {
        _suppressRepairRefresh = true;
        try { SettingsTabControl.SelectedItem = _diagnosticsTab; _diagnosticCategories.SelectedIndex = 0; }
        finally { _suppressRepairRefresh = false; }
    }
    private async Task PersistRepairVerificationAsync(IEnumerable<string> actions)
    {
        // Injected executors are test/simulation paths and cannot establish native repair evidence.
        if (EnvironmentRepairExecutor is not null) return;
        var supported = actions.Where(action => action is "enable-hyperv" or "start-hyperv-services" or "install-broker" or "enable-child" or "repair-terminal" or "install-webview").ToArray();
        if (supported.Length == 0) return;
        try
        {
            var report = await _compatibility.ScanAsync();
            foreach (var action in supported) _compatibility.RecordRepair(action, report);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException or JsonException)
        { await _diagnosticLogger.WriteExceptionAsync("compatibility.repair-evidence.failed", error, "RepairReadback"); }
    }
    public async Task<CompatibilityReport?> CheckCompatibilityAsync(CancellationToken token = default)
    {
        if (_compatibilityBusy) return null;
        _compatibilityBusy = true; _compatibilityStatus.Text = "正在只读检查系统、驱动和异常记录…";
        UpdateDiagnosticsBadge("检查中", "Warning");
        try
        {
            var history = _compatibility.History;
            var report = await _compatibility.ScanAsync(EnvironmentInspector ?? InspectCurrentEnvironmentAsync, token);
            RenderCompatibility(report);
            RefreshRepairContinuation(report);
            if (history.Repairs.Any(r => r.Verified))
                _compatibilityStatus.Text += " 已保留以往修复记录；当前结果来自重新检测，服务按需停止不会视为卸载。";
            return report;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException or JsonException)
        {
            _compatibilityStatus.Text = "检测未完成；状态为未知，不能判为安全或组件缺失。请导出诊断日志。";
            UpdateDiagnosticsBadge("检查未完成", "Danger");
            await RecordCompatibilityIncidentAsync("CompatibilityScanFailed", "compatibility.scan", error);
            await _diagnosticLogger.WriteExceptionAsync("compatibility.scan.failed", error, "CompatibilityScan"); return null;
        }
        finally { _compatibilityBusy = false; }
    }
    private void RenderCompatibility(CompatibilityReport report)
    {
        var visible = report.Findings.Where(f => !_compatibilityWhitelist.IsConfirmed(f)).ToArray();
        var pending = visible.Where(f => f.RequiresAcknowledgement).ToArray();
        var decision = _riskDecisions.For(report);
        if (report.InstallationBlocked) UpdateDiagnosticsBadge("发现阻塞", "Danger");
        else if (visible.Any(f => f.Severity is CompatibilitySeverity.Warning or CompatibilitySeverity.Unknown))
            UpdateDiagnosticsBadge("有待检查项", "Warning");
        else UpdateDiagnosticsBadge("检查完成", "Success");
        _compatibilityStatus.Text = report.InstallationBlocked ? "存在明确阻塞或关键未知状态，当前不应安装虚拟机。"
            : pending.Length > 0 && decision == CompatibilityRiskDecision.Confirmed ? "当前扫描的需确认项已整体确认；证据变化后需重新确认。"
            : pending.Length > 0 && decision == CompatibilityRiskDecision.Skipped ? "已跳过当前需确认项，可继续修复其他项目；安装虚拟机仍需确认风险。"
            : pending.Length > 0 ? "存在需确认的异常证据；可全部确认或跳过后继续修复其他项目。"
            : visible.Any(f => f.Severity == CompatibilitySeverity.Warning) ? "存在设备或软件提醒，不阻止自动修复；详情见下方。"
            : visible.Length < report.Findings.Count ? "已确认无影响的项目已收起；原始报告仍保留检测证据。"
            : "未发现当前安装的已知阻塞；不等于已排除全部系统风险。";
        _compatibilityItems.Children.Clear();
        foreach (var finding in visible)
        {
            var card = Card(); card.Margin = new Thickness(0, 8, 0, 0); var content = new StackPanel();
            var label = finding.Severity switch { CompatibilitySeverity.Blocker => "阻塞", CompatibilitySeverity.Warning when finding.RequiresAcknowledgement => "需确认", CompatibilitySeverity.Warning => "提醒", CompatibilitySeverity.Unknown => "未知", _ => "信息" };
            var header = new DockPanel { LastChildFill = true };
            var badge = StatusBadge(Description(label), finding.Severity switch
            {
                CompatibilitySeverity.Blocker => "Danger",
                CompatibilitySeverity.Warning or CompatibilitySeverity.Unknown => "Warning",
                _ => "Success"
            });
            DockPanel.SetDock(badge, Dock.Right);
            header.Children.Add(badge);
            header.Children.Add(SectionTitle(finding.Title));
            content.Children.Add(header);
            content.Children.Add(Description(finding.Evidence)); content.Children.Add(Description("处理方式：" + finding.Recommendation));
            if (finding.Guidance is { } guidance)
            {
                content.Children.Add(Description("风险评估：" + guidance.RiskLevel + "；" + guidance.PotentialImpact));
                content.Children.Add(Description("依据：" + guidance.Explanation + "  下一步：" + guidance.NextStep));
                content.Children.Add(Description("判断边界：" + guidance.Limitation));
                content.Children.Add(Description("官方资料：" + guidance.SourceUrl));
            }
            if (CompatibilityWhitelist.CanConfirm(finding))
                content.Children.Add(Button("确认此项无影响", (_, _) => ConfirmCompatibilityFinding(finding, report)));
            if (finding.RepairAction == "open-admin-settings") content.Children.Add(Button("打开管理员启动设置", () => SelectEnvironmentRepairPage(false)));
            else if (finding.RepairAction == "offer-restart") content.Children.Add(Button("重启选项", async (_, _) => await OfferEnvironmentRestartAsync()));
            card.Child = content; _compatibilityItems.Children.Add(card);
        }
        UpdateRepairAllButton();
    }
    private void SetAllCompatibilityRisks(CompatibilityRiskDecision decision)
    {
        var report = _compatibility.LastReport;
        if (report is null) { _compatibilityStatus.Text = "请先运行检查。"; return; }
        if (!report.Findings.Any(f => f.RequiresAcknowledgement && !_compatibilityWhitelist.IsConfirmed(f)))
        { _compatibilityStatus.Text = "当前没有待确认项。"; return; }
        _riskDecisions.Set(report, decision);
        RenderCompatibility(report);
    }
    private void ConfirmCompatibilityFinding(CompatibilityFinding finding, CompatibilityReport report)
    {
        if (!CompatibilityWhitelist.CanConfirm(finding)) return;
        var dialog = new Window { Owner = this, Title = "确认提醒", Width = 540, Height = 290,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var body = new DockPanel { Margin = new Thickness(22) };
        var buttons = ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false),
            Button("确认无影响", (_, _) => dialog.DialogResult = true));
        DockPanel.SetDock(buttons, Dock.Bottom); body.Children.Add(buttons);
        body.Children.Add(Description(finding.Title + "\n" + finding.Evidence +
            "\n\n确认后，此项在后续检查中收起，但原始报告仍保留。设备身份、事件时间或证据变化时会重新显示；确认不代表软件保证安全。"));
        dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
        if (dialog.ShowDialog() != true) return;
        try { _compatibilityWhitelist.Confirm(finding); _compatibilityWhitelist.Save(); _riskDecisions.Clear(); RenderCompatibility(report); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { _compatibilityWhitelist = new CompatibilityWhitelist(_paths.Root); _compatibilityStatus.Text = "保存确认项失败，请检查用户数据目录权限。"; _ = _diagnosticLogger.WriteExceptionAsync("compatibility.whitelist.failed", error, "WhitelistSave"); }
    }
    private void ShowCompatibilityWhitelist()
    {
        var dialog = new Window { Owner = this, Title = "已确认无影响", Width = 590, Height = 440,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var body = new DockPanel { Margin = new Thickness(20) };
        var selected = new List<(CheckBox Box, string Id)>();
        var list = new StackPanel();
        foreach (var entry in _compatibilityWhitelist.Items)
        {
            var box = new CheckBox { Content = "移除 · " + entry.Title + " · " + entry.Evidence,
                Margin = new Thickness(0, 6, 0, 6), Style = (Style)dialog.FindResource("CircularRemovalCheckBoxStyle") };
            selected.Add((box, entry.Id)); list.Children.Add(box);
        }
        if (selected.Count == 0) list.Children.Add(Description("暂无已确认项。"));
        var buttons = ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false),
            Button("保存", (_, _) => dialog.DialogResult = true));
        DockPanel.SetDock(buttons, Dock.Bottom); body.Children.Add(buttons);
        body.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
        if (dialog.ShowDialog() != true) return;
        try
        {
            _compatibilityWhitelist.Remove(selected.Where(item => item.Box.IsChecked == true).Select(item => item.Id));
            _compatibilityWhitelist.Save(); _riskDecisions.Clear();
            if (_compatibility.LastReport is { } report) RenderCompatibility(report);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { _compatibilityWhitelist = new CompatibilityWhitelist(_paths.Root); _compatibilityStatus.Text = "保存已确认项失败。"; _ = _diagnosticLogger.WriteExceptionAsync("compatibility.whitelist.failed", error, "WhitelistSave"); }
    }
    public Task RepairCompatibilityAsync(CancellationToken token = default) => RunUnifiedRepairCoreAsync(null, token);

    private async Task RecordCompatibilityIncidentAsync(string code, string stage, Exception error)
    {
        try { _lastCompatibilityIncident = await _compatibilityIncidents.RecordAsync(code, stage, "Unknown", error.Message, CancellationToken.None); }
        catch (Exception archiveError) when (archiveError is IOException or UnauthorizedAccessException)
        { await _diagnosticLogger.WriteExceptionAsync("compatibility.incident.failed", archiveError, "IncidentRecord"); }
    }
    private async Task ExportCompatibilityIncidentAsync()
    {
        var incident = _lastCompatibilityIncident ?? await _compatibilityIncidents.LatestAsync(CancellationToken.None);
        if (incident is null)
        { _compatibilityStatus.Text = "本次设置会话尚无可导出的故障档案。"; return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "月语故障档案|*.zip", FileName = "YueYu-incident.zip", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        try { await _compatibilityIncidents.ExportAsync(incident.Value, dialog.FileName, CancellationToken.None); _compatibilityStatus.Text = "故障档案已导出。"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        { _compatibilityStatus.Text = "故障档案导出失败，请检查目标目录权限。"; await _diagnosticLogger.WriteExceptionAsync("compatibility.incident-export.failed", error, "IncidentExport"); }
    }
    private async Task ExportCompatibilityAsync()
    {
        var report = _compatibility.LastReport ?? await CheckCompatibilityAsync(); if (report is null) return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "兼容性报告|*.json", FileName = "YueYu-compatibility.json", OverwritePrompt = true };
        if (dialog.ShowDialog(this) == true)
        {
            try { await File.WriteAllTextAsync(dialog.FileName, JsonSerializer.Serialize(report, CompatibilityExportJson)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { _compatibilityStatus.Text = "报告未导出，请检查目标目录权限。"; await _diagnosticLogger.WriteExceptionAsync("compatibility.export.failed", error, "CompatibilityExport"); }
        }
    }
    private async Task<bool> CheckInstallationRiskAsync(bool preparing)
    {
        if (InstallationRiskGate is not null) return await InstallationRiskGate(preparing);
        var report = await CheckCompatibilityAsync(); if (report is null) return false;
        var blocking = report.Findings.Where(f => f.BlocksInstallation && (!preparing || f.RepairAction is not ("enable-hyperv" or "start-hyperv-services"))).ToArray();
        if (blocking.Length > 0)
        {
            ShowPreparationStatus("兼容性检查发现阻塞，已停止安装。" + blocking[0].Recommendation);
            SelectCompatibilityPage(); return false;
        }
        var warnings = report.Findings.Where(f => f.RequiresAcknowledgement && !_compatibilityWhitelist.IsConfirmed(f)).ToArray();
        if (warnings.Length == 0 || _riskDecisions.For(report) == CompatibilityRiskDecision.Confirmed) return true;
        if (_riskDecisions.For(report) == CompatibilityRiskDecision.Skipped)
        {
            ShowPreparationStatus("已跳过当前需确认项；虚拟机安装仍需要明确确认风险。请点击“全部确认”或逐项核对。");
            SelectCompatibilityPage(); return false;
        }
        var dialog = new Window { Owner = this, Title = "安装前风险确认", Width = 580, Height = 410, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var body = new DockPanel { Margin = new Thickness(22) };
        var buttons = ButtonRow(Button("返回检查", (_, _) => dialog.DialogResult = false), Button("了解风险，继续", (_, _) => dialog.DialogResult = true));
        DockPanel.SetDock(buttons, Dock.Bottom); body.Children.Add(buttons);
        body.Children.Add(new ScrollViewer { Content = new TextBlock { Text = string.Join("\n\n", warnings.Select(f => f.Title + "\n" + f.Evidence + "\n" + f.Recommendation)) + "\n\n这些是相关证据，不代表已经证明某个软件导致崩溃。", TextWrapping = TextWrapping.Wrap }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
        if (dialog.ShowDialog() != true) { SelectCompatibilityPage(); return false; }
        _riskDecisions.Set(report, CompatibilityRiskDecision.Confirmed); return true;
    }
}
