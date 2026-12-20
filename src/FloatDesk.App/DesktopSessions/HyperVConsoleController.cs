using System.Diagnostics;
using System.Runtime.InteropServices;
using FloatDesk.Windows.DesktopSessions;
using FloatDesk.App.Views;
using System.Windows;

namespace FloatDesk.App.DesktopSessions;

internal sealed class HyperVConsoleController : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, ConsoleEntry> _windows = [];
    private readonly CancellationTokenSource _shutdown = new();
    public Action<string>? FallbackReported { get; set; }
    internal static bool CanUseNativeFallback(Exception error) => error is DesktopSessionOperationException { Code: "GuestOperationFailed" };

    public async Task ShowAsync(Guid vmId, int width, int height, IReadOnlyList<string> sharedPaths, Func<Task<string>> onClosed, CancellationToken cancellationToken,
        Func<int, int, Task>? saveResolution = null, Action? openSettings = null, Guid? environmentId = null, bool useSavedLogin = true,
        bool refreshSharingOnly = false)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Rect? previousBounds = null;
            if (refreshSharingOnly && !_windows.ContainsKey(vmId)) return;
            if (_windows.TryGetValue(vmId, out var existing))
            {
                if (refreshSharingOnly && (existing.Process.HasExited || existing.Window.IsConsoleClosed)) return;
                if (!existing.Process.HasExited)
                {
                    if (existing.Window.IsConsoleClosed)
                        throw new InvalidOperationException("分身控制台正在执行关闭策略，请稍后重试。");
                    if (SameSharedPaths(existing.Paths, sharedPaths))
                    {
                        if (!refreshSharingOnly) await Application.Current.Dispatcher.InvokeAsync(() =>
                        {
                            existing.Window.WindowState = WindowState.Normal;
                            existing.Window.Show();
                            existing.Window.Activate();
                        });
                        return;
                    }
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        if (!existing.Window.PowerOperationCompletion.IsCompleted)
                            throw new InvalidOperationException("控制台正在执行电源操作，请稍后重试共享。");
                        previousBounds = new Rect(existing.Window.Left, existing.Window.Top, existing.Window.ActualWidth, existing.Window.ActualHeight);
                        existing.Window.SkipClosePolicy = true;
                        existing.Window.Close();
                        if (!existing.Window.IsConsoleClosed)
                        {
                            existing.Window.SkipClosePolicy = false;
                            throw new InvalidOperationException("控制台暂时无法重连，请稍后重试。");
                        }
                    });
                }
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (existing.Window.IsConsoleClosed) return;
                    existing.Window.SkipClosePolicy = true;
                    existing.Window.Close();
                    if (!existing.Window.IsConsoleClosed)
                    {
                        existing.Window.SkipClosePolicy = false;
                        throw new InvalidOperationException("分身控制台正在执行电源操作，请稍后重试。");
                    }
                });
                await existing.Closed.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
                existing.Process.Dispose();
                _windows.Remove(vmId);
            }
            var machines = await new HyperVVirtualMachineManager().ListAsync(cancellationToken).ConfigureAwait(false);
            var vm = machines.FirstOrDefault(item => item.Id == vmId)
                ?? throw new InvalidOperationException("目标 Hyper-V 虚拟机不存在，请刷新环境配置。");
            cancellationToken.ThrowIfCancellationRequested();
            var sharing = HyperVSharedDriveLease.Create(sharedPaths);
            Process process;
            AuthenticatedRdpConnection? authenticated = null;
            string? fallbackNotice = null;
            try
            {
                using var saved = useSavedLogin ? new WindowsGuestCredentialStore().Load(vmId) : null;
                if (saved is not null)
                {
                    try { authenticated = await AuthenticatedRdpConnection.CreateAsync(vmId, width, height, sharing.Drives, cancellationToken).ConfigureAwait(false); }
                    catch (DesktopSessionOperationException error) when (CanUseNativeFallback(error))
                    {
                        fallbackNotice = "自动登录入口未就绪，已回退原生控制台，可手动登录。请在高级设置检查来宾凭据和远程桌面组件；无需重装宿主 Hyper-V。";
                        FallbackReported?.Invoke(error.Message.Contains("GuestRdpProviderUnavailable", StringComparison.Ordinal) ? "GuestRdpProviderUnavailable" :
                            error.Message.Contains("8004100e", StringComparison.OrdinalIgnoreCase) ? "GuestWmiNamespaceUnavailable" : error.Code);
                    }
                }
                if (authenticated is not null)
                    process = Process.Start(authenticated.StartInfo) ?? throw new InvalidOperationException("无法启动认证桌面客户端。");
                else
                {
                    await new PowerShellHyperVHost().RunScriptForManagementAsyncCore(
                        HyperVConsoleSettings.BuildDisplayScript(vmId, width, height, sharing.Drives), cancellationToken).ConfigureAwait(false);
                    process = Process.Start(HyperVVirtualMachineManager.BuildVmConnectCommand(vm.Name, embedded: true))
                    ?? throw new InvalidOperationException("无法打开 Hyper-V 控制台，请检查管理工具。");
                }
            }
            catch { authenticated?.Dispose(); sharing.Dispose(); throw; }
            HyperVConsoleWindow? window = null;
            var windowClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    window = new HyperVConsoleWindow(vmId, vm.Name, process, width, height);
                    window.OpenSettings = openSettings;
                    // The close action runs while this window is still open, so a failed save can be
                    // shown and retried instead of being inferred from the console process exit code.
                    window.ApplyClosePolicyAsync = onClosed;
                    window.Closed += (_, _) => windowClosed.TrySetResult();
                    if (fallbackNotice is not null) window.AuthenticationNotice = fallbackNotice;
                    if (authenticated is not null)
                    {
                        window.AuthenticationNotice = $"认证连接 · 首次核对 {authenticated.GuestComputerName} 证书，指纹 {authenticated.CertificateFingerprint}";
                        process.OutputDataReceived += (_, args) =>
                        {
                            if (args.Data == "RdpLoginComplete") Application.Current.Dispatcher.BeginInvoke(() =>
                            {
                                if (!window.IsConsoleClosed) window.AuthenticationNotice = null;
                            });
                        };
                        process.ErrorDataReceived += (_, args) =>
                        {
                            if (args.Data is { Length: < 160 } error && error.StartsWith("Rdp", StringComparison.Ordinal))
                                Application.Current.Dispatcher.BeginInvoke(() => { if (!window.IsConsoleClosed) window.NativeStartupError = error; });
                        };
                        process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    }
                    if (environmentId is { } envId)
                        window.RepairNetworkAsync = progress => new HyperVNetworkRepair().RepairAsync(vmId, envId, progress, _shutdown.Token);
                    window.SaveDisplayAsync = async (newWidth, newHeight) =>
                    {
                        await new PowerShellHyperVHost().RunScriptForManagementAsyncCore(
                            HyperVConsoleSettings.BuildDisplayScript(vmId, newWidth, newHeight, sharing.Drives), _shutdown.Token);
                        if (saveResolution is not null) await saveResolution(newWidth, newHeight);
                        width = newWidth; height = newHeight;
                    };
                    if (previousBounds is { } bounds)
                    {
                        window.WindowStartupLocation = WindowStartupLocation.Manual;
                        window.Left = bounds.Left; window.Top = bounds.Top;
                        window.Width = bounds.Width; window.Height = bounds.Height;
                    }
                    window.Show();
                });
                await window!.Attached.ConfigureAwait(false);
            }
            catch
            {
                authenticated?.Dispose(); sharing.Dispose();
                if (!process.HasExited && !process.CloseMainWindow()) process.Kill();
                if (window is null) process.Dispose();
                else await Application.Current.Dispatcher.InvokeAsync(() => window.Closed += (_, _) => process.Dispose());
                throw;
            }
            var entry = new ConsoleEntry(process, sharing, window!, authenticated, sharedPaths.ToArray(),
                (paths, token) => ShowAsync(vmId, width, height, paths, onClosed, token, saveResolution, openSettings, environmentId, useSavedLogin, refreshSharingOnly: true));
            _windows[vmId] = entry;
            _ = ObserveCloseAsync(vmId, entry, windowClosed.Task);
        }
        finally { _gate.Release(); }
    }

    internal static bool SameSharedPaths(IReadOnlyList<string> left, IReadOnlyList<string> right) =>
        left.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(right);

    public async Task RefreshSharingAsync(Guid vmId, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        ConsoleEntry? entry;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _windows.TryGetValue(vmId, out entry);
            if (entry is not null && (entry.Process.HasExited || entry.Window.IsConsoleClosed))
                entry = null;
        }
        finally { _gate.Release(); }
        if (entry is not null)
            await entry.Reopen(paths, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        foreach (var entry in _windows.Values)
        {
            // Application shutdown must not cancel its own close to save a virtual machine the
            // user did not ask to stop; the window closes without applying the close policy.
            entry.Window.SkipClosePolicy = true;
            Application.Current.Dispatcher.Invoke(entry.Window.Close);
            entry.Sharing.Dispose(); entry.Process.Dispose();
            entry.Authenticated?.Dispose();
        }
        _windows.Clear();
        _gate.Dispose();
        _shutdown.Dispose();
    }

    private async Task ObserveCloseAsync(Guid vmId, ConsoleEntry entry, Task windowClosed)
    {
        var token = _shutdown.Token;
        try
        {
            await windowClosed.WaitAsync(token).ConfigureAwait(false);
            await entry.Window.PowerOperationCompletion.ConfigureAwait(false);
            using var exitDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            exitDeadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await entry.Process.WaitForExitAsync(exitDeadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && exitDeadline.IsCancellationRequested)
            {
                // Only the client launched by this controller is owned by this entry.
                if (!entry.Process.HasExited)
                {
                    entry.Process.Kill();
                    await entry.Process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
        catch (System.ComponentModel.Win32Exception) { }
        catch (TimeoutException) { }
        finally { entry.Authenticated?.Dispose(); entry.Sharing.Dispose(); entry.Closed.TrySetResult(); }

        try
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (_windows.TryGetValue(vmId, out var current) && ReferenceEquals(current, entry))
                {
                    _windows.Remove(vmId);
                    entry.Process.Dispose();
                }
            }
            finally { _gate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (token.IsCancellationRequested) { }
    }

    private sealed class ConsoleEntry(Process process, HyperVSharedDriveLease sharing, HyperVConsoleWindow window, AuthenticatedRdpConnection? authenticated,
        IReadOnlyList<string> paths, Func<IReadOnlyList<string>, CancellationToken, Task> reopen)
    {
        public IReadOnlyList<string> Paths { get; } = paths;
        public Func<IReadOnlyList<string>, CancellationToken, Task> Reopen { get; } = reopen;
        public Process Process { get; } = process;
        public HyperVSharedDriveLease Sharing { get; } = sharing;
        public HyperVConsoleWindow Window { get; } = window;
        public AuthenticatedRdpConnection? Authenticated { get; } = authenticated;
        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

}
