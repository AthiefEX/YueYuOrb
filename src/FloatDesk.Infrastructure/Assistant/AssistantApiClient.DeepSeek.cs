using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FloatDesk.Core.Assistant;

namespace FloatDesk.Infrastructure.Assistant;

public sealed class AssistantAttachmentExpiredException() : IOException("模型服务中的附件已失效，需要重新上传。");

public sealed partial class AssistantApiClient
{
    public static bool IsDeepSeekEndpoint(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host == "api.deepseek.com" && uri.IsDefaultPort && AssistantEndpointPolicy.IsValid(endpoint);

    internal static Uri ChatEndpoint(AssistantChatRequest request) =>
        request.Features?.DeepSeek == true && IsDeepSeekEndpoint(request.Settings.Endpoint)
        ? new Uri("https://api.deepseek.com/anthropic/v1/messages")
        : AssistantEndpointPolicy.Resolve(request.Settings.Endpoint, "chat/completions");

    private static byte[] CreateDeepSeekPayload(AssistantChatRequest request)
    {
        if (!IsDeepSeekEndpoint(request.Settings.Endpoint))
            throw new InvalidOperationException("当前全局 API 不支持 DeepSeek 附件协议。");
        var messages = new List<(string Role, List<object> Blocks)>();
        foreach (var message in request.Messages.Where(item => item.Role != "system"))
        {
            var role = message.Role == "assistant" ? "assistant" : "user";
            if (messages.Count == 0 || messages[^1].Role != role) messages.Add((role, []));
            var blocks = messages[^1].Blocks;
            if (message.Role == "tool")
                blocks.Add(new { type = "tool_result", tool_use_id = message.ToolCallId, content = message.Content });
            else
            {
                if (message.Content.Length > 0) blocks.Add(new { type = "text", text = message.Content });
                foreach (var file in message.ProviderFiles)
                    blocks.Add(new { type = file.Kind, source = new { type = "file", file_id = file.Id } });
                foreach (var call in message.ToolCalls)
                    blocks.Add(new { type = "tool_use", id = call.Id, name = call.Name, input = JsonSerializer.Deserialize<JsonElement>(call.Arguments) });
            }
        }
        var hasDocument = request.Messages.Any(message => message.ProviderFiles.Any(file => file.Kind == "document"));
        var tools = request.Tools?.Select(tool => (object)new { name = tool.Name, description = tool.Description, input_schema = tool.Parameters }).ToList() ?? [];
        if (request.Features?.ReadLinks == true && !hasDocument)
            tools.Add(new { name = "deepseek_read_url", type = "deepseek_read_url" });
        if (request.Features?.WebSearch == true && !hasDocument)
            tools.Add(new { name = "deepseek_web_search", type = "deepseek_web_search" });
        var body = new Dictionary<string, object?>
        {
            ["model"] = request.Settings.Model,
            ["system"] = string.Join("\n\n", request.Messages.Where(item => item.Role == "system").Select(item => item.Content)),
            ["messages"] = messages.Where(item => item.Blocks.Count != 0).Select(item => new { role = item.Role, content = item.Blocks }),
            ["stream"] = true,
            ["max_tokens"] = Math.Clamp(request.Settings.MaxResponseCharacters / 4, 256, 8192)
        };
        if (tools.Count > 0) body["tools"] = tools;
        if (!hasDocument) body["thinking"] = new { type = request.Features?.Thinking == true ? "enabled" : "disabled" };
        return JsonSerializer.SerializeToUtf8Bytes(body);
    }

    private async IAsyncEnumerable<AssistantChatDelta> StreamDeepSeekAsync(AssistantChatRequest request, byte[] payload,
        [EnumeratorCancellation] CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, ChatEndpoint(request)) { Content = new ByteArrayContent(payload) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (!string.IsNullOrWhiteSpace(request.ApiKey)) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey.Trim());
        message.Headers.Add("anthropic-version", "2023-06-01");
        if (request.Messages.Any(item => item.ProviderFiles.Count > 0))
            message.Headers.Add("anthropic-beta", "files-api-2025-04-14");
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            if ((int)response.StatusCode == 400 && request.Messages.Any(item => item.ProviderFiles.Count > 0))
            {
                using var errorStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var reader = new StreamReader(errorStream);
                var errorText = new char[8192];
                var length = await reader.ReadBlockAsync(errorText.AsMemory(), token).ConfigureAwait(false);
                var detail = new string(errorText, 0, length);
                if (detail.Contains("file_ids do not exist or are not created under your account", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("file data not found for file_id", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains(".source.file_id: invalid file_id", StringComparison.OrdinalIgnoreCase))
                    throw new AssistantAttachmentExpiredException();
            }
            throw new InvalidOperationException($"DeepSeek 消息接口返回 HTTP {(int)response.StatusCode}。请检查模型能力、附件与工具组合。");
        }
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var tools = new Dictionary<int, int>();
        var toolInputs = new Dictionary<int, string>();
        var partial = new HashSet<int>();
        await foreach (var value in ReadEventsAsync(stream, token).ConfigureAwait(false))
        {
            using var frame = JsonDocument.Parse(value);
            var root = frame.RootElement;
            if (root.TryGetProperty("error", out _)) throw new InvalidDataException("DeepSeek 消息流返回错误。");
            if (!root.TryGetProperty("type", out var type)) continue;
            switch (type.GetString())
            {
                case "message_stop":
                    yield return new(IsComplete: true);
                    yield break;
                case "content_block_start":
                    var block = root.GetProperty("content_block");
                    var i = root.GetProperty("index").GetInt32();
                    if (block.GetProperty("type").GetString() == "web_search_tool_result" &&
                        block.TryGetProperty("content", out var searchResults) && searchResults.ValueKind == JsonValueKind.Array)
                    {
                        var sources = searchResults.EnumerateArray().Take(20)
                            .Where(item => item.ValueKind == JsonValueKind.Object &&
                                item.TryGetProperty("type", out var kind) && kind.ValueKind == JsonValueKind.String &&
                                kind.GetString() == "web_search_result" &&
                                item.TryGetProperty("url", out var address) && address.ValueKind == JsonValueKind.String)
                            .Select(item => AssistantSearchService.SafeSource(
                                item.TryGetProperty("title", out var label) && label.ValueKind == JsonValueKind.String ? label.GetString() : null,
                                item.GetProperty("url").GetString(),
                                item.TryGetProperty("snippet", out var snippet) && snippet.ValueKind == JsonValueKind.String ? snippet.GetString() : null))
                            .OfType<AssistantSource>().ToArray();
                        if (sources.Length > 0) yield return new() { Sources = sources };
                    }
                    if (block.GetProperty("type").GetString() == "tool_use")
                    {
                        if (tools.Count >= 16) throw new InvalidDataException("模型请求的工具过多。");
                        tools.Add(i, tools.Count);
                        toolInputs[i] = block.TryGetProperty("input", out var input) ? input.GetRawText() : "{}";
                        yield return new(ToolCall: new(tools[i], block.GetProperty("id").GetString(), block.GetProperty("name").GetString(), null));
                    }
                    break;
                case "content_block_delta":
                    var delta = root.GetProperty("delta");
                    var index = root.GetProperty("index").GetInt32();
                    switch (delta.GetProperty("type").GetString())
                    {
                        case "text_delta": yield return new(delta.GetProperty("text").GetString() ?? ""); break;
                        case "thinking_delta": yield return new() { Thinking = delta.GetProperty("thinking").GetString() ?? "" }; break;
                        case "citations_delta" when delta.TryGetProperty("citation", out var citation) &&
                            citation.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String:
                            var title = citation.TryGetProperty("title", out var label) && label.ValueKind == JsonValueKind.String ? label.GetString() : null;
                            if (AssistantSearchService.SafeSource(title, url.GetString()) is { } source)
                                yield return new() { Sources = [source] };
                            break;
                        case "input_json_delta" when tools.TryGetValue(index, out var tool):
                            partial.Add(index);
                            yield return new(ToolCall: new(tool, null, null, delta.GetProperty("partial_json").GetString()));
                            break;
                    }
                    break;
                case "content_block_stop":
                    var stop = root.GetProperty("index").GetInt32();
                    if (tools.TryGetValue(stop, out var ordinal) && !partial.Contains(stop))
                        yield return new(ToolCall: new(ordinal, null, null, toolInputs[stop]));
                    break;
                case "message_delta":
                    if (root.GetProperty("delta").TryGetProperty("stop_reason", out var reason) &&
                        reason.GetString() is "max_tokens" or "refusal")
                        throw new InvalidDataException("DeepSeek 未完整完成请求，已停止后续操作。");
                    break;
            }
        }
        throw new InvalidDataException("DeepSeek 消息流在完成前中断。");
    }
}
