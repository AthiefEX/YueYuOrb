using FloatDesk.App.DesktopSessions;
using FloatDesk.Core.Models;

namespace FloatDesk.App;

/// <summary>Bounded, serialized jobs shared by trusted MCP and the assistant's approved previews.</summary>
public sealed class ProductOperationService(
    Func<ProductOperationRequest, CancellationToken, Task<DesktopSessionControlResponse>> execute,
    Func<ProductOperationRequest, Func<bool>?, CancellationToken, Task<DesktopSessionControlResponse>>? executeAuthorized = null) : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Job> _jobs = [];
    private readonly CancellationTokenSource _lifetime = new();
    private Task _tail = Task.CompletedTask;
    private bool _disposed;
    public static bool IsReadOnly(string action) => action is "capabilities" or "compatibility.scan" or "environment.inspect" or "incident.latest";

    public static string? Validate(ProductOperationRequest request)
    {
        if (request.Action is not ("capabilities" or "compatibility.scan" or "environment.inspect" or "incident.latest" or "environment.repair" or "window.open" or "environment.start" or "environment.stop" or "network.prepare" or "settings.set")) return "UnsupportedProductOperation";
        if (request.Action is "environment.start" or "environment.stop") return request.EnvironmentId == Guid.Empty || request.EnvironmentId == GlobalTaskTarget.Id ? "ProductScopeMismatch" : request.Option is null ? null : "InvalidProductOption";
        if (request.EnvironmentId != GlobalTaskTarget.Id) return "ProductScopeMismatch";
        if (request.Action == "environment.repair") return request.Option is "enable-hyperv" or "start-hyperv-services" or "install-broker" or "enable-child" or "repair-terminal" or "install-webview" ? null : "UnsupportedRepairAction";
        if (request.Action == "window.open") return request.Option is "settings" or "compatibility" or "repair" or "browser" or "notes" ? null : "UnsupportedProductWindow";
        if (request.Action == "settings.set") return request.Option is "theme.system" or "theme.light" or "theme.dark" or "browser-topmost.on" or "browser-topmost.off" or "night.on" or "night.off" ? null : "UnsupportedProductSetting";
        return request.Option is null ? null : "InvalidProductOption";
    }

    public DesktopSessionControlResponse Submit(ProductOperationRequest request, Guid id, Func<bool>? authorized = null)
    {
        if (Validate(request) is { } error) return DesktopSessionControlResponse.Fail(error, "操作或目标未通过校验；宿主操作不会回退到来宾。");
        if (id == Guid.Empty) return DesktopSessionControlResponse.Fail("IdempotencyKeyRequired", "请提供独立的运行 ID。");
        lock (_sync)
        {
            if (_disposed) return DesktopSessionControlResponse.Fail("ProductServiceStopped", "产品操作服务已停止。");
            if (_jobs.TryGetValue(id, out var previous)) return previous.Request == request ? previous.Response : DesktopSessionControlResponse.Fail("IdempotencyConflict", "运行 ID 已绑定另一操作。");
            foreach (var key in _jobs.Where(pair => pair.Value.Completed).Select(pair => pair.Key).Take(Math.Max(0, _jobs.Count - 31)).ToArray()) _jobs.Remove(key);
            if (_jobs.Count >= 32) return DesktopSessionControlResponse.Fail("ProductQueueFull", "操作队列已满。");
            var job = new Job(request, Reply(id, "Running")); _jobs.Add(id, job);
            var predecessor = _tail;
            var lifetime = _lifetime.Token;
            _tail = Task.Run(async () =>
            {
                try
                {
                    await predecessor.ConfigureAwait(false); lifetime.ThrowIfCancellationRequested();
                    if (authorized is not null && !authorized())
                    {
                        lock (_sync) job.Response = DesktopSessionControlResponse.Fail("ProductAuthorizationRevoked", "排队期间授权已撤销，未执行操作。") with { RunId = id, RunOutcome = "Failed" };
                        return;
                    }
                    var response = executeAuthorized is null
                        ? await execute(request, lifetime).ConfigureAwait(false)
                        : await executeAuthorized(request, authorized, lifetime).ConfigureAwait(false);
                    lock (_sync) job.Response = response with { RunId = id, RunOutcome = response.Success ? "Succeeded" : "Failed" };
                }
                catch (OperationCanceledException) { lock (_sync) job.Response = DesktopSessionControlResponse.Fail("Cancelled", "操作已取消；已开始的 Windows 安装不会被强制结束。") with { RunId = id, RunOutcome = "Cancelled" }; }
                catch (Exception) { lock (_sync) job.Response = DesktopSessionControlResponse.Fail("ProductOperationFailed", "操作未完成，请查看诊断日志。") with { RunId = id, RunOutcome = "Failed" }; }
                finally { lock (_sync) job.Completed = true; }
            });
            return job.Response;
        }
    }
    public DesktopSessionControlResponse Status(Guid id)
    { lock (_sync) return _jobs.TryGetValue(id, out var job) ? job.Response : DesktopSessionControlResponse.Fail("ProductJobNotFound", "未找到产品操作记录。"); }
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return; _disposed = true; _lifetime.Cancel();
            _ = _tail.ContinueWith(_ => _lifetime.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
    private static DesktopSessionControlResponse Reply(Guid id, string state) => new(true, null, null, null, null, id, state, null, null);
    private sealed class Job(ProductOperationRequest request, DesktopSessionControlResponse response)
    { public ProductOperationRequest Request { get; } = request; public DesktopSessionControlResponse Response = response; public bool Completed; }
}
