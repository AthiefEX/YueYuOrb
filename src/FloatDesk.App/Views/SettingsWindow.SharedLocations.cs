using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Core.Models;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private readonly Func<Guid, CancellationToken, Task>? _refreshSharedDrives;
    private bool _sharingBusy;
    private TextBlock _desktopSharingStatus = null!;

    private void RefreshSharedLocationRows(EnvironmentProfile profile)
    {
        _desktopHostSharing.IsChecked = profile.HostSharingEnabled;
        _desktopHostSharedPaths.Children.Clear();
        foreach (var path in profile.HostSharedPaths)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            var enabled = !profile.DisabledHostSharedPaths.Contains(path, StringComparer.OrdinalIgnoreCase);
            var toggle = new CheckBox { IsChecked = enabled, ToolTip = "开启／关闭此共享位置", VerticalAlignment = VerticalAlignment.Center };
            toggle.SetResourceReference(StyleProperty, "ToggleSwitchStyle");
            AutomationProperties.SetName(toggle, "共享：" + path);
            toggle.Click += async (_, _) => await ChangeSharedLocationsAsync(current => current with
            {
                HostSharingEnabled = current.HostSharingEnabled || toggle.IsChecked == true,
                DisabledHostSharedPaths = toggle.IsChecked == true
                    ? current.DisabledHostSharedPaths.Where(item => !string.Equals(item, path, StringComparison.OrdinalIgnoreCase)).ToArray()
                    : current.DisabledHostSharedPaths.Append(path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            });
            var remove = Button("删除", async () => await ChangeSharedLocationsAsync(current => current with
            {
                HostSharedPaths = current.HostSharedPaths.Where(item => !string.Equals(item, path, StringComparison.OrdinalIgnoreCase)).ToArray(),
                DisabledHostSharedPaths = current.DisabledHostSharedPaths.Where(item => !string.Equals(item, path, StringComparison.OrdinalIgnoreCase)).ToArray()
            }));
            DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove);
            DockPanel.SetDock(toggle, Dock.Right); row.Children.Add(toggle);
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, ToolTip = path };
            var shortName = Path.GetFileName(path.TrimEnd('\\'));
            label.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(shortName) ? path + " 磁盘" : shortName, TextTrimming = TextTrimming.CharacterEllipsis });
            label.Children.Add(new TextBlock { Text = path, Opacity = 0.65, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(label);
            _desktopHostSharedPaths.Children.Add(row);
        }
        if (profile.HostSharedPaths.Count == 0) _desktopHostSharedPaths.Children.Add(Description("尚未添加共享位置。"));
    }

    private async Task ChangeSharedLocationsAsync(Func<EnvironmentProfile, EnvironmentProfile> update)
    {
        if (_sharingBusy) return;
        var profile = _viewModel.DesktopSessionEnvironments.FirstOrDefault(item => item.Id == _selectedDesktopEnvironmentId);
        if (profile is null) return;
        var savedProfile = _settings.Current.DesktopSessions.Environments.FirstOrDefault(item => item.Id == profile.Id);
        if (savedProfile is null || savedProfile.Backend != DesktopSessionBackendKind.HyperV ||
            profile.Backend != savedProfile.Backend || profile.BackendProfileId != savedProfile.BackendProfileId)
        {
            _desktopSharingStatus.Text = "请先保存并应用此虚拟机环境，再设置共享。";
            RefreshSharedLocationRows(profile); return;
        }
        var proposed = update(profile);
        // Validate only active locations: an unplugged disk can always be disabled or removed.
        if (proposed.HostSharedPaths.Count > 16 || DesktopSessionSharing.ActivePaths(proposed).Any(path =>
            path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || !Path.IsPathFullyQualified(path) || !Directory.Exists(path)))
        {
            _desktopSharingStatus.Text = "最多添加 16 个本机位置；启用前请确认磁盘／文件夹可访问。";
            RefreshSharedLocationRows(profile); return;
        }
        _sharingBusy = true;
        _desktopSharingPanel.IsEnabled = false;
        _desktopEnvironmentColumns.IsEnabled = false;
        _desktopEnvironmentList.IsEnabled = false; _desktopEnvironmentFilter.IsEnabled = false;
        var persisted = false;
        try
        {
            var result = await _settings.UpdateAsync(current => current with
                { DesktopSessions = DesktopSessionSharing.UpdatePreferences(current.DesktopSessions, proposed) }, CancellationToken.None);
            if (!result.Success) throw new InvalidOperationException("共享设置未能保存，请重试。");
            persisted = true;
            _viewModel.UpdateDesktopSessionEnvironment(profile.Id, current => DesktopSessionSharing.CopyPreferences(current, proposed));
            _desktopEnvironmentList.ItemsSource = _desktopEnvironmentList.Items.Cast<EnvironmentProfile>()
                .Select(item => item.Id == profile.Id ? _viewModel.DesktopSessionEnvironments.First(env => env.Id == profile.Id) : item).ToArray();
            _desktopEnvironmentList.SelectedItem = _viewModel.DesktopSessionEnvironments.First(item => item.Id == profile.Id);
            RefreshSharedLocationRows(proposed);
            _desktopSharingStatus.Text = "已保存，正在更新已打开的桌面连接…";
            if (_refreshSharedDrives is not null) await _refreshSharedDrives(profile.Id, CancellationToken.None);
            if (Guid.TryParse(savedProfile.BackendProfileId, out var vmId))
            {
                var paths = DesktopSessionSharing.ActivePaths(proposed);
                if (_standaloneHyperVConsole is not null) await _standaloneHyperVConsole.RefreshSharingAsync(vmId, paths, CancellationToken.None);
                if (_nativeHyperVConsole is not null) await _nativeHyperVConsole.RefreshSharingAsync(vmId, paths, CancellationToken.None);
            }
            _desktopSharingStatus.Text = "共享设置已保存并应用；未打开的桌面将在下次连接时使用。";
        }
        catch (Exception error)
        {
            await _diagnosticLogger.WriteExceptionAsync("sharing.update.failed", error, "RefreshSharedDrives");
            _desktopSharingStatus.Text = persisted ? "已保存，但桌面重连未完成。请重新打开视图以应用共享。" : "共享设置未保存，请重试。";
            if (!persisted) RefreshSharedLocationRows(profile);
        }
        finally
        {
            _sharingBusy = false; _desktopSharingPanel.IsEnabled = true;
            _desktopEnvironmentColumns.IsEnabled = true;
            _desktopEnvironmentList.IsEnabled = true; _desktopEnvironmentFilter.IsEnabled = true;
        }
    }
}
