using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatDesk.Core.Assistant;
using FloatDesk.Infrastructure.Assistant;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private sealed record AssistantApiRole(Guid Id, string Title, AssistantCapability? Capability = null, bool Search = false);
    private static readonly AssistantApiRole[] AssistantApiRoles =
    [
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4081"), "全局 API"),
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4082"), "联网搜索", Search: true),
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4083"), "生图", AssistantCapability.Image),
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4084"), "知识库检索", AssistantCapability.Knowledge),
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4085"), "记忆检索", AssistantCapability.Memory),
        new(new("0cb325f2-a4f2-4117-bd76-f6cbcead4086"), "语音", AssistantCapability.Voice)
    ];
    private readonly List<Action> _clearAssistantApiEditors = [];

    private void InitializeAssistantApiSettings(Panel panel)
    {
        panel.Children.Add(CreateAssistantApiEditor(AssistantApiRoles[0]));
        foreach (var role in AssistantApiRoles.Skip(1))
        {
            var current = ReadAssistantApiRole(_settings.Current.Assistant, role);
            var configuration = Description(current.Endpoint.Length == 0 ? "继承全局 API" : current.Model);
            configuration.Margin = new Thickness(10, 0, 0, 0);
            configuration.VerticalAlignment = VerticalAlignment.Center;
            var header = new DockPanel { LastChildFill = true };
            var customize = new TextBlock { Text = "自定义", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(customize, Dock.Right);
            header.Children.Add(customize);
            var title = new TextBlock { Text = role.Title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(title, Dock.Left);
            header.Children.Add(title);
            header.Children.Add(configuration);
            var editor = CreateAssistantApiEditor(role, model => configuration.Text = model ?? "继承全局 API");
            if (role.Search)
            {
                var searchOptions = new StackPanel();
                AssistantToggle(searchOptions, "启用联网搜索", "AssistantSearchEnabled");
                searchOptions.Children.Add(editor);
                editor = searchOptions;
            }
            var expander = new Expander
            {
                Header = header,
                Content = editor,
                Style = (Style)FindResource("SettingsDisclosureStyle")
            };
            AutomationProperties.SetName(expander, role.Title + "专用 API");
            expander.Expanded += (_, _) => customize.Text = "收起";
            expander.Collapsed += (_, _) => customize.Text = "自定义";
            panel.Children.Add(expander);
        }
    }

    private static bool IsGlobal(AssistantApiRole role) => role.Capability is null && !role.Search;

    private static (AssistantApiProfile? Profile, string Endpoint, string Model, string Purpose) ReadAssistantApiRole(AssistantSettings settings, AssistantApiRole role)
    {
        var binding = settings.CapabilityModels.FirstOrDefault(item => item.Capability == role.Capability);
        var profileId = role.Search ? settings.SearchProfileId : IsGlobal(role) ? settings.ActiveProfileId : binding?.ProfileId;
        var profile = settings.Profiles.FirstOrDefault(item => item.Id == profileId);
        if (profile is not null)
        {
            var model = role.Search ? settings.SearchModelId : IsGlobal(role) ? settings.ChatModelId : binding?.Model;
            return (profile, profile.Endpoint, string.IsNullOrWhiteSpace(model) ? profile.Model : model, AssistantConnections.CredentialPurpose(profile));
        }
        if (IsGlobal(role)) return (null, settings.Endpoint, settings.Model, "chat");
        if (role.Capability == AssistantCapability.Voice && settings.Voice.Endpoint.Length > 0)
            return (null, settings.Voice.Endpoint, settings.Voice.Model, "asr");
        return (null, "", "", "");
    }

    private StackPanel CreateAssistantApiEditor(AssistantApiRole role, Action<string?>? onConfigured = null)
    {
        var current = ReadAssistantApiRole(_settings.Current.Assistant, role);
        var area = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        if (IsGlobal(role)) area.Children.Add(SectionTitle(role.Title));
        var endpoint = ProfileInput(area, "API 地址");
        const double connectionFieldWidth = 360;
        endpoint.Width = connectionFieldWidth;
        endpoint.HorizontalAlignment = HorizontalAlignment.Left;
        endpoint.Text = current.Endpoint;
        area.Children.Add(Description("API 密钥"));
        var keyRow = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 8) };
        keyRow.ColumnDefinitions.Add(new() { Width = new GridLength(connectionFieldWidth) });
        keyRow.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var password = new PasswordBox { MaxLength = 8192 };
        password.SetResourceReference(StyleProperty, "SettingsPasswordBoxStyle");
        AutomationProperties.SetName(password, role.Title + "密钥");
        keyRow.Children.Add(password);
        var keyDisplay = new TextBox { MaxLength = 8192, Visibility = Visibility.Collapsed, IsReadOnly = true, IsUndoEnabled = false };
        keyDisplay.SetResourceReference(StyleProperty, "SettingsTextBoxStyle");
        AutomationProperties.SetName(keyDisplay, role.Title + "密钥");
        keyRow.Children.Add(keyDisplay);
        var eye = new Button { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        eye.SetResourceReference(StyleProperty, "IconButtonStyle");
        Grid.SetColumn(eye, 1);
        keyRow.Children.Add(eye);
        area.Children.Add(keyRow);
        area.Children.Add(Description("模型"));
        var models = new ComboBox { IsEditable = true, IsTextSearchEnabled = true, Text = current.Model,
            Width = connectionFieldWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 8) };
        models.SetResourceReference(StyleProperty, "SettingsComboBoxStyle");
        if (current.Model.Length > 0) models.ItemsSource = new[] { current.Model };
        area.Children.Add(models);
        var status = Description(current.Endpoint.Length == 0 && !IsGlobal(role) ? "使用全局 API" : "尚未检测");
        int revision = 0;
        const string untested = "配置有改动，等待检测";
        var revealed = false;
        var renderingKey = false;
        var presentationVersion = 0;
        password.PasswordChanged += (_, _) => { revision++; models.ItemsSource = null; status.Text = untested; };

        async Task<string?> ReadKey(string address, CancellationToken token)
        {
            if (password.Password.Length > 0) return password.Password;
            var saved = ReadAssistantApiRole(_settings.Current.Assistant, role);
            return _assistantCredentials is not null && saved.Purpose.Length != 0 && string.Equals(saved.Endpoint.TrimEnd('/'), address.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                ? await _assistantCredentials.GetAsync(saved.Purpose, saved.Endpoint, token) : null;
        }

        async Task RefreshKeyPresentationAsync()
        {
            var ticket = ++presentationVersion;
            var key = await ReadKey(endpoint.Text.Trim(), CancellationToken.None);
            if (ticket != presentationVersion || !IsLoaded || password.IsKeyboardFocusWithin && !revealed) return;
            renderingKey = true;
            try
            {
                keyDisplay.IsReadOnly = !revealed;
                keyDisplay.Text = revealed ? key ?? "" : MaskAssistantKey(key);
                var showDisplay = revealed || !string.IsNullOrEmpty(key);
                keyDisplay.Visibility = showDisplay ? Visibility.Visible : Visibility.Collapsed;
                password.Visibility = showDisplay ? Visibility.Collapsed : Visibility.Visible;
                eye.Content = revealed ? "\uE7B3" : "\uE890";
                var label = revealed ? "遮蔽完整密钥" : "显示完整密钥";
                eye.ToolTip = label;
                AutomationProperties.SetName(eye, label);
            }
            finally { renderingKey = false; }
        }

        eye.Content = "\uE890";
        eye.ToolTip = "显示完整密钥";
        AutomationProperties.SetName(eye, "显示完整密钥");
        eye.Click += async (_, _) =>
        {
            revealed = !revealed;
            if (!revealed) keyDisplay.Clear();
            await AssistantActionAsync(RefreshKeyPresentationAsync);
        };
        keyDisplay.GotKeyboardFocus += (_, _) =>
        {
            if (revealed || renderingKey) return;
            ++presentationVersion;
            keyDisplay.Visibility = Visibility.Collapsed;
            password.Visibility = Visibility.Visible;
            password.Focus();
        };
        keyDisplay.TextChanged += (_, _) =>
        {
            if (revealed && !renderingKey) password.Password = keyDisplay.Text;
        };
        password.LostKeyboardFocus += async (_, _) => await AssistantActionAsync(RefreshKeyPresentationAsync);
        endpoint.TextChanged += async (_, _) =>
        {
            revealed = false;
            keyDisplay.Clear();
            password.Clear();
            revision++;
            models.ItemsSource = null;
            status.Text = untested;
            await AssistantActionAsync(RefreshKeyPresentationAsync);
        };
        Loaded += async (_, _) => await AssistantActionAsync(RefreshKeyPresentationAsync);
        _clearAssistantApiEditors.Add(() =>
        {
            ++presentationVersion;
            revealed = false;
            password.Clear();
            keyDisplay.Clear();
        });

        var detect = Button("检测并读取模型", async (_, _) =>
        {
            var address = endpoint.Text.Trim();
            var initialRevision = revision;
            var priorModel = models.Text;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(23));
            using var http = AssistantApiClient.CreateHttpClient();
            status.Text = "正在检测 API…";
            try
            {
                var key = await ReadKey(address, deadline.Token);
                var catalog = await new AssistantModelCatalog(http).ListAsync(address, key, _viewModel.AssistantAllowPrivateEndpoint, deadline.Token);
                if (revision != initialRevision || !IsLoaded) return;
                models.ItemsSource = catalog;
                models.Text = catalog.Count == 0 || catalog.Contains(priorModel, StringComparer.Ordinal) ? priorModel : catalog[0];
                status.Text = catalog.Count > 0 ? $"API 已连接，读取到 {catalog.Count} 个模型。服务能力以实际请求为准。" : "API 已连接，服务未列出模型，可手动填写。";
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException or System.Net.Http.HttpRequestException or OperationCanceledException)
            {
                if (revision == initialRevision) status.Text = error is OperationCanceledException ? "检测超时" : error is InvalidOperationException or ArgumentException ? error.Message : "无法读取模型，请检查地址、密钥和网络。";
            }
        });
        var save = Button("保存", async (_, _) => await AssistantActionAsync(async () =>
        {
            var address = endpoint.Text.Trim();
            var model = models.Text.Trim();
            var key = await ReadKey(address, CancellationToken.None);
            await SaveAssistantApiRoleAsync(role, address, model, key);
            revealed = false;
            password.Clear();
            keyDisplay.Clear();
            await RefreshKeyPresentationAsync();
            status.Text = "已保存";
            onConfigured?.Invoke(model);
        }), "PrimaryActionButtonStyle");
        var actions = new WrapPanel();
        actions.Children.Add(detect);
        actions.Children.Add(save);
        if (!IsGlobal(role)) actions.Children.Add(Button("移除专用配置", async (_, _) => await AssistantActionAsync(async () =>
        {
            var removed = ReadAssistantApiRole(_settings.Current.Assistant, role);
            var result = await _settings.UpdateAsync(value => value with { Assistant = BindAssistantApiRole(value.Assistant, role, null) }, CancellationToken.None);
            if (!result.Success) throw new InvalidOperationException("未能移除专用配置。");
            if (_assistantCredentials is not null && (removed.Profile?.Id == role.Id || removed.Purpose == "asr"))
                await _assistantCredentials.DeleteAsync(removed.Purpose, removed.Endpoint, CancellationToken.None);
            var old = ReadAssistantApiRole(_settings.Current.Assistant, role);
            endpoint.Text = old.Endpoint;
            password.Clear();
            revealed = false;
            keyDisplay.Clear();
            await RefreshKeyPresentationAsync();
            models.Text = old.Model;
            status.Text = "继承全局 API";
            onConfigured?.Invoke(null);
        }), "DangerActionButtonStyle"));
        area.Children.Add(actions);
        area.Children.Add(status);
        return area;
    }

    private static string MaskAssistantKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        var visible = key.Length <= 4 ? 0 : Math.Min(5, key.Length - 4);
        return key[..visible] + "••••••";
    }

    private async Task SaveAssistantApiRoleAsync(AssistantApiRole role, string address, string model, string? key)
    {
        if (_assistantCredentials is null) throw new InvalidOperationException("凭据服务未初始化。");
        if (!AssistantEndpointPolicy.IsValid(address) || string.IsNullOrWhiteSpace(model) || model.Length > 200 || model.Any(char.IsControl))
            throw new InvalidOperationException("请先填写有效 API 地址并选择模型。");
        if (string.IsNullOrWhiteSpace(key) && !AssistantEndpointPolicy.IsLocal(new Uri(address))) throw new InvalidOperationException("请填写此 API 的密钥。");
        var profile = new AssistantApiProfile(role.Id, role.Title, address, model, true);
        var purpose = AssistantConnections.CredentialPurpose(profile);
        var previous = await _assistantCredentials.GetAsync(purpose, address, CancellationToken.None);
        if (key is not null) await _assistantCredentials.SaveAsync(purpose, address, key, CancellationToken.None);
        try
        {
            var result = await _settings.UpdateAsync(value => value with { Assistant = BindAssistantApiRole(value.Assistant, role, profile) }, CancellationToken.None);
            if (!result.Success) throw new InvalidOperationException("API 配置未保存。");
        }
        catch
        {
            if (key is not null)
            {
                if (previous is null) await _assistantCredentials.DeleteAsync(purpose, address, CancellationToken.None);
                else await _assistantCredentials.SaveAsync(purpose, address, previous, CancellationToken.None);
            }
            throw;
        }
        if (IsGlobal(role)) { _viewModel.AssistantEndpoint = address; _viewModel.AssistantModel = model; }
    }

    private static AssistantSettings BindAssistantApiRole(AssistantSettings settings, AssistantApiRole role, AssistantApiProfile? profile)
    {
        var profiles = settings.Profiles.Where(item => item.Id != role.Id);
        settings = settings with { Profiles = (profile is null ? profiles : profiles.Append(profile)).ToArray() };
        if (IsGlobal(role) && profile is not null)
            return settings with { ActiveProfileId = profile.Id, Endpoint = profile.Endpoint, Model = profile.Model, ChatModelId = profile.Model, ChatModelEnabled = true };
        if (role.Search)
            return settings with { SearchProfileId = profile?.Id, SearchModelId = profile?.Model ?? "" };
        if (role.Capability is not { } capability) return settings;
        var bindings = settings.CapabilityModels.Where(item => item.Capability != capability);
        return settings with
        {
            CapabilityModels = (profile is null ? bindings : bindings.Append(new(capability, profile.Id, profile.Model))).ToArray(),
            Voice = capability == AssistantCapability.Voice ? settings.Voice with { Endpoint = "" } : settings.Voice
        };
    }
}
