using System.Windows;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private bool _adminPreferenceBusy;

    private async void OnRunAsAdministratorClick(object sender, RoutedEventArgs args)
    {
        if (_adminPreferenceBusy) return;
        _adminPreferenceBusy = true;
        try
        {
            while (true)
            {
                var previous = _settings.Current.General.RunAsAdministrator;
                var desired = _viewModel.RunAsAdministrator;
                var result = await _settings.UpdateAsync(current => current with
                    { General = current.General with { RunAsAdministrator = desired } }, CancellationToken.None);
                if (!result.Success) _viewModel.RunAsAdministrator = previous;
                var text = result.Success ? "管理员启动选项已保存，下次启动生效；当前软件继续运行。" : "管理员启动选项保存失败，请重试。";
                SaveStatusText.Text = text; _repairStatus.Text = text;
                if (!result.Success || _viewModel.RunAsAdministrator == desired) break;
            }
        }
        catch (Exception error)
        {
            _viewModel.RunAsAdministrator = _settings.Current.General.RunAsAdministrator;
            SaveStatusText.Text = "管理员启动选项未能确认保存，请重试。";
            await _diagnosticLogger.WriteExceptionAsync("environment.admin-preference.failed", error, "SaveAdministratorPreference");
        }
        finally { _adminPreferenceBusy = false; }
    }
}
