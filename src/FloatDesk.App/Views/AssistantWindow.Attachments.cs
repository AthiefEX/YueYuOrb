using System.Text.Json;
using FloatDesk.Core.Assistant;
using FloatDesk.Infrastructure.Assistant;
using Microsoft.Web.WebView2.Core;

namespace FloatDesk.App.Views;

public sealed partial class AssistantWindow
{
    private const int WorkspaceAttachmentBudget = 32 * 1024 * 1024;
    private const int WorkspaceAttachmentCount = 12;
    private readonly Dictionary<string, (AssistantProviderFile File, Guid Batch, int Cost, DateTimeOffset Expires)> _stagedAttachments = new(StringComparer.Ordinal);

    private async Task HandleLocalAttachmentAsync(CoreWebView2Environment environment, CoreWebView2WebResourceRequestedEventArgs args, Uri uri)
    {
        using var deferral = args.GetDeferral();
        try
        {
            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            if (!Guid.TryParse(query["batch"], out var batch)) throw new InvalidDataException("附件批次无效。");
            if (args.Request.Method == "DELETE")
            {
                foreach (var key in _stagedAttachments.Where(entry => entry.Value.Batch == batch).Select(entry => entry.Key).ToArray())
                    _stagedAttachments.Remove(key);
                args.Response = environment.CreateWebResourceResponse(new MemoryStream(), 204, "No content", "");
                return;
            }
            if (_workspacePane?.IsVisible != true || !_settings.Current.Assistant.Enabled || args.Request.Method != "POST" || args.Request.Content is not { } input)
            {
                args.Response = WorkspaceError(environment, 400, "附件请求无效或助手已关闭。");
                return;
            }
            var name = query["name"];
            var kind = query["kind"];
            if (name is not { Length: > 0 and <= 255 } || name.Any(ch => char.IsControl(ch) || ch is '/' or '\\') ||
                kind is not ("image" or "document"))
                throw new InvalidDataException("文件名或附件类型无效。");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_workspaceLifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(45));
            var token = deadline.Token;
            var limit = kind == "image" ? 8 * 1024 * 1024 : 20 * 1024 * 1024;
            var bytes = await ReadWorkspacePayloadAsync(input, limit, token);
            if (bytes.Length == 0) throw new InvalidDataException("不能发送空附件。");
            var id = $"local_{Guid.NewGuid():N}";
            var attachment = new AssistantProviderFile(kind, id) { Name = name };
            if (kind == "image")
            {
                var media = GetAttachmentImageType(bytes) ?? throw new InvalidDataException("兼容 API 请使用 PNG、JPEG、WebP 或 GIF 图片。");
                attachment = attachment with { ImageDataUrl = $"data:{media};base64,{Convert.ToBase64String(bytes)}" };
            }
            else
            {
                var text = await AssistantDocumentImporter.ExtractAttachmentTextAsync(name, bytes, token);
                attachment = attachment with { ExtractedText = LimitAttachmentText(text, 12000) };
            }
            if (_disposed) return;
            var now = DateTimeOffset.UtcNow;
            foreach (var key in _stagedAttachments.Where(entry => entry.Value.Expires <= now).Select(entry => entry.Key).ToArray())
                _stagedAttachments.Remove(key);
            if (_stagedAttachments.Values.Count(entry => entry.Batch == batch) >= WorkspaceAttachmentCount)
                throw new InvalidDataException("单次最多可发送 12 个附件。");
            var cost = (attachment.ImageDataUrl?.Length ?? attachment.ExtractedText?.Length ?? 0) * sizeof(char);
            if (_stagedAttachments.Values.Sum(item => item.Cost) + cost > WorkspaceAttachmentBudget)
                throw new InvalidDataException("本轮待发送附件总大小过大，请减少图片数量或压缩图片。");
            _stagedAttachments.Add(id, (attachment, batch, cost, now.AddMinutes(5)));
            args.Response = environment.CreateWebResourceResponse(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { id })),
                200, "OK", "Content-Type: application/json; charset=utf-8");
        }
        catch (Exception error) when (error is InvalidDataException or IOException or OperationCanceledException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            if (!_disposed) args.Response = WorkspaceError(environment, 400,
                error is InvalidDataException ? error.Message : "附件读取未完成，请重新选择文件。");
        }
    }

    private AssistantMessage[] ResolveWorkspaceAttachments(AssistantMessage[] history, bool deepSeek)
    {
        var result = (AssistantMessage[])history.Clone();
        var files = new Dictionary<string, AssistantProviderFile>(StringComparer.Ordinal);
        var remainingText = Math.Min(12000, _settings.Current.Assistant.MaxContextCharacters / 4);
        Guid? batch = null;
        for (var i = result.Length - 1; i >= 0; i--)
        {
            if (result[i].ProviderFiles.Count == 0) continue;
            var resolved = new List<AssistantProviderFile>();
            foreach (var reference in result[i].ProviderFiles)
            {
                if (deepSeek)
                {
                    if (reference.Id.StartsWith("local_", StringComparison.Ordinal) || reference.Id.StartsWith("draft_", StringComparison.Ordinal))
                        throw new InvalidDataException("聊天接口已切换，请重新发送以上传附件。");
                    resolved.Add(reference);
                    continue;
                }
                if (!files.TryGetValue(reference.Id, out var attachment))
                {
                    if (!_stagedAttachments.TryGetValue(reference.Id, out var staged) || staged.Expires <= DateTimeOffset.UtcNow ||
                        (batch is { } expected && expected != staged.Batch) || staged.File.Kind != reference.Kind)
                        throw new InvalidDataException("附件已过期或格式无效，请重新发送本轮问题。");
                    batch ??= staged.Batch;
                    attachment = staged.File;
                    files.Add(reference.Id, attachment);
                }
                if (attachment.ExtractedText is { } text)
                {
                    if (remainingText <= 0) continue;
                    text = LimitAttachmentText(text, remainingText);
                    remainingText -= text.Length;
                    attachment = attachment with { ExtractedText = text };
                }
                resolved.Add(attachment);
            }
            result[i] = result[i] with { ProviderFiles = resolved };
        }
        foreach (var file in files.Keys) _stagedAttachments.Remove(file);
        return result;
    }

    private static string LimitAttachmentText(string text, int length)
    {
        if (text.Length <= length) return text;
        const string suffix = "\n[附件文字已截取]";
        if (length <= suffix.Length) return "";
        var end = length - suffix.Length;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end] + suffix;
    }

    private static string? GetAttachmentImageType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[0] == 137 && data[1..8].SequenceEqual("PNG\r\n\u001a\n"u8)) return "image/png";
        if (data.Length >= 3 && data[0] == 255 && data[1] == 216 && data[2] == 255) return "image/jpeg";
        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)) return "image/gif";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
