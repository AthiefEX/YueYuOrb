using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using FloatDesk.Core.Models;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _vmDeletionBusy;
    private HyperVDeletionReceiptStore VmDeletionReceipts => new(Path.Combine(_paths.Root, "desktop-sessions", "deletions"));

    private async Task DeleteHyperVEnvironmentAsync(EnvironmentProfile environment, Guid vmId)
    {
        try
        {
            var vm = (await _hyperVVmManager.ListAsync(CancellationToken.None)).FirstOrDefault(item => item.Id == vmId);
            if (vm is { OwnedByProduct: true }) { await DeleteHyperVVmWithPreviewAsync(vm); return; }
            if (!ConfirmDataChange("移除分身配置", vm is null ? "此虚拟机已不在 Hyper-V 注册列表中。仅移除月语配置；不会猜测或删除磁盘文件。" :
                "此虚拟机不是月语创建的产品虚拟机。仅移除月语中的配置，保留虚拟机和磁盘；请通过 Hyper-V 管理器管理其文件。")) return;
            _viewModel.RemoveDesktopSessionEnvironment(environment.Id);
            _selectedDesktopEnvironmentId = null; RefreshDesktopSessionsPage();
            SetDesktopSessionStatus("已移除配置草稿，点击应用保存；虚拟机文件保留。");
        }
        catch (Exception error) { await ReportVmDeletionErrorAsync(error); }
    }

    private async Task DeleteHyperVVmWithPreviewAsync(HyperVVirtualMachine vm)
    {
        if (_vmDeletionBusy) return;
        if (!vm.OwnedByProduct) { SetDesktopSessionStatus("仅能删除由月语创建的虚拟机；外部虚拟机可移除配置。", false); return; }
        _vmDeletionBusy = true;
        try
        {
            _hyperVVmStatus.Text = "正在核对磁盘、检查点、共享引用和文件大小…";
            var plan = await _hyperVVmManager.PreviewDeleteAsync(vm.Id, CancellationToken.None);
            if (!ConfirmVmDeletion(plan, false)) return;
            _hyperVVmStatus.Text = "正在删除已确认的虚拟机与专属文件…";
            var result = await _hyperVVmManager.DeletePlannedAsync(plan, VmDeletionReceipts, CancellationToken.None);
            if (result.VmRemoved) await RemoveDeletedVmConfigurationAsync(vm.Id);
            await RefreshHyperVVmsAsync();
            ShowVmDeletionResult(plan, result);
        }
        catch (Exception error) { await ReportVmDeletionErrorAsync(error); }
        finally { _vmDeletionBusy = false; }
    }

    private bool ConfirmVmDeletion(HyperVVmDeletionPlan plan, bool retry) => CreateVmDeletionDialog(plan, retry).ShowDialog() == true;

    private Window CreateVmDeletionDialog(HyperVVmDeletionPlan plan, bool retry)
    {
        var dialog = new Window { Owner = this, Title = retry ? "清理删除残留" : "删除虚拟机与专属文件", Width = 660, Height = 510,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        var layout = new DockPanel { Margin = new Thickness(22) };
        var buttons = ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false),
            Button(retry ? "重新核对并清理" : "确认删除", (_, _) => dialog.DialogResult = true));
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        var content = new StackPanel();
        content.Children.Add(SectionTitle(plan.Name));
        content.Children.Add(Description((retry ? "将重新核对已注销虚拟机的残留文件。" : "将注销虚拟机，并永久删除下列专属文件。来宾系统和来宾文件无法恢复。") +
            "\n清单含 " + plan.Files.Count.ToString(CultureInfo.InvariantCulture) + " 个文件，文件大小合计约 " +
            (plan.FileBytes / 1073741824d).ToString("0.00", CultureInfo.InvariantCulture) + " GiB（不是虚拟磁盘标称容量）。"));
        foreach (var file in plan.Files) content.Children.Add(Description("删除 · " + file.Path));
        foreach (var kept in plan.Preserved) content.Children.Add(Description("保留 · " + kept.Path + "\n" + kept.Reason));
        content.Children.Add(Description("只清理确认文件及其空目录；外部模板、ISO、共享盘与未知文件保留。文件被占用或发生变化时留下重试记录。"));
        layout.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = layout; GlassWindowFrame.WrapStandardWindow(dialog);
        return dialog;
    }

    private async Task RetryHyperVDeletionAsync()
    {
        if (_vmDeletionBusy) return;
        try
        {
            var pending = VmDeletionReceipts.ReadPending();
            if (pending.Count == 0)
            {
                _hyperVVmStatus.Text = "没有待重试的删除记录；不会猜测清理未知目录。";
                SetDesktopSessionStatus(_hyperVVmStatus.Text); return;
            }
            var dialog = new Window { Owner = this, Title = "删除残留记录", Width = 540, Height = 350,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
            dialog.SetResourceReference(ForegroundProperty, "SettingsInkBrush");
            var body = new DockPanel { Margin = new Thickness(20) };
            var list = new ListBox { ItemsSource = pending, DisplayMemberPath = nameof(HyperVVmDeletionPlan.Name), SelectedIndex = 0,
                Style = (Style)dialog.FindResource("ToolWindowListBoxStyle") };
            var controls = ButtonRow(Button("取消", (_, _) => dialog.DialogResult = false), Button("查看清单", (_, _) => dialog.DialogResult = true));
            DockPanel.SetDock(controls, Dock.Bottom); body.Children.Add(controls); body.Children.Add(list);
            dialog.Content = body; GlassWindowFrame.WrapStandardWindow(dialog);
            if (dialog.ShowDialog() != true || list.SelectedItem is not HyperVVmDeletionPlan plan || !ConfirmVmDeletion(plan, true)) return;
            _vmDeletionBusy = true;
            var result = await _hyperVVmManager.RetryCleanupAsync(plan, VmDeletionReceipts, CancellationToken.None);
            if (result.VmRemoved) await RemoveDeletedVmConfigurationAsync(plan.VmId);
            ShowVmDeletionResult(plan, result);
        }
        catch (Exception error) { await ReportVmDeletionErrorAsync(error); }
        finally { _vmDeletionBusy = false; }
    }

    private void ShowVmDeletionResult(HyperVVmDeletionPlan plan, HyperVVmDeletionResult result)
    {
        var text = result.Remaining.Count > 0 ? "虚拟机已注销，但部分文件仍被占用或已变化；请点击清理删除残留重试。" :
            "虚拟机及确认的专属文件已删除。";
        text += " 本次删除文件 " + result.DeletedFiles.ToString(CultureInfo.InvariantCulture) + " 个，大小约 " +
            (result.DeletedBytes / 1073741824d).ToString("0.00", CultureInfo.InvariantCulture) + " GiB。";
        if (plan.Preserved.Count > 0) text += " 外部、共享或未知文件已保留，详见删除预览。";
        _hyperVVmStatus.Text = text; SetDesktopSessionStatus(text, result.Remaining.Count == 0);
    }
    private async Task RemoveDeletedVmConfigurationAsync(Guid vmId)
    {
        foreach (var environment in _viewModel.DesktopSessionEnvironments.Where(item => item.Backend == DesktopSessionBackendKind.HyperV &&
            Guid.TryParse(item.BackendProfileId, out var id) && id == vmId).ToArray()) _viewModel.RemoveDesktopSessionEnvironment(environment.Id);
        var saved = await _settings.UpdateAsync(current =>
        {
            var removed = current.DesktopSessions.Environments.Where(item => item.Backend == DesktopSessionBackendKind.HyperV &&
                Guid.TryParse(item.BackendProfileId, out var id) && id == vmId).Select(item => item.Id).ToHashSet();
            return current with { DesktopSessions = DesktopSessionModePolicy.Normalize(current.DesktopSessions with
            {
                Environments = current.DesktopSessions.Environments.Where(item => !removed.Contains(item.Id)).ToArray(),
                Tasks = current.DesktopSessions.Tasks.Where(item => !removed.Contains(item.EnvironmentId)).ToArray(),
                McpAllowedEnvironments = current.DesktopSessions.McpAllowedEnvironments.Where(id => !removed.Contains(id)).ToArray()
            }) };
        }, CancellationToken.None);
        if (!saved.Success) throw new InvalidOperationException("HyperVDeletedButConfigurationSaveFailed");
        _selectedDesktopEnvironmentId = null; RefreshDesktopSessionsPage();
    }
    private async Task ReportVmDeletionErrorAsync(Exception error)
    {
        var code = HyperVVmDeletion.FailureCode(error);
        var text = code switch
        {
            "HyperVVmMustBeOff" => "虚拟机尚未关机，请先正常关机再删除。",
            "HyperVDeletionPlanChanged" => "预览后文件或磁盘引用已变化，已停止删除。请刷新清单后重新确认。",
            "HyperVDiskStillAttached" => "虚拟磁盘仍被挂载或占用，已停止删除；请解除挂载后重试。",
            "HyperVVmStillRegistered" => "此虚拟机仍在注册列表中，不能按残留文件清理。请刷新后使用正常删除入口。",
            "HyperVVmOwnershipRequired" => "未能验证产品所有权，不会删除外部虚拟机或其磁盘。",
            "HyperVDeletionReparsePoint" or "HyperVDeletionRootUnsafe" or "HyperVDeletionPathUnsafe" => "存储路径包含链接或越过专属目录，已停止删除以保护其他文件。",
            _ => "删除未完成；不会显示为清理成功。请确认已关机并刷新后重试。若虚拟机已经注销，可使用清理删除残留；详细原因请导出诊断包。"
        };
        _hyperVVmStatus.Text = text; SetDesktopSessionStatus(text, false);
        await _diagnosticLogger.WriteAsync("hyperv.delete.reason", new Dictionary<string, object?> { ["errorCode"] = code });
        await _diagnosticLogger.WriteExceptionAsync("hyperv.delete.failed", error, "VmDeletion");
    }
}
