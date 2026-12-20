using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace FloatDesk.App.Views;

public sealed partial class AssistantWindow
{
    private const int MaxDroppedFileBytes = 64 * 1024 * 1024;
    private bool _transferringWorkspaceDrop;

    private void InitializeWorkspaceFileDrop(Panel pane)
    {
        pane.AllowDrop = true;
        pane.Background = System.Windows.Media.Brushes.Transparent;
        pane.AddHandler(DragDrop.PreviewDragEnterEvent, new DragEventHandler(OnWorkspaceDragOver), handledEventsToo: true);
        pane.AddHandler(DragDrop.PreviewDragOverEvent, new DragEventHandler(OnWorkspaceDragOver), handledEventsToo: true);
        pane.AddHandler(DragDrop.PreviewDropEvent, new DragEventHandler(OnWorkspaceDrop), handledEventsToo: true);
    }

    private void OnWorkspaceDragOver(object sender, DragEventArgs args)
    {
        if (!args.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)) return;
        args.Effects = _workspaceReady && !_transferringWorkspaceDrop && _settings.Current.Assistant.Enabled
            ? args.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
        args.Handled = true;
    }

    private void OnWorkspaceDrop(object sender, DragEventArgs args)
    {
        if (!args.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)) return;
        args.Handled = true;
        args.Effects = DragDropEffects.None;
        if (!_workspaceReady || _transferringWorkspaceDrop || !_settings.Current.Assistant.Enabled) return;
        if (args.Data.GetData(DataFormats.FileDrop, autoConvert: false) is not string[] paths ||
            paths.Length is < 1 or > WorkspaceAttachmentCount)
        {
            PostWorkspace(new { kind = "drop-error", code = "count" });
            return;
        }
        args.Effects = DragDropEffects.Copy;
        _ = TransferWorkspaceDropAsync(paths);
    }

    private async Task TransferWorkspaceDropAsync(string[] paths)
    {
        if (_workspaceEnvironment is not { } environment || _workspaceBrowser?.CoreWebView2 is not { } core) return;
        _transferringWorkspaceDrop = true;
        var batch = Guid.NewGuid().ToString("N");
        var token = _workspaceLifetime.Token;
        try
        {
            var files = paths.Select(InspectDroppedFile).ToArray();
            for (var index = 0; index < files.Length; index++)
            {
                var file = files[index];
                token.ThrowIfCancellationRequested();
                await using var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var length = source.Length;
                if (length is < 1 or > MaxDroppedFileBytes) throw new InvalidDataException("size");
                using var buffer = environment.CreateSharedBuffer((ulong)length);
                using (var output = buffer.OpenStream())
                {
                    var chunk = new byte[65536];
                    for (var remaining = length; remaining > 0;)
                    {
                        var count = (int)Math.Min(remaining, chunk.Length);
                        await source.ReadExactlyAsync(chunk.AsMemory(0, count), token);
                        output.Write(chunk, 0, count);
                        remaining -= count;
                    }
                }
                if (_disposed || !_workspaceReady || !ReferenceEquals(core, _workspaceBrowser?.CoreWebView2) ||
                    !WorkspaceUri(core.Source, out _))
                    return;
                core.PostSharedBufferToScript(buffer, CoreWebView2SharedBufferAccess.ReadOnly,
                    JsonSerializer.Serialize(new { kind = "drop-file", batch, index, count = files.Length, name = file.Name }));
            }
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException error)
        {
            PostWorkspace(new { kind = "drop-error", batch, code = error.Message });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            PostWorkspace(new { kind = "drop-error", batch, code = "read" });
        }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException or NotImplementedException)
        {
            PostWorkspace(new { kind = "drop-error", batch, code = "transfer" });
        }
        finally { _transferringWorkspaceDrop = false; }
    }

    private static FileInfo InspectDroppedFile(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length < 4 || path[1] != ':' || path.AsSpan(2).Contains(':'))
            throw new InvalidDataException("path");
        var file = new FileInfo(path);
        if (!file.Exists) throw new InvalidDataException("read");
        if (file.Length is < 1 or > MaxDroppedFileBytes) throw new InvalidDataException("size");
        return file;
    }
}
