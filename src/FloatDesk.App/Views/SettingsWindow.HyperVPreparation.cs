using System.Diagnostics;
using FloatDesk.Windows.DesktopSessions;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _hyperVInstallationPreparing;
    private System.Windows.Controls.ProgressBar? _vmPreparationBar;
    private System.Windows.Controls.TextBlock? _vmPreparationStage;

    private void UpdatePreparationProgress(SetupProgress progress)
    {
        if (_vmPreparationBar is null || _vmPreparationStage is null) return;
        _vmPreparationBar.Visibility = System.Windows.Visibility.Visible;
        _vmPreparationBar.IsIndeterminate = !progress.Percent.HasValue;
        _vmPreparationBar.Value = progress.Percent ?? 0;
        var stage = progress.Stage switch
        { "Role" => "虚拟化组件", "Tools" => "管理工具", "PowerShell" => "PowerShell 管理模块", "Boot" => "启动项", "Network" => "网络交换机", _ => "状态复查" };
        _vmPreparationStage.Text = progress.Percent is { } percent
            ? $"{stage} · 当前阶段 {percent.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture)}%"
            : stage + " · 正在处理（此阶段无可量化进度）";
    }

    private void FinishPreparationProgress(bool ready)
    {
        if (_vmPreparationBar is null || _vmPreparationStage is null) return;
        _vmPreparationBar.IsIndeterminate = false;
        _vmPreparationBar.Value = ready ? 100 : 0;
        _vmPreparationStage.Text = ready ? "环境与网络已通过复查" : "准备已结束，请查看状态说明；未标记为全部完成";
    }
    internal Func<Task<int>>? HyperVPreparationExecutor { get; set; }
    internal Func<Task<HyperVFeatureStatus>>? HyperVStatusInspector { get; set; }
    private async Task PrepareHyperVInstallationAsync()
    {
        if (_hyperVInstallationPreparing || _hyperVFeatureOperationRunning || _vmNetworkSetupRunning)
        { ShowPreparationStatus("正在准备环境或网络，请等待当前操作完成。"); return; }
        var ready = false;
        UpdatePreparationProgress(new("Verify", null));
        try { ready = await CheckInstallationRiskAsync(preparing: true) && await EnsureHyperVInstallationReadyAsync(); }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        { ShowPreparationStatus("已取消管理员授权，可再次点击一键准备。"); }
        catch (Exception error)
        {
            ShowPreparationStatus("环境与网络准备未完成，请导出诊断日志。");
            await _diagnosticLogger.WriteExceptionAsync("hyperv.preparation.failed", error, "PrepareHyperV");
        }
        finally { FinishPreparationProgress(ready); }
    }

    private async Task<int> PrepareHyperVComponentsAsync()
    {
        if (_hyperVFeatureOperationRunning) return 170;
        _hyperVFeatureOperationRunning = true;
        UpdatePreparationProgress(new("Role", null));
        ShowPreparationStatus("正在准备 Hyper-V、管理工具及启动项；只需一次管理员授权，请勿退出软件…");
        try
        {
            // Do not unlock or kill Windows servicing while it is still running.
            var exit = await (HyperVPreparationExecutor?.Invoke() ?? RunHyperVPreparationProcessAsync());
            await _diagnosticLogger.WriteAsync("hyperv.preparation.finished", new Dictionary<string, object?>
                { ["exitCode"] = exit, ["restartRequired"] = exit == 3010 });
            if (exit == 3010)
            {
                ShowPreparationStatus("Hyper-V 和管理工具已处理，需要重启电脑后才能继续安装。请保存工作后自行重启，再打开此安装页；不会自动重启或创建虚拟机。");
                return exit;
            }
            if (exit != 0)
            {
                var reason = exit switch
                {
                    51001 => "系统未提供可用的 Hyper-V 角色，或组件查询失败。家庭版和精简系统不能由普通依赖安装补齐。",
                    51002 => "Windows 可选组件状态查询失败，请检查系统组件源。",
                    51003 => "Hyper-V 启动项配置未完成。",
                    51004 => "组件安装后 PowerShell 管理模块仍无法加载，请重启后重试并检查系统组件。",
                    51005 => "Hyper-V 管理服务无法启动，请检查硬件虚拟化；来宾内还需外层宿主开放嵌套虚拟化。",
                    _ => "Windows 组件安装失败，请检查系统组件源及 DISM 日志。"
                };
                ShowPreparationStatus($"环境准备未完成（代码 {exit}）：{reason} 可在诊断与修复页面导出诊断日志。");
                return exit;
            }
            var status = await (HyperVStatusInspector?.Invoke() ?? HyperVFeatureManagement.ReadStatusAsync());
            _hyperVFeatureSnapshot = status;
            await _diagnosticLogger.WriteAsync("hyperv.preparation.verified", new Dictionary<string, object?>
            {
                ["featureEnabled"] = status.FeatureEnabled, ["managementToolsAvailable"] = status.ManagementToolsAvailable,
                ["hypervisorRunning"] = status.HypervisorRunning, ["hypervisorLaunchEnabled"] = status.HypervisorLaunchEnabled,
                ["restartRequired"] = status.RestartRequired
                , ["featureQueryExitCode"] = status.FeatureQueryExitCode, ["bootQueryExitCode"] = status.BootQueryExitCode
            });
            if (!status.QueriesSucceeded)
            {
                ShowPreparationStatus(AdministratorStartup.IsElevated()
                    ? "组件安装命令已成功，但系统状态查询失败，不能认定为组件缺失。请导出日志查看查询退出码。"
                    : "组件安装命令已成功，但当前月语为普通权限，无法读取完整安装与启动项状态。请在环境修复开启默认管理员启动，从托盘退出后重新打开，再继续安装；无需反复安装组件。");
                return 740;
            }
            if (!HyperVPreparationPolicy.CanContinue(exit, status))
            {
                var restart = status.RestartRequired || (status.FeatureEnabled && status.HypervisorLaunchEnabled && !status.HypervisorRunning);
                ShowPreparationStatus(restart
                    ? "组件已配置，但虚拟化宿主尚未就绪。请重启后继续；若仍未就绪，请检查 BIOS 虚拟化或外层虚拟机的嵌套虚拟化。"
                    : "安装命令已结束，但管理工具或启动条件复查未通过，尚不能安装虚拟机。请导出诊断日志。");
                return restart ? 3010 : 50;
            }
            ShowPreparationStatus("Hyper-V 和 PowerShell 管理工具已就绪，正在刷新网络交换机…");
            await RefreshVmSwitchesAsync();
            RefreshDesktopDiagnostics();
            return 0;
        }
        finally { _hyperVFeatureOperationRunning = false; if (!_hyperVInstallationPreparing) FinishPreparationProgress(false); }
    }

    private async Task<int> RunHyperVPreparationProcessAsync()
    {
        var capture = AdministratorStartup.IsElevated();
        var progress = new Progress<SetupProgress>(UpdatePreparationProgress);
        using var process = Process.Start(HyperVFeatureManagement.CreatePreparationCommand(capture))
            ?? throw new InvalidOperationException("HyperVPreparationUnavailable");
        var output = capture ? ReadPreparationOutputAsync(process.StandardOutput, progress) : Task.CompletedTask;
        var errors = capture ? ReadPreparationOutputAsync(process.StandardError, null) : Task.CompletedTask;
        await process.WaitForExitAsync();
        await Task.WhenAll(output, errors);
        return process.ExitCode;
    }

    private static async Task ReadPreparationOutputAsync(StreamReader reader, IProgress<SetupProgress>? progress)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            if (progress is not null && SetupProgress.TryParse(line, out var update)) progress.Report(update!);
    }

    private void ShowPreparationStatus(string text)
    {
        if (_hyperVFeatureStatus is not null) _hyperVFeatureStatus.Text = text;
        if (_vmSwitchStatus is not null) _vmSwitchStatus.Text = text;
        if (_vmInstallProgress is not null) _vmInstallProgress.Text = text;
    }

    private async Task<bool> EnsureHyperVInstallationReadyAsync()
    {
        if (_hyperVInstallationPreparing || _hyperVFeatureOperationRunning || _vmNetworkSetupRunning)
        { ShowPreparationStatus("环境或网络正在准备，请等待当前操作完成。"); return false; }
        _hyperVInstallationPreparing = true;
        var ready = false;
        UpdatePreparationProgress(new("Verify", null));
        try
        {
            await SaveHyperVCreationDraftAsync();
            var inventory = await (SwitchInspector?.Invoke(CancellationToken.None)
                ?? _vmResources.InspectSwitchesAsync(CancellationToken.None));
            var status = await (HyperVStatusInspector?.Invoke() ?? HyperVFeatureManagement.ReadStatusAsync());
            _hyperVFeatureSnapshot = status;
            // Having a switch/module is not proof the hypervisor has booted. For example,
            // vmms can enumerate existing VMs even when hypervisorlaunchtype was disabled.
            if (inventory.Code is "ModuleUnavailable" or "VmmsUnavailable" or "VmmsNotRunning" ||
                !HyperVPreparationPolicy.CanContinue(0, status))
            {
                var exit = await PrepareHyperVComponentsAsync();
                await PersistRepairVerificationAsync(["enable-hyperv"]);
                if (exit == 3010) await OfferEnvironmentRestartAsync();
                if (exit != 0) return false;
            }
            await RefreshVmSwitchesAsync();
            UpdatePreparationProgress(new("Network", null));
            if (_vmSwitch.SelectedItem is not HyperVSwitch)
                await PrepareHyperVNetworkAsync();
            if (_vmSwitch.SelectedItem is HyperVSwitch) await SaveHyperVCreationDraftAsync();
            ready = _vmSwitch.SelectedItem is HyperVSwitch;
            return ready;
        }
        finally { _hyperVInstallationPreparing = false; FinishPreparationProgress(ready); }
    }

    private async Task SaveHyperVCreationDraftAsync()
    {
        if (!int.TryParse(_vmCpu.Text, out var cpu) || !long.TryParse(_vmMemory.Text, out var memory) || !long.TryParse(_vmDisk.Text, out var disk))
            throw new InvalidOperationException("请先填写有效的 CPU、内存和磁盘容量。");
        var draft = _settings.Current.HyperVAutomation with
        {
            StorageDirectory = _vmStorage.Text.Trim(), CpuCount = cpu, MemoryStartupMiB = memory, MemoryMaximumMiB = memory,
            DiskSizeGiB = disk, SwitchName = (_vmSwitch.SelectedItem as HyperVSwitch)?.Name ?? _settings.Current.HyperVAutomation.SwitchName,
            GpuMode = _vmCreateGpu.IsChecked == true ? FloatDesk.Core.Models.HyperVGpuMode.GpuPartition : FloatDesk.Core.Models.HyperVGpuMode.VirtualDisplay
        };
        if (draft.Validate() is { } problem) throw new InvalidOperationException(problem);
        var saved = await _settings.UpdateAsync(current => current with { HyperVAutomation = draft }, CancellationToken.None);
        if (!saved.Success) throw new InvalidOperationException("安装选项保存失败，尚未开始准备环境。");
    }
}
