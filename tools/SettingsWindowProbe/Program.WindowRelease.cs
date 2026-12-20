using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using FloatDesk.App;
using FloatDesk.App.Assistant;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using FloatDesk.Infrastructure.Assistant;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyWindowReleaseAsync()
    {
        var paths = new AppDataPaths(Path.Combine(Path.GetTempPath(), "YueYu-WindowRelease-" + Guid.NewGuid().ToString("N")));
        paths.EnsureCreated();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var settings = AppSettings.CreateDefault() with
        {
            BrowserSites = [],
            BrowserReleaseOnClose = true,
            Assistant = new() { Enabled = true, Endpoint = $"http://127.0.0.1:{port}/v1", Model = "isolated-probe" }
        };
        var coordinator = new AssistantProbeCoordinator(settings);
        using var store = new AssistantStore(Path.Combine(paths.Root, "assistant.db"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var session = await store.CreateSessionAsync("Release probe", deadline.Token);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            using var http = AssistantApiClient.CreateHttpClient();
            using var runtime = new AssistantRuntime(() => settings.Assistant, store, new AssistantApiClient(http), new AssistantProbeCredentials());
            using var assistant = new AssistantWindow(paths, coordinator, store, runtime, () => { });
            assistant.Show();
            while (assistant.CurrentSessionId is null)
                await Task.Delay(25, deadline.Token);
            using var browser = new AiBrowserWindow(paths, _ => Task.CompletedTask);
            browser.ApplySettings(settings);
            await browser.ShowAndEnsureAsync(deadline.Token).WaitAsync(deadline.Token);
            var host = (System.Windows.Controls.Panel)browser.FindName("BrowserHost");
            var view = host.Children.OfType<WebView2CompositionControl>().Single();
            var processId = view.CoreWebView2?.BrowserProcessId;
            if (processId is null)
                throw new InvalidOperationException("WebView2 did not initialize.");
            var web = view.CoreWebView2!;
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            web.AddWebResourceRequestedFilter("https://storage-probe.invalid/*", CoreWebView2WebResourceContext.All);
            web.WebResourceRequested += (_, args) => args.Response = web.Environment.CreateWebResourceResponse(
                new MemoryStream(Encoding.UTF8.GetBytes("<title>Storage probe</title>")), 200, "OK", "Content-Type: text/html");
            web.NavigationCompleted += (_, args) => { if (args.IsSuccess) loaded.TrySetResult(); };
            var served = ServeAssistantProbeAsync(listener, deadline.Token);
            assistant.MessageInput.Text = "本地助手窗口测试";
            var send = (Task)typeof(AssistantWindow).GetMethod("SendMessageAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(assistant, null)!;
            web.Navigate("https://storage-probe.invalid/");
            await Task.WhenAll(loaded.Task, send, served).WaitAsync(deadline.Token);
            if (!assistant.IsVisible || !browser.IsVisible || web.DocumentTitle != "Storage probe" ||
                !(await store.ReadMessagesAsync(session.Id, deadline.Token)).Any(message => message.Content == "本地流式测试回复"))
                throw new InvalidOperationException("Concurrent browser navigation and assistant response failed.");
            assistant.Close();
            if (assistant.CurrentSessionId != session.Id || runtime.ConfirmTool is not null || runtime.ConfirmOutbound is not null || System.Windows.Application.Current.Windows.Cast<System.Windows.Window>().Contains(assistant))
                throw new InvalidOperationException("Assistant retained its window or callbacks after closing.");

            using var browserProcess = System.Diagnostics.Process.GetProcessById(checked((int)processId.Value));
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            browser.Closed += (_, _) => closed.TrySetResult();
            browser.Close();
            await closed.Task.WaitAsync(deadline.Token);
            await browserProcess.WaitForExitAsync(deadline.Token);
            if (System.Windows.Application.Current.Windows.Cast<System.Windows.Window>().Contains(browser))
                throw new InvalidOperationException("Browser retained its window after closing.");
        }
        Console.WriteLine("assistant.streamAndBrowserNavigationConcurrent=PASS;assistant.closeAndReload=PASS;browser.nativeProcessExitAndReopen=PASS;cycles=3");
    }
}
