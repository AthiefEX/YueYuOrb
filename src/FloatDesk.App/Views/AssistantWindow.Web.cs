using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FloatDesk.Core.Assistant;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace FloatDesk.App.Views;

public sealed partial class AssistantWindow
{
    private const string WorkspaceHost = "assistant.yueyu.invalid";
    private readonly CancellationTokenSource _workspaceLifetime = new();
    private WebView2CompositionControl? _workspaceBrowser;
    private CoreWebView2Environment? _workspaceEnvironment;
    private HttpClient? _workspaceHttp;
    private IAssistantCredentialStore? _workspaceCredentials;
    private Guid _workspaceRequest;
    private CancellationTokenSource? _workspaceTurn;
    private Panel? _workspacePane;
    private bool? _workspaceSaveHistory;
    private readonly Dictionary<Guid, (byte[] Bytes, string Type)> _temporaryGeneratedImages = [];
    private (Guid Id, string Path)? _workspaceImport;
    private string? _workspacePendingDataAction;
    private bool _workspaceReady;
    private Guid? _workspaceClearToken;
    private Guid? _workspaceVisibleSession;

    internal void EnableWebWorkspace(Action settings, HttpClient http, IAssistantCredentialStore credentials)
    {
        var assets = Path.Combine(AppContext.BaseDirectory, "AssistantWeb");
        _workspaceHttp = http;
        _workspaceCredentials = credentials;
        _runtime.GenerateImage = (prompt, token) => Dispatcher.InvokeAsync(() => GenerateWorkspaceImageAsync(prompt, token), System.Windows.Threading.DispatcherPriority.Normal, token).Task.Unwrap();
        var pane = new DockPanel();
        _workspacePane = pane;
        _surface.Children.Clear();
        _runtime.ReferencesChanged += OnWorkspaceReferences;
        _runtime.StatusChanged += OnWorkspaceStatus;
        InitializeWorkspaceFileDrop(pane);
        var browser = new WebView2CompositionControl { AllowExternalDrop = false };
        browser.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        _workspaceBrowser = browser;
        pane.Children.Add(browser);
        Grid.SetColumnSpan(pane, 2);
        Panel.SetZIndex(pane, 2);
        _surface.Children.Add(pane);
        Loaded += async (_, _) =>
        {
            try
            {
                if (!File.Exists(Path.Combine(assets, "index.html"))) throw new IOException("AssistantWeb missing");
                var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(_paths.Root, "assistant", "webview"));
                if (_disposed || browser != _workspaceBrowser) return;
                _workspaceEnvironment = environment;
                var options = environment.CreateCoreWebView2ControllerOptions();
                _workspaceSaveHistory = _settings.Current.Assistant.SaveHistory;
                options.IsInPrivateModeEnabled = !_workspaceSaveHistory.Value;
                await browser.EnsureCoreWebView2Async(environment, options);
                if (_disposed || browser != _workspaceBrowser) return;
                var core = browser.CoreWebView2;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping(WorkspaceHost, assets, CoreWebView2HostResourceAccessKind.Deny);
                core.NavigationStarting += (_, args) =>
                {
                    args.Cancel = !WorkspaceUri(args.Uri, out var uri) || uri.AbsolutePath != "/index.html";
                    if (args.Cancel && args.IsUserInitiated) OpenWorkspaceLink(args.Uri);
                };
                core.NewWindowRequested += (_, args) =>
                {
                    args.Handled = true;
                    if (args.IsUserInitiated) OpenWorkspaceLink(args.Uri);
                };
                core.PermissionRequested += (sender, args) =>
                    args.State = args.PermissionKind == CoreWebView2PermissionKind.Microphone &&
                        WorkspaceUri(args.Uri, out _) && args.IsUserInitiated
                        ? CoreWebView2PermissionState.Default : CoreWebView2PermissionState.Deny;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested += WorkspaceResourceRequested;
                core.WebMessageReceived += (_, args) => _ = HandleWorkspaceMessageAsync(args, settings);
                core.ProcessFailed += (_, _) => ShowWorkspaceUnavailable("助手网页未能加载，请重新打开助手或检查 WebView2。", settings);
                core.Navigate($"https://{WorkspaceHost}/index.html");
            }
            catch (Exception error) when (error is InvalidOperationException or IOException or System.Runtime.InteropServices.COMException or WebView2RuntimeNotFoundException)
            {
                if (!_disposed) ShowWorkspaceUnavailable("助手网页无法启动。请检查 WebView2 和发布包中的 AssistantWeb 文件。", settings);
            }
        };
    }

    private void UpdateWorkspaceVisibility()
    {
        if (_workspaceSaveHistory is { } saved && saved != _settings.Current.Assistant.SaveHistory)
        {
            _runtime.Cancel();
            _workspaceBrowser?.Dispose();
            _workspaceBrowser = null;
            _workspaceSaveHistory = null;
            ShowWorkspaceUnavailable("聊天保存方式已更改，请关闭并重新打开助手后继续。");
        }
        else
        {
            var assistant = _settings.Current.Assistant;
            var nativeFiles = false;
            var connectionReady = false;
            try
            {
                var selected = AssistantConnections.Chat(assistant);
                nativeFiles = AssistantApiClient.IsDeepSeekEndpoint(selected.Endpoint);
                connectionReady = AssistantEndpointPolicy.IsValid(selected.Endpoint) && selected.Model.Length > 0;
            }
            catch (InvalidOperationException) { }
            var general = _settings.Current.General;
            var dark = ThemeService.IsDarkActive(general.Theme);
            var theme = dark ? "dark" : "light";
            var highContrast = SystemParameters.HighContrast;
            var endfield = general.UiStyle == UiVisualStyle.Endfield && !highContrast;
            var background = TryFindResource("AssistantWindowBackgroundBrush") as Brush;
            var useImage = !highContrast && ThemeService.HasActiveWindowBackground(background);
            var fallback = dark ? Color.FromRgb(7, 24, 45) : Color.FromRgb(245, 249, 255);
            var baseColor = highContrast ? SystemColors.WindowColor : ThemeService.WindowBackgroundBaseColor(background, fallback);
            PostWorkspace(new { kind = "preferences", title = assistant.WindowTitle, sendMode = assistant.SendMode, shortcut = assistant.SendShortcut,
                theme, uiStyle = endfield ? "endfield" : "cloudmoon", palette = GetWorkspacePalette(endfield, baseColor), locale = assistant.Web.Locale, voice = assistant.Web.Voice, region = assistant.Web.Region, useImage,
                province = assistant.Web.Province, city = assistant.Web.City, assistant.Voice.AutoSend, nativeFiles, connectionReady,
                enabled = assistant.Enabled, voiceEnabled = assistant.Enabled && assistant.Voice.Enabled });
        }
    }

    private object GetWorkspacePalette(bool endfield, Color baseColor)
    {
        var app = System.Windows.Application.Current;
        static string Css(Color color) => string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}");
        string Get(string key, Color contrast) => Css(SystemParameters.HighContrast ? contrast :
            (app?.TryFindResource(key) as SolidColorBrush)?.Color ?? contrast);
        var primary = SystemParameters.HighContrast ? SystemColors.HighlightColor :
            Color.FromRgb(0x2B, 0x89, 0xF2);
        var primaryFill = endfield ? Get("EndfieldPrimaryButtonBrush", SystemColors.HighlightColor) : Css(primary);
        return new
        {
            surface = Css(baseColor),
            sidebar = Get(endfield ? "SurfaceRaisedBrush" : "SurfaceMutedBrush", SystemColors.WindowColor),
            raised = Get(endfield ? "SettingsCardBrush" : "SurfaceRaisedBrush", SystemColors.WindowColor),
            input = Get("SettingsFieldRestBrush", SystemColors.WindowColor),
            ink = Get("SettingsInkBrush", SystemColors.WindowTextColor),
            muted = Get("SettingsMutedBrush", SystemColors.WindowTextColor),
            subtle = Get("SettingsSubtleBrush", SystemColors.WindowTextColor),
            line = Get("SettingsLineBrush", SystemColors.WindowTextColor),
            accent = Get("SettingsAccentBrush", SystemColors.HighlightColor),
            accentText = Get("SettingsAccentDarkBrush", SystemColors.WindowTextColor),
            soft = Get("SettingsAccentSoftBrush", SystemColors.HighlightColor),
            hover = Get("SettingsHoverBrush", SystemColors.HighlightColor),
            pressed = Get("SettingsTonalButtonPressedBrush", SystemColors.HighlightColor),
            tonal = Get("SettingsTonalButtonBrush", SystemColors.ControlColor),
            tonalHover = Get("SettingsTonalButtonHoverBrush", SystemColors.HighlightColor),
            danger = Get("SettingsDangerBrush", SystemColors.WindowTextColor),
            dangerSoft = Get("SettingsDangerSoftBrush", SystemColors.ControlColor),
            dangerHover = Get("SettingsDangerHoverBrush", SystemColors.HighlightColor),
            focus = Get(endfield ? "EndfieldAccentBarBrush" : "SettingsAccentBrush", SystemColors.HighlightColor),
            capsule = endfield ? Get("EndfieldPrimaryButtonBrush", SystemColors.ControlColor) : null,
            capsuleInk = endfield ? Get("EndfieldPrimaryButtonInkBrush", SystemColors.ControlTextColor) : null,
            pillBg = endfield ? Get("EndfieldPillBgBrush", SystemColors.HighlightColor) : null,
            pillInk = endfield ? Get("EndfieldPillInkBrush", SystemColors.HighlightTextColor) : null,
            pillOffBg = endfield ? Get("EndfieldPillOffBgBrush", SystemColors.ControlColor) : null,
            active = Get("SettingsAccentSoftBrush", SystemColors.ControlColor),
            protocol = endfield ? Get("EndfieldProtocolBrush", SystemColors.HighlightColor) : null,
            primaryHover = endfield ? Get("EndfieldPrimaryButtonHoverBrush", SystemColors.HighlightColor) : null,
            primaryHoverInk = endfield ? Get("EndfieldPrimaryButtonHoverInkBrush", SystemColors.HighlightTextColor) : null,
            primaryStart = endfield || SystemParameters.HighContrast ? primaryFill : Css(Color.FromRgb(0x4B, 0xA3, 0xFF)),
            primary = primaryFill,
            primaryEnd = endfield || SystemParameters.HighContrast ? primaryFill : Css(Color.FromRgb(0x1B, 0x75, 0xE0)),
            primaryInk = endfield ? Get("EndfieldPrimaryButtonInkBrush", SystemColors.HighlightTextColor) :
                Css(SystemParameters.HighContrast ? SystemColors.HighlightTextColor : Colors.White)
        };
    }

    private void ShowWorkspaceUnavailable(string reason, Action? settings = null)
    {
        if (_workspacePane is not { } pane || _disposed) return;
        pane.Children.Clear();
        var notice = new StackPanel { Margin = new Thickness(20) };
        notice.Children.Add(new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap });
        if (settings is not null) notice.Children.Add(ActionButton("打开助手设置", (_, _) => settings()));
        pane.Children.Add(notice);
    }

    private static bool WorkspaceUri(string source, out Uri uri)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var value) && value.Scheme == Uri.UriSchemeHttps
            && value.Host == WorkspaceHost && value.IsDefaultPort && value.UserInfo.Length == 0)
        { uri = value; return true; }
        uri = null!;
        return false;
    }

    private static void OpenWorkspaceLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo.Length != 0 || uri.Host == WorkspaceHost) return;
        try
        {
            using var browser = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private async void WorkspaceResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        var environment = _workspaceEnvironment;
        if (_disposed || environment is null) return;
        if (!WorkspaceUri(args.Request.Uri, out var uri))
        {
            if (args.Request.Uri.StartsWith("blob:", StringComparison.Ordinal) || args.Request.Uri.StartsWith("data:", StringComparison.Ordinal)) return;
            args.Response = WorkspaceError(environment, 403, "该页面资源不在允许范围内。");
            return;
        }
        var path = uri.AbsolutePath;
        if (path == "/workspace-attachment")
        {
            await HandleLocalAttachmentAsync(environment, args, uri);
            return;
        }
        if (path.StartsWith("/history-import/", StringComparison.Ordinal))
        {
            if (args.Request.Method == "GET" && _workspaceImport is { } entry && path == $"/history-import/{entry.Id:N}")
            {
                _workspaceImport = null;
                try { args.Response = environment.CreateWebResourceResponse(File.OpenRead(entry.Path), 200, "OK", "Content-Type: application/zip"); }
                catch (IOException) { args.Response = WorkspaceError(environment, 404, "无法读取选定的历史压缩包。"); }
            }
            else args.Response = WorkspaceError(environment, 404, "导入链接已失效。");
            return;
        }
        if (path.StartsWith("/generated/", StringComparison.Ordinal))
        {
            if (!Guid.TryParseExact(path[11..], "N", out var imageId)) return;
            if (_temporaryGeneratedImages.TryGetValue(imageId, out var image))
                args.Response = environment.CreateWebResourceResponse(new MemoryStream(image.Bytes, writable: false), 200, "OK", $"Content-Type: {image.Type}");
            else
            {
                var folder = Path.Combine(_paths.Root, "assistant", "generated");
                var png = Path.Combine(folder, imageId.ToString("N") + ".png");
                var jpg = Path.Combine(folder, imageId.ToString("N") + ".jpg");
                if (_workspaceSaveHistory == true && File.Exists(png))
                    args.Response = environment.CreateWebResourceResponse(File.OpenRead(png), 200, "OK", "Content-Type: image/png");
                else if (_workspaceSaveHistory == true && File.Exists(jpg))
                    args.Response = environment.CreateWebResourceResponse(File.OpenRead(jpg), 200, "OK", "Content-Type: image/jpeg");
                else args.Response = WorkspaceError(environment, 404, "图片已删除或不在此对话配置中。");
            }
            return;
        }
        var method = args.Request.Method;
        var file = path.StartsWith("/anthropic/v1/files/", StringComparison.Ordinal) && path.Length <= 190 &&
            path[20..].All(character => char.IsAsciiLetterOrDigit(character) || character is '/' or '_' or '-');
        var isApi = (path, method) is ("/models", "GET") or
            ("/anthropic/v1/files" or "/v1/tools/asr" or "/v1/tools/tts", "POST") ||
            file && method == "DELETE";
        if (!isApi) return;
        using var deferral = args.GetDeferral();
        try
        {
            var current = _settings.Current.Assistant;
            if (_workspacePane?.IsVisible != true || !current.Enabled || uri.Query.Length != 0 ||
                _workspaceHttp is null || _workspaceCredentials is null)
                throw new InvalidOperationException("助手界面或记录功能已关闭。");
            var voice = path is "/v1/tools/asr" or "/v1/tools/tts";
            var legacyVoice = voice && !current.CapabilityModels.Any(item => item.Capability == AssistantCapability.Voice) && AssistantEndpointPolicy.IsValid(current.Voice.Endpoint);
            var selected = legacyVoice ? current with { Endpoint = current.Voice.Endpoint, Model = current.Voice.Model } :
                voice ? AssistantConnections.ForCapability(current, AssistantCapability.Voice) : AssistantConnections.Chat(current);
            if (voice && !current.Voice.Enabled) throw new InvalidOperationException("语音功能尚未启用。");
            var provider = new Uri(selected.Endpoint);
            var dedicated = provider.Scheme == Uri.UriSchemeHttps && provider.Host == "api.deepseek.com" && provider.IsDefaultPort;
            if (path != "/models" && !voice && !dedicated)
                throw new InvalidOperationException("当前连接未提供 chat-demo 的 DeepSeek 附件、深度思考或原生语音协议。");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_workspaceLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(selected.TimeoutSeconds));
            var token = timeout.Token;
            var upstream = path == "/models" ? AssistantEndpointPolicy.Resolve(selected.Endpoint, "models") :
                voice && !dedicated ? AssistantEndpointPolicy.Resolve(selected.Endpoint,
                    path.EndsWith("/tts", StringComparison.Ordinal) ? "audio/speech" : "audio/transcriptions") : new Uri(provider, path);
            var secret = legacyVoice ? await _workspaceCredentials.GetAsync("asr", selected.Endpoint, token) :
                await AssistantProfileCredentials.ChatKeyAsync(selected, _workspaceCredentials, token);
            using var request = new HttpRequestMessage(new HttpMethod(method), upstream);
            request.Options.Set(AssistantApiClient.AllowPrivateKey, selected.AllowPrivateEndpoint);
            if (!string.IsNullOrWhiteSpace(secret)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            if (path.StartsWith("/anthropic/", StringComparison.Ordinal)) request.Headers.Add("anthropic-beta", "files-api-2025-04-14");
            if (method == "POST" && args.Request.Content is { } input)
            {
                var limit = path == "/anthropic/v1/files" ? 65 * 1024 * 1024 : 32 * 1024 * 1024;
                var payload = await ReadWorkspacePayloadAsync(input, limit, token);
                var media = args.Request.Headers.GetHeader("Content-Type");
                if (!MediaTypeHeaderValue.TryParse(media, out var parsedType))
                    throw new InvalidOperationException("请求内容类型无效。");
                if (voice && !dedicated && path.EndsWith("/tts", StringComparison.Ordinal))
                {
                    using var json = JsonDocument.Parse(payload);
                    var inputText = json.RootElement.GetProperty("text").GetString() ?? "";
                    await AssistantPrivacy.CheckStoredSecretsAsync(inputText, current, _workspaceCredentials, token);
                    payload = JsonSerializer.SerializeToUtf8Bytes(new
                    { model = selected.Model, input = inputText, voice = "alloy", response_format = "pcm" });
                }
                if (voice && !dedicated && path.EndsWith("/asr", StringComparison.Ordinal))
                {
                    var boundary = parsedType.Parameters.FirstOrDefault(parameter => parameter.Name == "boundary")?.Value?.Trim('"');
                    if (parsedType.MediaType != "multipart/form-data" || boundary is not { Length: > 0 and <= 80 } ||
                        boundary.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
                        throw new InvalidDataException("录音上传格式无效。");
                    var part = Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"model\"\r\n\r\n{selected.Model}\r\n");
                    var combined = new byte[part.Length + payload.Length];
                    part.CopyTo(combined, 0);
                    payload.CopyTo(combined, part.Length);
                    payload = combined;
                }
                if (parsedType.MediaType == "application/json")
                    await AssistantPrivacy.CheckStoredSecretsAsync(Encoding.UTF8.GetString(payload), current, _workspaceCredentials, token);
                if (!AssistantTextDialog.Confirm(this, "确认本次外发",
                    $"接收方：{provider.Host}\n操作：{(path == "/v1/tools/tts" ? "语音合成" : voice ? "语音转写" : path.EndsWith("/files", StringComparison.Ordinal) ? "上传附件" : "发送 DeepSeek 对话上下文")}\n数据大小：{payload.Length:N0} 字节", token))
                    throw new InvalidOperationException("已取消本次外发。");
                request.Content = new ByteArrayContent(payload);
                request.Content.Headers.ContentType = parsedType;
            }
            using var result = await _workspaceHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (_disposed) return;
            if (!result.IsSuccessStatusCode)
            {
                args.Response = WorkspaceError(environment, (int)result.StatusCode, $"模型服务返回 HTTP {(int)result.StatusCode}。");
                return;
            }
            await using var content = await result.Content.ReadAsStreamAsync(token);
            var response = await ReadWorkspacePayloadAsync(content, 32 * 1024 * 1024, token);
            if (!string.IsNullOrEmpty(secret) && path != "/v1/tools/tts" &&
                Encoding.UTF8.GetString(response).Contains(secret, StringComparison.Ordinal))
                throw new InvalidOperationException("响应包含凭据，已阻止呈现。");
            var headers = $"Content-Type: {result.Content.Headers.ContentType?.ToString() ?? "application/octet-stream"}";
            if (!_disposed) args.Response = environment.CreateWebResourceResponse(new MemoryStream(response, writable: false), (int)result.StatusCode, "OK", headers);
        }
        catch (Exception error) when (error is InvalidOperationException or HttpRequestException or OperationCanceledException or IOException or InvalidDataException or System.Runtime.InteropServices.COMException or JsonException or ArgumentException)
        {
            if (!_disposed) args.Response = WorkspaceError(environment, 502, error is InvalidDataException || error is InvalidOperationException and not ObjectDisposedException ? error.Message : "模型请求失败、已停止或超时。");
        }
    }

    private static CoreWebView2WebResourceResponse WorkspaceError(CoreWebView2Environment environment, int status, string message)
        => environment.CreateWebResourceResponse(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { error = new { message } })), status, "Request error", "Content-Type: application/json; charset=utf-8");

    private static async Task<byte[]> ReadWorkspacePayloadAsync(Stream source, int limit, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int count;
        while ((count = await source.ReadAsync(chunk, token)) != 0)
        {
            if (buffer.Length + count > limit) throw new InvalidDataException("模型请求或响应超出大小上限。");
            buffer.Write(chunk, 0, count);
        }
        return buffer.ToArray();
    }

    private async Task<string> GenerateWorkspaceImageAsync(string prompt, CancellationToken cancellationToken)
    {
        var current = _settings.Current.Assistant;
        if (!current.Enabled || _workspaceHttp is null || _workspaceCredentials is null) throw new InvalidOperationException("图像服务未就绪。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_workspaceLifetime.Token, cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(current.TimeoutSeconds));
        var token = timeout.Token;
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 4000) throw new InvalidOperationException("图片描述必须为 1 至 4000 个字符。");
        var selected = AssistantConnections.ForCapability(current, AssistantCapability.Image);
        var endpoint = AssistantEndpointPolicy.Resolve(selected.Endpoint, "images/generations");
        await AssistantPrivacy.CheckStoredSecretsAsync(prompt, current, _workspaceCredentials, token);
        var global = AssistantConnections.Chat(current);
        if (!string.Equals(new Uri(global.Endpoint).Authority, endpoint.Authority, StringComparison.OrdinalIgnoreCase) &&
            !AssistantTextDialog.Confirm(this, "确认发送到生图服务", $"接收方：{endpoint.Host}\n模型：{selected.Model}\n\n{prompt}", token))
            throw new InvalidOperationException("用户取消了发送到生图服务。");
        var credential = await AssistantProfileCredentials.ChatKeyAsync(selected, _workspaceCredentials, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Options.Set(AssistantApiClient.AllowPrivateKey, selected.AllowPrivateEndpoint);
        if (!string.IsNullOrWhiteSpace(credential)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new { model = selected.Model, prompt, n = 1, response_format = "b64_json" }));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await _workspaceHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"生图接口返回 HTTP {(int)response.StatusCode}。请确认服务支持 images/generations。");
        using var source = await response.Content.ReadAsStreamAsync(token);
        using var result = JsonDocument.Parse(await ReadWorkspacePayloadAsync(source, 24 * 1024 * 1024, token));
        if (!result.RootElement.TryGetProperty("data", out var images) || images.ValueKind != JsonValueKind.Array || images.GetArrayLength() == 0 ||
            !images[0].TryGetProperty("b64_json", out var encoded) || encoded.GetString() is not { } data)
            throw new InvalidOperationException("生图服务未返回可保存的内嵌图片。");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(data); }
        catch (FormatException) { throw new InvalidOperationException("生图服务返回了无效图片编码。"); }
        bool png = bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        bool jpeg = bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 });
        if (!png && !jpeg) throw new InvalidOperationException("生图服务未返回 PNG 或 JPEG 图片。");
        var id = Guid.NewGuid();
        if (current.SaveHistory)
        {
            var folder = Path.Combine(_paths.Root, "assistant", "generated");
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(Path.Combine(folder, id.ToString("N") + (png ? ".png" : ".jpg")), bytes, token);
        }
        else
        {
            if (_temporaryGeneratedImages.Count >= 4) _temporaryGeneratedImages.Remove(_temporaryGeneratedImages.Keys.First());
            _temporaryGeneratedImages.Add(id, (bytes, png ? "image/png" : "image/jpeg"));
        }
        var address = $"https://{WorkspaceHost}/generated/{id:N}";
        SendWorkspaceReply(_workspaceRequest, "text", $"\n\n![生成的图片]({address})\n\n");
        return "图片生成成功，界面已显示图片。";
    }

    private async Task HandleWorkspaceMessageAsync(CoreWebView2WebMessageReceivedEventArgs args, Action settings)
    {
        if (_disposed || _workspacePane?.IsVisible != true || !WorkspaceUri(args.Source, out _)) return;
        Guid request = Guid.Empty;
        CancellationTokenSource? turn = null;
        try
        {
            using var data = JsonDocument.Parse(args.WebMessageAsJson);
            var message = data.RootElement;
            var action = message.GetProperty("action").GetString();
            var token = _workspaceLifetime.Token;
            if (action == "settings") { settings(); return; }
            if (action == "active-session")
            {
                var displayed = message.GetProperty("sessionId");
                _workspaceVisibleSession = displayed.ValueKind == JsonValueKind.String ? displayed.GetGuid() : null;
                StopSpeechRequested?.Invoke();
                return;
            }
            if (action == "options")
            {
                var assets = await _store.ListAssetsAsync(token);
                PostWorkspace(new { kind = "options", skills = assets.Where(item => item.Kind == "skill").Select(item => new { id = item.Id, name = item.Name }) });
                return;
            }
            if (action == "ready")
            {
                _workspaceReady = true;
                UpdateWorkspaceVisibility();
                if (_workspacePendingDataAction is { } pendingAction)
                {
                    _workspacePendingDataAction = null;
                    RunWorkspaceDataAction(pendingAction);
                }
                return;
            }
            if (action == "migrate")
            {
                if (_workspaceSaveHistory == true) await MigrateWorkspaceHistoryAsync(token);
                return;
            }
            if (action == "history-cleared")
            {
                if (_workspaceClearToken is not { } clear || message.GetProperty("confirmation").GetGuid() != clear) return;
                _workspaceClearToken = null;
                if (_workspaceSaveHistory == true)
                {
                    while ((await _store.ListSessionsAsync(token)).Count > 0)
                    {
                        var sessions = await _store.ListSessionsAsync(token);
                        foreach (var session in sessions) await _runtime.DeleteSessionAsync(session.Id, token);
                    }
                }
                return;
            }
            if (action == "cancel")
            {
                if (_workspaceRequest == message.GetProperty("id").GetGuid()) _workspaceTurn?.Cancel();
                return;
            }
            if (action is not ("chat" or "delete")) return;
            if (action == "chat") request = message.GetProperty("id").GetGuid();
            var sessionId = message.GetProperty("sessionId").GetGuid();
            if (sessionId == Guid.Empty || action == "chat" && request == Guid.Empty)
                throw new InvalidOperationException("会话或请求标识无效。");
            if (action == "delete") { await _runtime.DeleteSessionAsync(sessionId, token); return; }
            if (_workspaceRequest != Guid.Empty) throw new InvalidOperationException("上一请求仍在进行，请等待或停止。");
            turn = CancellationTokenSource.CreateLinkedTokenSource(token);
            _workspaceTurn = turn;
            _workspaceRequest = request;
            token = turn.Token;
            StopSpeechRequested?.Invoke();
            _session = await _runtime.EnsureWorkspaceSessionAsync(sessionId, token);
            var history = ParseWorkspaceHistory(message.GetProperty("messages"), sessionId);
            string? continuation = null;
            if (history[^1].Role == "assistant")
            {
                var existingText = history[^1].Content;
                continuation = existingText[Math.Max(0, existingText.Length - Math.Min(8000, _settings.Current.Assistant.MaxContextCharacters / 4))..];
                history = history[..^1];
            }
            if (history.Length == 0 || history[^1].Role != "user") throw new InvalidOperationException("本轮提问不能为空。");
            var search = message.GetProperty("search").GetBoolean();
            var configured = AssistantConnections.Chat(_settings.Current.Assistant);
            var thinking = message.TryGetProperty("thinking", out var thought) && thought.GetBoolean();
            var hasFiles = history.Any(item => item.ProviderFiles.Count > 0);
            var hasLink = history[^1].Content.Contains("https://", StringComparison.OrdinalIgnoreCase) || history[^1].Content.Contains("http://", StringComparison.OrdinalIgnoreCase);
            var deepSeek = AssistantApiClient.IsDeepSeekEndpoint(configured.Endpoint);
            if (hasFiles)
                history = ResolveWorkspaceAttachments(history, deepSeek);
            var features = new AssistantTurnFeatures(deepSeek && (hasFiles || thinking || hasLink), thinking, hasLink);
            var skillIds = message.TryGetProperty("skills", out var skills) ? skills.EnumerateArray().Take(16).Select(value => value.GetGuid()).ToArray() : [];
            _runtime.SetTarget(Guid.Empty);
            var replyId = Guid.Empty;
            var offset = 0;
            var replyText = "";
            void Begin(AssistantMessage item)
            {
                if (item.SessionId == sessionId && item.Role == "assistant") { replyId = item.Id; offset = 0; replyText = ""; }
            }
            void Chunk(Guid id, string cumulative)
            {
                if (id != replyId || cumulative.Length <= offset) return;
                var portion = cumulative[offset..]; offset = cumulative.Length; replyText = cumulative;
                _ = Dispatcher.BeginInvoke(() => SendWorkspaceReply(request, "text", portion));
            }
            void Think(Guid id, string text)
            {
                if (id == replyId) _ = Dispatcher.BeginInvoke(() => SendWorkspaceReply(request, "thinking", text));
            }
            _runtime.MessageAdded += Begin;
            _runtime.TextChanged += Chunk;
            _runtime.ThinkingChanged += Think;
            try
            {
                await _runtime.SendAsync(sessionId, history[^1].Content, token, skillIds, history[..^1], search, continuation, features, history[^1].ProviderFiles);
                if (!_disposed && _workspaceVisibleSession == sessionId && replyText.Length > 0 && _settings.Current.Assistant.Voice.ReadReplies)
                    ReplyCompleted?.Invoke(replyText);
                await Dispatcher.InvokeAsync(() => SendWorkspaceReply(request, "done", ""), System.Windows.Threading.DispatcherPriority.Background);
            }
            finally
            {
                _runtime.MessageAdded -= Begin;
                _runtime.TextChanged -= Chunk;
                _runtime.ThinkingChanged -= Think;
            }
        }
        catch (OperationCanceledException)
        {
            await SendWorkspaceErrorAsync(request, "请求已取消，或等待模型响应超时。");
        }
        catch (AssistantAttachmentExpiredException error)
        {
            await Dispatcher.InvokeAsync(() => PostWorkspace(new { id = request, kind = "error", code = "attachment-expired", text = error.Message }),
                System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or FormatException or KeyNotFoundException or JsonException or IOException or InvalidDataException or HttpRequestException or Microsoft.Data.Sqlite.SqliteException)
        {
            var detail = error is InvalidDataException || error is InvalidOperationException and not ObjectDisposedException
                ? error.Message : "请求未完成。请检查连接、模型与会话配置。";
            if (request != Guid.Empty) await SendWorkspaceErrorAsync(request, detail);
            else _status.Text = detail;
        }
        finally
        {
            if (turn is not null)
            {
                _workspaceTurn = null;
                _workspaceRequest = Guid.Empty;
                turn.Dispose();
            }
        }
    }

    private Task SendWorkspaceErrorAsync(Guid request, string detail) =>
        Dispatcher.InvokeAsync(() => SendWorkspaceReply(request, "error", detail),
            System.Windows.Threading.DispatcherPriority.Background).Task;

    private static AssistantMessage[] ParseWorkspaceHistory(JsonElement messages, Guid session)
    {
        if (messages.GetArrayLength() is 0 or > 250) throw new InvalidOperationException("会话上下文超出范围。");
        var result = new List<AssistantMessage>();
        foreach (var item in messages.EnumerateArray())
        {
            var role = item.GetProperty("role").GetString();
            if (role is not ("assistant" or "user")) continue;
            var value = item.GetProperty("content");
            var files = role == "user" && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray()
                .Where(block => block.GetProperty("type").GetString() is "image" or "document")
                .Select(block => new AssistantProviderFile(block.GetProperty("type").GetString()!, block.GetProperty("source").GetProperty("file_id").GetString() ?? ""))
                .Where(file => file.Id.Length is > 0 and <= 180 && file.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')).Take(12).ToArray() : [];
            var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" :
                string.Join("\n", value.EnumerateArray()
                    .Where(block => block.GetProperty("type").GetString() == "text")
                    .Select(block => block.GetProperty("text").GetString()));
            if (text.Length != 0 || files.Length != 0)
                result.Add(new(Guid.NewGuid(), session, role, text.Length > 0 ? text : "请根据所附文件回答。", DateTimeOffset.UtcNow) { ProviderFiles = files });
        }
        if (result.Count == 0 || result.Sum(item => (long)item.Content.Length) > 240000)
            throw new InvalidOperationException("消息为空、不是可发送的文本，或上下文过长。");
        return result.ToArray();
    }

    private void SendWorkspaceReply(Guid id, string kind, string text)
    {
        if (id != Guid.Empty) PostWorkspace(new { id, kind, text });
    }

    private void PostWorkspace<T>(T message)
    {
        if (_disposed || _workspaceBrowser?.CoreWebView2 is not { } core) return;
        try { core.PostWebMessageAsJson(JsonSerializer.Serialize(message)); }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _workspaceReady = false;
        }
    }

    internal void RunWorkspaceDataAction(string action)
    {
        if (!_workspaceReady) { _workspacePendingDataAction = action; return; }
        if (action == "import")
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "聊天历史压缩包 (*.zip)|*.zip" };
            if (picker.ShowDialog(this) != true) return;
            if (!AssistantTextDialog.Confirm(this, "导入聊天历史", "导入会替换新版聊天列表及其附件，请先导出需要保留的记录。")) return;
            _workspaceImport = (Guid.NewGuid(), picker.FileName);
        }
        else if (action == "clear")
        {
            if (!AssistantTextDialog.Confirm(this, "删除全部聊天", "清除当前聊天记录。保存过的对话同时从本机历史检索中移除。")) return;
            _workspaceClearToken = Guid.NewGuid();
        }
        PostWorkspace(new { kind = "history-action", action, confirmation = _workspaceClearToken,
            url = _workspaceImport is { } entry ? $"https://{WorkspaceHost}/history-import/{entry.Id:N}" : null });
    }

    private async Task MigrateWorkspaceHistoryAsync(CancellationToken token)
    {
        foreach (var session in await _store.ListSessionsAsync(token))
        {
            var records = await _store.ReadMessagesAsync(session.Id, token);
            var messages = records.Where(item => item.Role == "user" || item.Role == "assistant" && item.Content.Length > 0)
                .Select(item => new { id = item.Id, role = item.Role, content = item.Content, createdAt = item.CreatedAt.ToUnixTimeMilliseconds() }).ToArray();
            if (messages.Length != 0)
                PostWorkspace(new { kind = "history-migrate", session = new { id = session.Id, title = session.Title,
                    createdAt = session.CreatedAt.ToUnixTimeMilliseconds(), updatedAt = messages[^1].createdAt, messages } });
        }
        PostWorkspace(new { kind = "history-migrated" });
    }

    private void OnWorkspaceReferences(Guid session, IReadOnlyList<AssistantRecall> hits) => Dispatch(() =>
    {
        if (_workspaceRequest != Guid.Empty && hits.Count > 0)
            SendWorkspaceReply(_workspaceRequest, "text", "\n\n引用资料：" + string.Join("、", hits.Select(hit => hit.Title)) + "\n\n");
    });
    private void OnWorkspaceStatus(string status) => Dispatch(() => PostWorkspace(new { kind = "status", status }));

    private void ReleaseWebWorkspace()
    {
        _runtime.ReferencesChanged -= OnWorkspaceReferences;
        _runtime.StatusChanged -= OnWorkspaceStatus;
        _runtime.GenerateImage = null;
        _temporaryGeneratedImages.Clear();
        _stagedAttachments.Clear();
        _workspaceLifetime.Cancel();
        _workspaceLifetime.Dispose();
        _workspaceBrowser?.Dispose();
        _workspaceBrowser = null;
        _workspaceEnvironment = null;
    }
}
