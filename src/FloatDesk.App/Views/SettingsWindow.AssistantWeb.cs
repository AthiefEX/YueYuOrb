using System.Windows;
using System.Windows.Controls;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private void AddAssistantWebSettings(Panel experience, Panel voiceGroup, Action? openAssistant)
    {
        var pane = new StackPanel();
        pane.Children.Add(SectionTitle("聊天界面与数据"));
        var current = _settings.Current.Assistant.Web;
        ComboBox Pick(Panel group, string label, string[] display, int index)
        {
            group.Children.Add(Description(label));
            var input = new ComboBox { ItemsSource = display, SelectedIndex = index, Margin = new Thickness(0, 6, 0, 8) };
            input.SetResourceReference(StyleProperty, "SettingsComboBoxStyle");
            group.Children.Add(input);
            return input;
        }
        pane.Children.Add(Description("聊天窗口与侧栏跟随月语的全局主题。"));
        var locale = Pick(pane, "聊天界面语言", ["简体中文", "English"], current.Locale == "en-US" ? 1 : 0);
        var voice = Pick(voiceGroup, "DeepSeek 朗读音色", ["海星", "潮汐"], current.Voice == "tide" ? 1 : 0);
        voiceGroup.Children.Add(Button("保存朗读音色", async (_, _) => await AssistantActionAsync(async () =>
        {
            var selected = voice.SelectedIndex == 1 ? "tide" : "stella";
            var result = await _settings.UpdateAsync(settings => settings with
            {
                Assistant = settings.Assistant with { Web = settings.Assistant.Web with { Voice = selected } }
            }, CancellationToken.None);
            if (!result.Success) throw new InvalidOperationException("朗读音色未保存。");
            _assistantStatus.Text = "朗读音色已保存。";
        }), "PrimaryActionButtonStyle"));
        var region = ProfileInput(pane, "位置国家或地区代码（如 CN，留空则不附加位置）");
        var province = ProfileInput(pane, "中国省份行政区代码（可选，如 110000）");
        var city = ProfileInput(pane, "中国城市行政区代码（可选）");
        region.Text = current.Region;
        province.Text = current.Province;
        city.Text = current.City;
        pane.Children.Add(Button("保存聊天界面选项", async (_, _) => await AssistantActionAsync(async () =>
        {
            var result = await _settings.UpdateAsync(settings => settings with
            {
                Assistant = settings.Assistant with
                {
                    Web = settings.Assistant.Web with
                    {
                        Locale = locale.SelectedIndex == 1 ? "en-US" : "zh-CN",
                        Region = region.Text.Trim().ToUpperInvariant(),
                        Province = province.Text.Trim(),
                        City = city.Text.Trim()
                    }
                }
            }, CancellationToken.None);
            if (!result.Success) throw new InvalidOperationException("聊天界面选项未保存，请核对位置代码。");
        }), "PrimaryActionButtonStyle"));
        void Send(string action)
        {
            var window = System.Windows.Application.Current.Windows.OfType<AssistantWindow>().FirstOrDefault(item => item.IsVisible);
            if (window is null)
            {
                openAssistant?.Invoke();
                window = System.Windows.Application.Current.Windows.OfType<AssistantWindow>().FirstOrDefault(item => item.IsVisible);
            }
            window?.RunWorkspaceDataAction(action);
        }
        pane.Children.Add(ButtonRow(
            Button("导入聊天", (_, _) => Send("import")),
            Button("导出聊天", (_, _) => Send("export")),
            Button("删除全部聊天", (_, _) => Send("clear"), "DangerActionButtonStyle")));
        experience.Children.Add(SettingsGroup(pane));
    }
}
