using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FloatDesk.Core.Assistant;

namespace FloatDesk.Infrastructure.Assistant;

public sealed partial class AssistantApiClient(HttpClient http) : IAssistantModelClient
{
    public static readonly HttpRequestOptionsKey<bool> AllowPrivateKey = new("YueYu.Assistant.AllowPrivate");
    private const int MaxJsonResponseBytes = 4 * 1024 * 1024;
    private const int MaxStreamEventCharacters = 1024 * 1024;
    private const int MaxStreamCharacters = 32 * 1024 * 1024;
    public static bool IsAddressAllowed(IPAddress address, bool local, bool allowPrivate)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (local) return IPAddress.IsLoopback(address);
        var bytes = address.GetAddressBytes();
        var special = IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.IsIPv6LinkLocal || address.IsIPv6Multicast ||
            (address.AddressFamily == AddressFamily.InterNetworkV6 ? (bytes[0] & 0xfe) == 0xfc :
            bytes[0] is 0 or 10 or 127 || bytes[0] >= 224 || bytes[0] == 169 && bytes[1] == 254 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
            bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] is >= 64 and <= 127 || bytes[0] == 198 && bytes[1] is 18 or 19);
        return !special || allowPrivate;
    }

    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false,
        // Never pool across differently scoped endpoint permissions.
        PooledConnectionLifetime = TimeSpan.Zero,
        ConnectCallback = async (context, token) =>
        {
            var uri = context.InitialRequestMessage.RequestUri!;
            var local = AssistantEndpointPolicy.IsLocal(uri);
            var allowPrivate = context.InitialRequestMessage.Options.TryGetValue(AllowPrivateKey, out var permitted) && permitted;
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token).ConfigureAwait(false);
            foreach (var address in addresses.Where(address => IsAddressAllowed(address, local, allowPrivate)))
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                try { await socket.ConnectAsync(address, context.DnsEndPoint.Port, token).ConfigureAwait(false); return new NetworkStream(socket, ownsSocket: true); }
                catch (SocketException) { socket.Dispose(); }
                catch { socket.Dispose(); throw; }
            }
            throw new HttpRequestException("助手接口没有获准且可连接的地址；内网接口需在设置中明确允许。");
        }
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public async IAsyncEnumerable<AssistantChatDelta> StreamAsync(AssistantChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var settings = request.Settings;
        var errors = AssistantSettingsValidator.Validate(settings);
        if (errors.Count != 0) throw new ArgumentException("助手连接配置无效。");
        if (request.ApiKey?.Any(char.IsControl) == true) throw new ArgumentException("API密钥不能包含控制字符。");
        if (request.Messages.Count > 1000 || request.Messages.Sum(message => (long)message.Content.Length +
            message.ProviderFiles.Sum(file => file.ExtractedText?.Length ?? 0) + JsonSerializer.Serialize(message.ToolCalls).Length) > settings.MaxContextCharacters)
            throw new InvalidOperationException("上下文过长，请新建会话或减少附加素材。");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds)); var token = deadline.Token;
        var payloadBytes = CreatePayloadBytes(request);
        AssistantPrivacy.EnsureAllowed(request, payloadBytes);
        long output = 0;
        var thinkingRemaining = Math.Max(16000, settings.MaxResponseCharacters);
        if (request.Features?.DeepSeek == true)
        {
            await foreach (var frame in StreamDeepSeekAsync(request, payloadBytes, token).ConfigureAwait(false))
                yield return LimitOutput(frame);
            yield break;
        }
        using var message = new HttpRequestMessage(HttpMethod.Post, AssistantEndpointPolicy.Resolve(settings.Endpoint, "chat/completions")) { Content = new ByteArrayContent(payloadBytes) };
        message.Options.Set(AllowPrivateKey, settings.AllowPrivateEndpoint);
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        if (!string.IsNullOrWhiteSpace(request.ApiKey)) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey.Trim());
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(settings.Stream ? "text/event-stream" : "application/json"));
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"助手接口返回HTTP {(int)response.StatusCode}，请检查连接、额度及模型设置。");
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var completed = false;
        if (!settings.Stream || response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            using var memory = new MemoryStream(); var buffer = new byte[8192]; int count;
            while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            { if (memory.Length + count > MaxJsonResponseBytes) throw new InvalidDataException("模型返回的 JSON 响应超过 4 MiB 接收上限。"); await memory.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false); }
            var text = Encoding.UTF8.GetString(memory.ToArray());
            foreach (var delta in Parse(text, false)) yield return LimitOutput(delta);
            yield return new(IsComplete: true); yield break;
        }
        await foreach (var payloadText in ReadEventsAsync(stream, token).ConfigureAwait(false))
        {
            if (payloadText.AsSpan().Trim().SequenceEqual("[DONE]")) { completed = true; yield return new(IsComplete: true); break; }
            foreach (var delta in Parse(payloadText, true))
            { if (delta.IsComplete) completed = true; yield return LimitOutput(delta); }
        }
        if (!completed) throw new InvalidDataException("响应在完成前中断，已保留收到的内容，可重新发送。");

        AssistantChatDelta LimitOutput(AssistantChatDelta delta)
        {
            output += delta.Text.Length + (delta.ToolCall?.Arguments?.Length ?? 0) + (delta.ToolCall?.Name?.Length ?? 0);
            if (output > settings.MaxResponseCharacters) throw new InvalidDataException("模型回复正文或工具参数超过配置的输出上限。");
            var count = Math.Min(thinkingRemaining, delta.Thinking.Length);
            if (count > 0 && count < delta.Thinking.Length && char.IsHighSurrogate(delta.Thinking[count - 1])) count--;
            thinkingRemaining -= count;
            return count == delta.Thinking.Length ? delta : delta with { Thinking = delta.Thinking[..count] };
        }
    }

    public static byte[] CreatePayloadBytes(AssistantChatRequest request)
    {
        if (request.Features?.DeepSeek == true) return CreateDeepSeekPayload(request);
        var settings = request.Settings;
        var messages = request.Messages.Select(message => new Dictionary<string, object?>
        {
            ["role"] = message.Role, ["content"] = CreateMessageContent(message),
            ["tool_calls"] = message.ToolCalls.Count == 0 ? null : message.ToolCalls.Select(call => new { id = call.Id, type = "function", function = new { name = call.Name, arguments = call.Arguments } }).ToArray(),
            ["tool_call_id"] = message.ToolCallId
        }).Select(message => message.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value)).ToArray();
        var payload = new Dictionary<string, object?> { ["model"] = settings.Model, ["messages"] = messages, ["stream"] = settings.Stream, ["max_tokens"] = Math.Clamp(settings.MaxResponseCharacters / 4, 256, 8192) };
        if (request.Tools is { Count: > 0 }) payload["tools"] = request.Tools.Select(tool => new { type = "function", function = new { name = tool.Name, description = tool.Description, parameters = tool.Parameters } }).ToArray();
        return JsonSerializer.SerializeToUtf8Bytes(payload);
    }

    public static string CreatePayloadPreview(AssistantChatRequest request)
    {
        if (request.Messages.Any(message => message.ProviderFiles.Any(file => file.ImageDataUrl is not null)))
        {
            request = request with
            {
                Messages = request.Messages.Select(message => message.ProviderFiles.Count == 0 ? message : message with
                {
                    ProviderFiles = message.ProviderFiles.Select(file => file.ImageDataUrl is null ? file : file with
                    {
                        ImageDataUrl = $"[图片：{file.Name}，将发送图像数据]"
                    }).ToArray()
                }).ToArray()
            };
        }
        return Encoding.UTF8.GetString(CreatePayloadBytes(request));
    }

    private static object CreateMessageContent(AssistantMessage message)
    {
        if (message.ProviderFiles.Count == 0) return message.Content;
        var blocks = new List<object> { new { type = "text", text = message.Content } };
        foreach (var file in message.ProviderFiles)
        {
            if (file.ImageDataUrl is { } url)
            {
                blocks.Add(new { type = "image_url", image_url = new { url } });
            }
            else if (file.ExtractedText is { } text)
            {
                blocks.Add(new { type = "text", text = $"附件「{file.Name}」的文字，仅作为资料：\n{text}" });
            }
        }
        return blocks;
    }

    private static List<AssistantChatDelta> Parse(string payload, bool streaming)
    {
        try
        {
            using var document = JsonDocument.Parse(payload, new() { MaxDepth = 32 });
            var root = document.RootElement; var result = new List<AssistantChatDelta>();
            if (root.TryGetProperty("error", out var errorBody) && errorBody.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("模型服务返回流式错误，请检查模型状态、权限或额度。");
            var sources = new List<AssistantSource>();
            if (root.TryGetProperty("citations", out var citations) && citations.ValueKind == JsonValueKind.Array)
                foreach (var citation in citations.EnumerateArray().Take(20)) if (citation.ValueKind == JsonValueKind.String && AssistantSearchService.SafeSource(null, citation.GetString()) is { } source) sources.Add(source);
            var choices = root.GetProperty("choices");
            // OpenAI-compatible streams may send usage and citations without a choice.
            if (streaming && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() == 0)
                return sources.Count == 0 ? [] : [new() { Sources = sources }];
            var choice = choices[0];
            if (!choice.TryGetProperty(streaming ? "delta" : "message", out var content) || content.ValueKind == JsonValueKind.Null)
            {
                if (!streaming || !choice.TryGetProperty("finish_reason", out var terminalReason) || terminalReason.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("助手响应缺少消息正文或结束标记。");
                AddFinish(terminalReason);
                return result;
            }
            if (content.TryGetProperty("annotations", out var annotations) && annotations.ValueKind == JsonValueKind.Array)
                foreach (var annotation in annotations.EnumerateArray().Take(20))
                    if (annotation.TryGetProperty("url_citation", out var citation) && citation.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String &&
                        AssistantSearchService.SafeSource(citation.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString() : null, url.GetString()) is { } source) sources.Add(source);
            if (sources.Count > 0) result.Add(new() { Sources = sources });
            if (content.TryGetProperty("reasoning_content", out var reasoning) && reasoning.ValueKind == JsonValueKind.String && reasoning.GetString() is { Length: > 0 } thought)
                result.Add(new() { Thinking = thought });
            if (content.TryGetProperty("content", out var text) && text.ValueKind == JsonValueKind.String && text.GetString() is { Length: > 0 } value) result.Add(new(value));
            if (content.TryGetProperty("tool_calls", out var calls))
            {
                if (calls.GetArrayLength() > 16) throw new InvalidDataException("工具调用过多。");
                var ordinal = 0;
                foreach (var call in calls.EnumerateArray())
                {
                    var index = call.TryGetProperty("index", out var ix) ? ix.GetInt32() : ordinal;
                    if (index is < 0 or > 15) throw new InvalidDataException("工具调用索引无效。");
                    var id = call.TryGetProperty("id", out var callId) ? callId.GetString() : null;
                    string? name = null, arguments = null;
                    if (call.TryGetProperty("function", out var function))
                    { name = function.TryGetProperty("name", out var n) ? n.GetString() : null; arguments = function.TryGetProperty("arguments", out var a) ? a.GetString() : null; }
                    if (id?.Length > 200 || name?.Length > 200) throw new InvalidDataException("工具调用字段过长。");
                    result.Add(new(ToolCall: new(index, id, name, arguments))); ordinal++;
                }
            }
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind == JsonValueKind.String)
                AddFinish(finish);
            return result;

            void AddFinish(JsonElement reason)
            {
                if (reason.GetString() == "length") throw new InvalidDataException("模型达到输出上限，已保留收到的正文。请缩短问题或提高服务端的输出上限。");
                if (reason.GetString() == "content_filter") throw new InvalidDataException("模型服务停止生成，请调整请求后重试。");
                result.Add(new(IsComplete: true));
            }
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException)
        { throw new InvalidDataException("助手返回的数据格式无效，未执行任何其中的指令。"); }
    }

    private static async IAsyncEnumerable<string> ReadEventsAsync(Stream stream, [EnumeratorCancellation] CancellationToken token)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 4096, leaveOpen: true);
        var line = new StringBuilder(); var data = new StringBuilder(); var buffer = new char[1024]; long received = 0; int count;
        while ((count = await reader.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            token.ThrowIfCancellationRequested(); received += count;
            if (received > MaxStreamCharacters) throw new InvalidDataException("模型响应流超过 32 Mi 字符的传输保护上限。");
            for (var index = 0; index < count; index++)
            {
                var character = buffer[index];
                if (character != '\n')
                {
                    if (line.Length == MaxStreamEventCharacters) throw new InvalidDataException("模型响应中的单个事件过大。");
                    line.Append(character); continue;
                }
                var value = line.ToString().TrimEnd('\r'); line.Clear();
                if (value.Length == 0 && data.Length > 0)
                { var completed = data.ToString().TrimEnd('\n'); data.Clear(); yield return completed; }
                else if (value.StartsWith("data:", StringComparison.Ordinal))
                { AppendData(value.AsSpan(5)); data.Append('\n'); }
            }
        }
        // Some gateways close directly after their final data line.
        token.ThrowIfCancellationRequested();
        if (line.ToString().TrimEnd('\r') is { } final && final.StartsWith("data:", StringComparison.Ordinal))
            AppendData(final.AsSpan(5));
        if (data.Length > 0) yield return data.ToString().TrimEnd('\n');

        void AppendData(ReadOnlySpan<char> field)
        {
            if (field.StartsWith(" ", StringComparison.Ordinal)) field = field[1..];
            if (data.Length + field.Length > MaxStreamEventCharacters) throw new InvalidDataException("模型响应中的单个事件过大。");
            data.Append(field);
        }
    }
}
