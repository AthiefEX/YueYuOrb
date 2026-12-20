using System.Collections.Concurrent;
using System.Windows.Threading;
using FloatDesk.App.Views;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.App.DesktopSessions;

public sealed class RdpChildSessionLauncher : IChildSessionLauncher
{
    private const uint NoChildSession = uint.MaxValue;
    private static readonly TimeSpan ChildSessionStartTimeout =
        TimeSpan.FromSeconds(30);
    /// <summary>How long the existence probe may keep failing before the start is declared broken.</summary>
    private static readonly TimeSpan ChildSessionQueryGrace =
        TimeSpan.FromSeconds(3);

    private readonly IChildSessionNative _native;
    private readonly IRdpControlFactory _controlFactory;
    private readonly Func<uint> _parentSessionIdProvider;
    private readonly IChildSessionAgentBootstrapper? _agentBootstrapper;
    private readonly ChildSessionAgentBootstrapStore? _bootstrapStore;
    private readonly Func<Guid, Task<DesktopSessionActionStatus>>? _stopEnvironment;
    private readonly Func<Guid, int, int, Task>? _saveResolution;
    private readonly ConcurrentDictionary<uint, RdpSessionView> _views = [];

    public RdpChildSessionLauncher(
        IChildSessionNative native,
        IRdpControlFactory? controlFactory = null,
        Func<uint>? parentSessionIdProvider = null,
        IChildSessionAgentBootstrapper? agentBootstrapper = null,
        ChildSessionAgentBootstrapStore? bootstrapStore = null,
        Func<Guid, Task<DesktopSessionActionStatus>>? stopEnvironment = null,
        Func<Guid, int, int, Task>? saveResolution = null)
    {
        _native = native ?? throw new ArgumentNullException(nameof(native));
        _controlFactory = controlFactory ?? new RdpControlFactory();
        _parentSessionIdProvider =
            parentSessionIdProvider ?? GetCurrentProcessSessionId;
        if ((agentBootstrapper is null) != (bootstrapStore is null))
        {
            throw new ArgumentException(
                "The agent bootstrapper and bootstrap store must be supplied together.");
        }

        _agentBootstrapper = agentBootstrapper;
        _bootstrapStore = bootstrapStore;
        _stopEnvironment = stopEnvironment;
        _saveResolution = saveResolution;
    }

