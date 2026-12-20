using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using FloatDesk.App.Assistant;
using FloatDesk.Core.Assistant;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;

namespace FloatDesk.App.Views;

public sealed partial class AssistantWindow : Window, IDisposable
{
    private readonly ISettingsCoordinator _settings;
    private readonly IAssistantStore _store;
    private readonly AssistantRuntime _runtime;
    private readonly AppDataPaths _paths;
    private readonly ComboBox _sessions = new() { Width = 180, DisplayMemberPath = "Title", Margin = new Thickness(0, 0, 6, 0) };
    private readonly ComboBox _targets = new() { Width = 205, DisplayMemberPath = "Name", Margin = new Thickness(0, 0, 6, 0) };
    private readonly StackPanel _messages = new();
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBox _input = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 66, MaxHeight = 180, MaxLength = 32000, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 6) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 5, 0, 0) };
    private readonly TextBlock _connection = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _connectionBadge = new();
    private readonly StackPanel _connectionStatus = new() { Orientation = Orientation.Horizontal, ClipToBounds = true };
    private readonly Border _connectionDot = new()
    {
        Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center
    };
    private static readonly FontFamily EndfieldConnectionFont = new("Consolas, Cascadia Mono");
    private Button _pinButton = null!;
    private readonly Dictionary<Guid, TextBox> _messageViews = [];
    private readonly Dictionary<Guid, (string Role, TextBlock Header)> _messageHeaders = [];
    private readonly Dictionary<Guid, WrapPanel> _messageSources = [];
    private readonly Dictionary<Guid, string> _pendingText = [];
    private Button _send = null!;
    private Button _record = null!;
    private readonly Slider _opacity = new() { Minimum = 20, Maximum = 100, Width = 100, Value = 100, ToolTip = "窗口不透明度", Margin = new Thickness(5, 0, 0, 0) };
    private readonly DispatcherTimer _render = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private AssistantSession? _session;
    private bool _applying;
    private bool _positionRestored;
    private bool _disposed;
    private int _loadVersion;
    private Grid _surface = null!;
    public event Action? VoiceRequested;
    public event Action? StopSpeechRequested;
    public event Action<string>? ReplyCompleted;
    public TextBox MessageInput => _input;
    public Slider WindowOpacitySlider => _opacity;
    public Guid? CurrentSessionId => _session?.Id;

    public AssistantWindow(AppDataPaths paths, ISettingsCoordinator settings, IAssistantStore store, AssistantRuntime runtime, Action openSettings)
        : this(paths, settings, store, runtime, openSettings, webOnly: false)
    {
    }

    internal AssistantWindow(AppDataPaths paths, ISettingsCoordinator settings, IAssistantStore store, AssistantRuntime runtime, Action openSettings, bool webOnly)
    {
        _paths = paths; _settings = settings; _store = store; _runtime = runtime;
        Title = "月语 AI助手"; Width = 720; Height = 780; MinWidth = 480; MinHeight = 420;
        SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        WindowChrome.SetWindowChrome(this, new() { CaptionHeight = GlassWindowFrame.CompactCaptionHeight, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = ToolWindowCornerRadius(), UseAeroCaptionButtons = false });
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/BrightnessControlResources.xaml", UriKind.Relative) });
        if (webOnly) { _surface = new Grid(); _send = new Button(); _record = new Button(); }
        else InitializeChatWorkspace(openSettings);
        BuildWindowFrame();
        if (!webOnly) { _runtime.MessageAdded += OnMessageAdded; _runtime.TextChanged += OnTextChanged; _runtime.StatusChanged += OnStatusChanged; }
        _runtime.ConfirmOutbound = (request, token) => Dispatcher.InvokeAsync(() => AssistantTextDialog.Confirm(this, "确认本次外发", $"目标：{new Uri(request.Settings.Endpoint).Host}\n模型：{request.Settings.Model}\n请核对本次外发的消息、附件与工具内容：\n\n" + AssistantApiClient.CreatePayloadPreview(request), token)).Task;
        _runtime.ConfirmTool = (preview, token) => Dispatcher.InvokeAsync(() => AssistantTextDialog.Confirm(this, preview.Category == "assets" ? "审核角色/Skill修改" : preview.AlwaysConfirm ? "审核并确认操作" : "允许本次会话操作此目标", preview.Title + "\n" + (preview.Category == "assets" ? "仅保存正文；不会执行脚本或自动授予权限。\n" : preview.Category == "tasks" ? "保存/启用持久任务后，助手关闭仍可按计划运行；启用Manual任务可能立即执行。\n" : "操作目标和内容见下方；关闭权限或切换对象将清除会话授权。\n") + preview.Description, token)).Task;
        if (!webOnly) Loaded += async (_, _) => await ReloadSessionsAsync();
        _sessions.SelectionChanged += async (_, _) => { if (!_applying && _sessions.SelectedItem is AssistantSession selected && selected.Id != _session?.Id) { StopSpeechRequested?.Invoke(); _runtime.Cancel(); _runtime.RevokePermissions(); _session = selected; await LoadCurrentMessagesAsync(); } };
        _targets.SelectionChanged += (_, _) => { if (!_applying && _targets.SelectedItem is EnvironmentProfile target) { StopSpeechRequested?.Invoke(); _runtime.SetTarget(target.Id); } };
        if (!webOnly) InitializeSendKeys();
        _opacity.ValueChanged += (_, e) => { if (_applying) return; Opacity = e.NewValue / 100; ScheduleSave(); };
        LocationChanged += (_, _) => ScheduleSave(); SizeChanged += (_, _) => ScheduleSave();
        if (!webOnly) { _render.Tick += (_, _) => FlushText(); _render.Start(); }
        _save.Tick += async (_, _) => { _save.Stop(); if (_disposed || WindowState != WindowState.Normal) return; var bounds = new BrowserWindowBounds(Left, Top, ActualWidth, ActualHeight); var opacity = Opacity; await UiActionAsync(async () => { var result = await _settings.UpdateAsync(current => current with { Assistant = current.Assistant with { Window = current.Assistant.Window with { Bounds = bounds, Opacity = opacity } } }, CancellationToken.None); if (!result.Success) _status.Text = "窗口设置未保存。"; }); };
        Closed += (_, _) => ReleaseWindowResources();
        ApplySettings(settings.Current);
        ThemeService.ThemeApplied += OnChromeThemeApplied;
    }

    private void BuildWindowFrame()
    {
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(GlassWindowFrame.CompactCaptionHeight) });
        layout.RowDefinitions.Add(new RowDefinition());
        var caption = new DockPanel();
        ApplyStyle(caption, "AssistantCaptionStyle");
        layout.Children.Add(caption);

        var actions = GlassWindowFrame.CaptionButtons(this);
        _pinButton = ChatIcon("\uE718", "切换窗口置顶", async (_, _) =>
        {
            var next = !Topmost;
            await UiActionAsync(async () =>
            {
                var saved = await _settings.UpdateAsync(current => current with
                {
                    Assistant = current.Assistant with { Window = current.Assistant.Window with { AlwaysOnTop = next } }
                }, CancellationToken.None);
                if (saved.Success)
                {
                    Topmost = next;
                    UpdatePinButton();
                }
                else _pinButton.ToolTip = "窗口置顶未保存";
            });
        });
        var opacity = ChatIcon("\uE790", "窗口透明度", (_, _) => { });
        opacity.Click += (_, _) => ShowOpacityPopup(opacity);
        actions.Children.Insert(0, _pinButton);
        actions.Children.Insert(1, opacity);
        actions.Children.Insert(2, GlassWindowFrame.CaptionDivider());
        DockPanel.SetDock(actions, Dock.Right);
        caption.Children.Add(actions);

        var title = new DockPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        ApplyStyle(title, "InactiveCaptionStyle");
        var logo = GlassWindowFrame.BrandLogo(26);
        logo.Margin = new Thickness(0, 0, 7, 0);
        DockPanel.SetDock(logo, Dock.Left);
        title.Children.Add(logo);
        GlassWindowFrame.AddEndfieldAccent(title);
        var name = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, MaxWidth = 150,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(Title)) { Source = this });
        DockPanel.SetDock(name, Dock.Left);
        title.Children.Add(name);

        _connectionStatus.Children.Add(_connectionDot);
        _connectionBadge.Child = _connection;
        ApplyStyle(_connectionBadge, "AssistantModelBadgeStyle");
        _connectionBadge.Padding = new Thickness(8, 3, 8, 3);
        _connectionBadge.Margin = new Thickness(8, 0, 0, 0);
        _connectionBadge.HorizontalAlignment = HorizontalAlignment.Left;
        title.Children.Add(_connectionBadge);
        caption.Children.Add(title);
        var highlight = new Border { IsHitTestVisible = false };
        ApplyStyle(highlight, "AssistantCaptionPrismStyle");
        layout.Children.Add(highlight);
        Grid.SetRow(_surface, 1);
        layout.Children.Add(_surface);
        var shell = new Border { Child = layout };
        ApplyStyle(shell, "ToolWindowShellStyle");
        shell.SetResourceReference(Border.BackgroundProperty, "AssistantWindowBackgroundBrush");
        Content = shell;
        GlassWindowFrame.Prepare(this);
    }

    private void UpdatePinButton()
    {
        var label = Topmost ? "取消窗口置顶" : "窗口置顶";
        _pinButton.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(_pinButton, label);
        _pinButton.Content = Glyph(Topmost ? "\uE77A" : "\uE718");
        if (Topmost && TryFindResource("IsEndfieldStyle") is true && !SystemParameters.HighContrast)
        {
            _pinButton.SetResourceReference(Control.TemplateProperty, "EndfieldActiveToolButtonTemplate");
            _pinButton.SetResourceReference(Control.ForegroundProperty, "SettingsInkBrush");
        }
        else
        {
            _pinButton.ClearValue(Control.TemplateProperty);
            _pinButton.ClearValue(Control.ForegroundProperty);
        }
    }

    private void UpdateModelBadge(AssistantSettings settings)
    {
        var ready = false;
        var status = "未配置模型";
        if (settings.Enabled)
        {
            try
            {
                var connection = AssistantConnections.Chat(settings);
                ready = AssistantEndpointPolicy.IsValid(connection.Endpoint) && !string.IsNullOrWhiteSpace(connection.Model);
                if (ready) status = connection.Model;
            }
            catch (InvalidOperationException) { }
        }
        else status = "助手已关闭";
        _connection.Text = status;
        _connectionBadge.ToolTip = ready ? "当前模型 · " + status : status;
        var endfield = TryFindResource("IsEndfieldStyle") is true && !SystemParameters.HighContrast;
        _connectionDot.SetResourceReference(Border.BackgroundProperty, ready ? "EndfieldProtocolBrush" : "SettingsMutedBrush");
        if (endfield && _connectionBadge.Child != _connectionStatus)
        {
            _connectionBadge.Child = null;
            _connectionStatus.Children.Add(_connection);
            _connectionBadge.Child = _connectionStatus;
            _connection.FontFamily = EndfieldConnectionFont;
        }
        else if (!endfield && _connectionBadge.Child == _connectionStatus)
        {
            _connectionStatus.Children.Remove(_connection);
            _connectionBadge.Child = _connection;
            _connection.ClearValue(TextBlock.FontFamilyProperty);
        }
        _connection.SetResourceReference(TextBlock.ForegroundProperty,
            ready ? (endfield ? "SettingsInkBrush" : "SettingsSuccessBrush") : settings.Enabled ? "SettingsWarningBrush" : "SettingsMutedBrush");
        _connectionBadge.SetResourceReference(Border.BackgroundProperty,
            ready ? (endfield ? "SettingsFieldBrush" : "SettingsSuccessSoftBrush") : settings.Enabled ? "SettingsWarningSoftBrush" : "SettingsTonalButtonBrush");
    }

    private static void ApplyStyle(FrameworkElement element, string name) => element.SetResourceReference(StyleProperty, name);
    private static Button ActionButton(string text, RoutedEventHandler action)
    { var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 6, 10, 6) }; ApplyStyle(button, "ToolbarButtonStyle"); button.Click += action; return button; }
    private static Button ChipButton(string text, RoutedEventHandler action)
    { var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 4) }; ApplyStyle(button, "ChipButtonStyle"); button.Click += action; return button; }

    private CornerRadius ToolWindowCornerRadius() =>
        TryFindResource("ToolWindowChromeCornerRadius") is CornerRadius radius ? radius : new CornerRadius(16);

    private void UpdateChromeRadius()
    {
        if (WindowChrome.GetWindowChrome(this) is { } chrome)
            chrome.CornerRadius = ToolWindowCornerRadius();
    }

    private void OnChromeThemeApplied(AppTheme _, bool __)
    {
        UpdateChromeRadius();
        UpdatePinButton();
        UpdateModelBadge(_settings.Current.Assistant);
    }

    public void ApplySettings(AppSettings settings)
    {
        if (_disposed) return; _applying = true;
        try
        {
            UpdateChromeRadius();

            var value = settings.Assistant.Window; Topmost = value.AlwaysOnTop; Opacity = value.Opacity; _opacity.Value = value.Opacity * 100;
            Title = settings.Assistant.WindowTitle;
            foreach (var (_, header) in _messageHeaders) header.Header.Text = RoleName(header.Role);
            if (!_positionRestored && value.Bounds is { } bounds)
            {
                Width = Math.Clamp(bounds.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth)); Height = Math.Clamp(bounds.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
                Left = Math.Clamp(bounds.Left, SystemParameters.VirtualScreenLeft, Math.Max(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width));
                Top = Math.Clamp(bounds.Top, SystemParameters.VirtualScreenTop, Math.Max(SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height)); WindowStartupLocation = WindowStartupLocation.Manual;
            }
            if(!_positionRestored&&value.Bounds is null)
            {
                Width=Math.Min(Width,Math.Max(MinWidth,SystemParameters.WorkArea.Width));
                Height=Math.Min(Height,Math.Max(MinHeight,SystemParameters.WorkArea.Height));
                WindowStartupLocation=WindowStartupLocation.CenterScreen;
            }
            _positionRestored = true; var selected = _runtime.TargetEnvironmentId; _targets.ItemsSource = GlobalTaskTarget.All(settings.DesktopSessions).ToArray();
            _targets.SelectedItem = ((IEnumerable<EnvironmentProfile>)_targets.ItemsSource).FirstOrDefault(item => item.Id == selected);
            UpdatePinButton();
            UpdateModelBadge(settings.Assistant);
            _send.IsEnabled = CanSend() && !_runtime.IsBusy;
            _record.IsEnabled = settings.Assistant.Enabled && settings.Assistant.Voice.Enabled;
            _input.ToolTip = "输入消息；" + SendKeyHint(settings.Assistant); UpdateTargetCaption();
            _emptyHint.Text = settings.Assistant.Enabled?"描述你的需求，" + SendKeyHint(settings.Assistant) + "；输入 @ 可引用 Skill":"助手当前关闭。点击左下角设置启用；未开启时不会连接模型或操作电脑。";
            if (!settings.Assistant.Enabled) { _runtime.Cancel(); StopSpeechRequested?.Invoke(); _status.Text = "助手已关闭；已保存的持久任务仍由自动任务功能管理。"; }
        }
        finally { _applying = false; UpdateWorkspaceVisibility(); }
    }

    private async Task ReloadSessionsAsync()
    {
        await UiActionAsync(async () =>
        {
            var sessions = (await _store.ListSessionsAsync(CancellationToken.None)).ToList();
            if (_session is not null && sessions.All(item => item.Id != _session.Id)) sessions.Insert(0, _session);
            if (_session is null) _session = sessions.FirstOrDefault() ?? await _runtime.CreateSessionAsync("对话 " + DateTime.Now.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture), CancellationToken.None);
            if (sessions.All(item => item.Id != _session.Id)) sessions.Insert(0, _session);
            _applying = true; _sessions.ItemsSource = sessions; _sessions.SelectedItem = _session; _applying = false; RebuildSessionSidebar(sessions); await LoadCurrentMessagesAsync();
        });
    }

    private async Task NewSessionAsync()
    { await UiActionAsync(async () => { StopSpeechRequested?.Invoke(); _runtime.Cancel(); _runtime.RevokePermissions(); _session = await _runtime.CreateSessionAsync("对话 " + DateTime.Now.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.CurrentCulture), CancellationToken.None); await ReloadSessionsAsync(); }); }
    private async Task DeleteSessionAsync()
    { if (_session is null || !AssistantTextDialog.Confirm(this, "删除此对话", "删除聊天记录和由这些消息派生的记忆。已保存的自动任务不受影响。")) return; StopSpeechRequested?.Invoke(); await UiActionAsync(async () => { await _runtime.DeleteSessionAsync(_session.Id, CancellationToken.None); _session = null; await ReloadSessionsAsync(); }); }
    private async Task LoadCurrentMessagesAsync()
    {
        if (_session is null) return; var version = ++_loadVersion; var id = _session.Id; _assistantReferenceBar.Children.Clear();
        await UiActionAsync(async () => { var messages = await _runtime.LoadMessagesAsync(id, CancellationToken.None); if (version != _loadVersion || _session?.Id != id) return; _messages.Children.Clear(); _messageViews.Clear(); _messageHeaders.Clear(); _messageSources.Clear(); _pendingText.Clear(); foreach (var message in messages) AddMessageView(message); UpdateEmptyState(); _scroll.ScrollToEnd(); await LoadAssistantProjectAsync(id); });
    }

    private async Task SendMessageAsync()
    {
        if (_runtime.IsBusy) return; var text = _input.Text; if (string.IsNullOrWhiteSpace(text)) return;
        await UiActionAsync(async () =>
        {
            if (_session is null) await NewSessionAsync(); if (_disposed || _session is null) return;
            if (_runtime.TargetEnvironmentId != Guid.Empty && _targets.SelectedItem is not EnvironmentProfile) throw new InvalidOperationException("操作目标已移除，请重新选择；不会自动切换到主桌面。");
            _input.Clear(); _send.IsEnabled = false;
            var sessionId = _session.Id;
            try { await _runtime.SendAsync(sessionId, text, CancellationToken.None, _mentionedSkills.ToArray()); if (_disposed) return; _mentionedSkills.Clear(); UpdateMentionHint(); if (_session?.Id != sessionId) return; FlushText(); var messages = await _runtime.LoadMessagesAsync(sessionId, CancellationToken.None); var reply = messages.LastOrDefault(item => item.Role == "assistant"); if (!_disposed && _session?.Id == sessionId && reply is not null && reply.ToolCalls.Count == 0) ReplyCompleted?.Invoke(reply.Content); }
            catch { if (_session?.Id == sessionId && _input.Text.Length == 0) _input.Text = text; throw; }
            finally { if (!_disposed) { _send.IsEnabled = CanSend(); if (_session?.Id == sessionId) await LoadAssistantProjectAsync(sessionId); } }
        });
    }

    private void OnMessageAdded(AssistantMessage message) => Dispatch(() => { if (message.SessionId == _session?.Id) { AddMessageView(message); _scroll.ScrollToEnd(); } });
    private void OnTextChanged(Guid id, string text) => Dispatch(() => _pendingText[id] = text);
    private void OnStatusChanged(string status) => Dispatch(() => { _status.Text = status; _send.IsEnabled = CanSend() && !_runtime.IsBusy; if (_runtime.IsBusy) _assistantChatProject.IsEnabled = false; });
    private bool CanSend()
    {
        if (!_settings.Current.Assistant.Enabled) return false;
        try { _ = AssistantConnections.Chat(_settings.Current.Assistant); return true; }
        catch (InvalidOperationException) { return false; }
    }
    private void FlushText()
    { foreach (var (id, text) in _pendingText) if (_messageViews.TryGetValue(id, out var view) && view.Text != text) { view.Text = text; UpdateSourceLinks(id, text); } _pendingText.Clear(); }
    private void AddMessageView(AssistantMessage message)
    {
        if (_messageViews.ContainsKey(message.Id)) return;
        var panel = new StackPanel(); var header = new TextBlock { Text = RoleName(message.Role), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(14, 10, 14, 0) }; header.SetResourceReference(TextBlock.ForegroundProperty, message.Role == "assistant" ? "SettingsAccentBrush" : "SettingsMutedBrush"); panel.Children.Add(header); _messageHeaders[message.Id] = (message.Role, header);
        var text = new TextBox { Text = message.Content, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(14, 7, 14, 12), FontSize = 14, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        text.SetResourceReference(ForegroundProperty, "SettingsInkBrush"); var menu = new ContextMenu();
        var copy = new MenuItem { Header = "复制" }; copy.Click += (_, _) => { var content = text.SelectedText.Length > 0 ? text.SelectedText : text.Text; if (content.Length > 0) { try { Clipboard.SetText(content); } catch (System.Runtime.InteropServices.COMException) { _status.Text = "剪贴板暂时不可用。"; } } }; menu.Items.Add(copy);
        var memory = new MenuItem { Header = "保存为记忆" }; memory.Click += (_, _) => _ = SaveMemoryAsync(message, text.SelectedText.Length > 0 ? text.SelectedText : text.Text); menu.Items.Add(memory); text.ContextMenu = menu;
        panel.Children.Add(text); var sources = new WrapPanel { Margin = new Thickness(14, 0, 14, 10) }; panel.Children.Add(sources); _messageSources[message.Id] = sources; UpdateSourceLinks(message.Id, message.Content);
        AddAssistantCitationButtons(panel, message);
        var border = new Border { Child = panel, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 4, 0, 4) }; border.SetResourceReference(Border.BackgroundProperty, "SettingsCardSubtleBrush"); _messages.Children.Add(border); _messageViews[message.Id] = text; UpdateEmptyState();
    }

    private async Task SaveMemoryAsync(AssistantMessage source, string text)
    {
        await UiActionAsync(async () =>
        {
            if (_store is not IAssistantKnowledgeStore library) return;
            var persisted = (await _store.ReadMessagesAsync(source.SessionId, CancellationToken.None)).Any(message => message.Id == source.Id);
            var memory = new AssistantMemory(Guid.NewGuid(), text[..Math.Min(text.Length, 4000)], persisted ? source.Id : null, 1, true, DateTimeOffset.UtcNow) { ProjectId = await _runtime.GetProjectAsync(source.SessionId, CancellationToken.None) };
            var edited = AssistantMemoryEditor.Edit(this, memory, await library.ListProjectsAsync(CancellationToken.None)); if (edited is null) return;
            await _runtime.CheckMemoryAsync(edited.Content + "\n" + edited.Key, CancellationToken.None); await _store.SaveMemoryAsync(edited, CancellationToken.None); _status.Text = "记忆已保存，可在助手设置中管理。";
        });
    }
    private string RoleName(string role) => role switch { "user" => _settings.Current.Assistant.UserDisplayName, "assistant" => _settings.Current.Assistant.DisplayName, "tool" => "工具回执", _ => role };
    private void UpdateSourceLinks(Guid id, string text)
    {
        if (!_messageSources.TryGetValue(id, out var panel)) return;
        panel.Children.Clear();
        foreach (var source in AssistantSearchService.FindSources(text).Take(8))
        {
            var button = ChipButton("↗ " + new Uri(source.Url).Host, (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(source.Url) { UseShellExecute = true }); }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { _status.Text = "无法打开来源链接。"; }
            });
            button.ToolTip = source.Url; panel.Children.Add(button);
        }
    }
    private async Task UiActionAsync(Func<Task> action)
    {
        if (_disposed) return;
        try { await action(); }
        catch (OperationCanceledException) { _status.Text = "已停止。"; }
        catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException or JsonException or Microsoft.Data.Sqlite.SqliteException or System.Net.Http.HttpRequestException)
        { _status.Text = error is InvalidOperationException or InvalidDataException ? error.Message : $"操作未完成（{error.GetType().Name}），请检查连接和设置。"; }
    }

    public void SetRecognizedText(string text, bool autoSend, Guid? expectedSession = null)
    { Dispatch(() => { if (expectedSession is not null && expectedSession != _session?.Id) return; _input.Text = text; if (autoSend && !_runtime.IsBusy) _ = SendMessageAsync(); }); }
    public void SetVoiceState(bool recording, string status) => Dispatch(() => { _record.Content = Glyph(recording ? "\uE71A" : "\uE720"); _record.ToolTip = recording ? "停止录音" : "语音"; _status.Text = status; });
    private void ScheduleSave() { if (_applying || !_positionRestored || !IsVisible || _disposed) return; _save.Stop(); _save.Start(); }
    private void Dispatch(Action action) { if (!_disposed && !Dispatcher.HasShutdownStarted) _ = Dispatcher.BeginInvoke(() => { if (!_disposed) action(); }); }
    public void Dispose()
    {
        if (!_disposed) Close();
        GC.SuppressFinalize(this);
    }

    private void ReleaseWindowResources()
    {
        if (_disposed) return; _disposed = true; _runtime.Cancel(); StopSpeechRequested?.Invoke(); _save.Stop(); _render.Stop();
        ThemeService.ThemeApplied -= OnChromeThemeApplied;
        ReleaseWebWorkspace();
        _runtime.MessageAdded -= OnMessageAdded; _runtime.TextChanged -= OnTextChanged; _runtime.StatusChanged -= OnStatusChanged;
        _runtime.ReferencesChanged -= OnAssistantReferencesChanged;
        _runtime.ConfirmOutbound = null; _runtime.ConfirmTool = null;
    }
}
