using System.Windows;
using System.Windows.Controls;
using FloatDesk.Core.Assistant;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private static readonly (AssistantCapability Role, string Label)[] CapabilityNames =
    [
        (AssistantCapability.Image, "生图"), (AssistantCapability.Knowledge, "知识库检索"),
        (AssistantCapability.Memory, "记忆检索"), (AssistantCapability.Voice, "语音")
    ];
    private readonly Dictionary<AssistantCapability, TextBlock> _capabilityLabels = [];

    private void AddCapabilityModelControls(Panel panel)
    {
        panel.Children.Add(Description("先在上方发现并选择模型，再将它设为对应能力的连接。移除专用配置后使用全局连接。"));
        panel.Children.Add(Button("联网搜索使用全局连接", async (_, _) => await AssistantActionAsync(async () =>
        {
            await CommitAssistantProfilesAsync(current => current with { SearchEnabled = true, SearchProfileId = null, SearchModelId = "" });
            _viewModel.AssistantSearchEnabled = true;
            RefreshAssistantProfiles();
        })));
        foreach (var (role, label) in CapabilityNames)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            var status = Description("");
            status.MinWidth = 180;
            row.Children.Add(status);
            _capabilityLabels.Add(role, status);
            row.Children.Add(Button("设为" + label + "模型", async (_, _) => await AssistantActionAsync(async () =>
            {
                if (_editingAssistantProfile is not { Enabled: true, ModelEnabled: true } profile ||
                    string.IsNullOrWhiteSpace(_assistantManualModel.Text))
                    throw new InvalidOperationException("请先选择一个已开启的连接与模型。");
                var binding = new AssistantCapabilityBinding(role, profile.Id, _assistantManualModel.Text.Trim());
                await CommitAssistantProfilesAsync(current => current with
                {
                    CapabilityModels = current.CapabilityModels.Where(item => item.Capability != role).Append(binding).ToArray()
                });
                RefreshCapabilityModels();
            })));
            row.Children.Add(Button("恢复全局", async (_, _) => await AssistantActionAsync(async () =>
            {
                await CommitAssistantProfilesAsync(current => current with
                {
                    CapabilityModels = current.CapabilityModels.Where(item => item.Capability != role).ToArray()
                });
                RefreshCapabilityModels();
            })));
            panel.Children.Add(row);
        }
        RefreshCapabilityModels();
    }

    private void RefreshCapabilityModels()
    {
        var assistant = _settings.Current.Assistant;
        foreach (var (role, label) in CapabilityNames)
        {
            if (!_capabilityLabels.TryGetValue(role, out var status)) continue;
            var binding = assistant.CapabilityModels.FirstOrDefault(item => item.Capability == role);
            status.Text = label + " · " + (binding?.Model ?? "全局连接");
        }
    }
}