    public async Task<ChildSessionLaunch> LaunchAsync(
        EnvironmentProfile profile,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        var parentSessionId = _parentSessionIdProvider();
        if (TryGetChildSessionId(out var existingSessionId))
        {
            throw new InvalidOperationException(
                $"系统里已存在子会话 {existingSessionId}，且不属于本次启动，可能是上一次未清理干净的会话。" +
                "请在设置 → 桌面分身里先清理遗留会话，或注销该会话后重试。");
        }
        if (_native.LastChildSessionQueryError is not 0)
        {
            throw new DesktopSessionOperationException("ChildSessionQueryFailed","ExistenceQuery",
                ChildSessionQueryFailure.ForRefusal(_native.LastChildSessionQueryError),_native.LastChildSessionQueryError);
        }

        // Missing service must fail before Windows creates a child session,
        // otherwise a fresh installation can leave an unowned orphan behind.
        if(_agentBootstrapper is ServiceStartingSessionBroker)
        {
            await LocalSessionBrokerLifecycle.VerifyInstalledPayloadAsync(cancellationToken).ConfigureAwait(false);
            await LocalSessionBrokerLifecycle.SetRunningAsync(true).ConfigureAwait(false);
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher ??
            Dispatcher.CurrentDispatcher;
        var generation = Guid.NewGuid();
        RdpSessionView? view = null;
        try
        {
            view = await dispatcher.InvokeAsync(
                () => CreateView(profile),
                DispatcherPriority.Normal,
                cancellationToken);
            await view.ShowAsync(cancellationToken).ConfigureAwait(false);
            await view.ConnectAsync(
                width: profile.DesktopWidth,
                height: profile.DesktopHeight,
                cancellationToken).ConfigureAwait(false);
            var sessionId = await WaitForChildSessionAsync(
                parentSessionId,
                cancellationToken).ConfigureAwait(false);
            view.SessionId = sessionId;
            var loginInstanceId = Guid.Empty;
            if (_agentBootstrapper is not null)
            {
                var bootstrap = await _agentBootstrapper.LaunchAsync(
                    profile.Id,
                    generation,
                    sessionId,
                    cancellationToken).ConfigureAwait(false);
                loginInstanceId = bootstrap.LoginInstanceId;
                _bootstrapStore!.Set(
                    new SessionHandle(
                        profile.Id,
                        generation,
                        sessionId,
                        bootstrap.LoginInstanceId,
                        PreparationCompleted: true),
                    bootstrap);
            }

            if (!_views.TryAdd(sessionId, view))
            {
                if (_bootstrapStore is not null)
                {
                    _bootstrapStore.Remove(new SessionHandle(
                        profile.Id,
                        generation,
                        sessionId,
                        loginInstanceId,
                        PreparationCompleted: true));
                }

                throw new InvalidOperationException(
                    "Another child-session view owns the new session.");
            }

            return new ChildSessionLaunch(
                sessionId,
                generation,
                loginInstanceId,
                view);
        }
        catch (Exception startupError)
        {
            if (view is not null)
            {
                try
                {
                    if (view.SessionId is not (0 or NoChildSession) &&
                        view.SessionId != parentSessionId &&
                        TryGetChildSessionId(out var currentSessionId) &&
                        currentSessionId == view.SessionId &&
                        !_native.TryLogoffSession(currentSessionId))
                        throw new InvalidOperationException("新建子会话清理失败，请在设置中确认后清理遗留会话。");
                }
                catch (Exception cleanupError)
                {
                    throw new AggregateException("启动失败且子会话清理未完成。", startupError, cleanupError);
                }
                finally
                {
                    await view.DisposeAsync().ConfigureAwait(false);
                }
            }
            throw;
        }
    }

    public async Task ShowAsync(
        SessionHandle handle,
        CancellationToken cancellationToken)
    {
        await GetView(handle).ShowAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task HideAsync(
        SessionHandle handle,
        CancellationToken cancellationToken)
    {
        await GetView(handle).HideAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task DisconnectAsync(
        SessionHandle handle,
        CancellationToken cancellationToken)
    {
        var view = GetView(handle);
        await view.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        RemoveView(view);
    }

    private RdpSessionView CreateView(EnvironmentProfile profile)
    {
        var control = _controlFactory.Create();
        var host = new RdpChildSessionHost(control);
        var window = new DesktopSessionWindow(
            control,
            profile.Name, profile.DesktopWidth, profile.DesktopHeight);
        if (_saveResolution is not null)
            window.SaveResolutionAsync = (width, height) => _saveResolution(profile.Id, width, height);
        if (_stopEnvironment is not null)
            window.StopSessionAsync = () => _stopEnvironment(profile.Id);
        return new RdpSessionView(window, host, window.Dispatcher, RemoveView);
    }

    private void RemoveView(RdpSessionView view) =>
        _views.TryRemove(new KeyValuePair<uint, RdpSessionView>(view.SessionId, view));

    private async Task<uint> WaitForChildSessionAsync(
        uint parentSessionId,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(
            ChildSessionStartTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);
        // A probe that cannot answer for a moment is normal right after the connection is made, so the
        // loop keeps asking. One that cannot answer at all is a machine problem, and saying so beats
        // spinning until the thirty second timeout and reporting "启动超时".
        DateTimeOffset? firstRefusal = null;
        try
        {
            while (true)
            {
                linked.Token.ThrowIfCancellationRequested();
                if (TryGetChildSessionId(out var sessionId) &&
                    sessionId != parentSessionId)
                {
                    return sessionId;
                }

                var refusal = _native.LastChildSessionQueryError;
                if (refusal is 0)
                {
                    firstRefusal = null;
                }
                else
                {
                    firstRefusal ??= DateTimeOffset.UtcNow;
                    if (DateTimeOffset.UtcNow - firstRefusal.Value > ChildSessionQueryGrace)
                        throw new DesktopSessionOperationException("ChildSessionQueryFailed","WaitForChild",ChildSessionQueryFailure.ForWait(refusal),refusal);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), linked.Token)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (
            timeout.IsCancellationRequested &&
            !cancellationToken.IsCancellationRequested)
        {
            // The wait ran out, not the user: "A task was canceled." is not something a user can act on.
            throw new TimeoutException(
                $"等待系统创建子会话超时（{ChildSessionStartTimeout.TotalSeconds:0} 秒）。" +
                "请确认系统已启用「Windows 子会话」并重启过电脑，且远程桌面没有被组策略禁用；" +
                "已留在系统里的旧子会话也会让新的启动失败，可先在设置 → 桌面分身里清理。");
        }
    }

    private bool TryGetChildSessionId(out uint sessionId) =>
        _native.TryGetChildSessionId(out sessionId) &&
        sessionId is not (0 or NoChildSession);

    private RdpSessionView GetView(SessionHandle handle)
    {
        if (_views.TryGetValue(
                handle.WindowsSessionId,
                out var view) &&
            view.SessionId == handle.WindowsSessionId)
        {
            return view;
        }

        throw new InvalidOperationException(
            "The child-session view is not active.");
    }

    private static uint GetCurrentProcessSessionId()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return unchecked((uint)process.SessionId);
    }

    private sealed class RdpSessionView(
        DesktopSessionWindow window,
        RdpChildSessionHost host,
        Dispatcher dispatcher,
        Action<RdpSessionView> removeView) : IChildSessionConnection
    {
        private int _disconnectStarted;
        private int _disposed;

        public uint SessionId { get; set; }

        public Task ConnectAsync(
            int width,
            int height,
            CancellationToken cancellationToken) =>
            host.ConnectAsync(width, height, cancellationToken);

        public Task ShowAsync(CancellationToken cancellationToken) =>
            dispatcher.InvokeAsync(
                () =>
                {
                    window.ShowActivated = false;
                    if (!window.IsVisible)
                        window.Show();
                },
                DispatcherPriority.Normal,
                cancellationToken).Task;

        public Task HideAsync(CancellationToken cancellationToken) =>
            dispatcher.InvokeAsync(
                () =>
                {
                    if (window.IsVisible)
                        window.Hide();
                },
                DispatcherPriority.Normal,
                cancellationToken).Task;

        public async Task DisconnectAsync(
            CancellationToken cancellationToken)
        {
            await dispatcher.InvokeAsync(
                () =>
                {
                    if (Interlocked.Exchange(ref _disconnectStarted, 1) != 0)
                        return;
                    try
                    {
                        host.Disconnect();
                    }
                    finally
                    {
                        if (window.IsVisible)
                            window.Hide();
                    }
                },
                DispatcherPriority.Normal,
                cancellationToken).Task.ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            try
            {
                await DisconnectAsync(CancellationToken.None)
                    .ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    await dispatcher.InvokeAsync(
                        () =>
                        {
                            window.AllowClose();
                            try { window.Close(); }
                            finally { host.DisposeAsync().GetAwaiter().GetResult(); }
                        },
                        DispatcherPriority.Normal).Task.ConfigureAwait(false);
                }
                finally { removeView(this); }
            }
        }
    }
}
