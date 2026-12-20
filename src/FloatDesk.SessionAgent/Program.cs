using FloatDesk.Windows.DesktopSessions;
using System.Security.Cryptography;

namespace FloatDesk.SessionAgent;

internal static class Program
{
    private static async Task<int> Main(string[] arguments)
    {
        try
        {
            if (arguments is ["--hyperv-guest"])
                return await HyperVGuestHost.RunAsync(provision: false);
            if (arguments is ["--hyperv-provision"])
                return await HyperVGuestHost.RunAsync(provision: true);
            if (arguments is ["--hyperv-configure"])
                return await HyperVGuestHost.RunAsync(provision: true, configureOnly: true);
            if (arguments is ["--child-state"])
                return ReportChildSessionState();
            if (arguments.Length >= 3 && arguments[0] == "--guard-startup-app" && arguments[2] == "--")
                return StartupApplicationGuard.Run(arguments[1], arguments.Skip(3).ToArray());
            if (arguments is ["--probe-child-v2", var pipeName])
            {
                if (!pipeName.StartsWith("YueYuOrb.ParentProbe.", StringComparison.Ordinal))
                    return 2;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await using var pipe = new System.IO.Pipes.NamedPipeClientStream(
                    ".", pipeName, System.IO.Pipes.PipeDirection.Out, System.IO.Pipes.PipeOptions.Asynchronous);
                await pipe.ConnectAsync(timeout.Token);
                var native = new ChildSessionNative();
                using var current = System.Diagnostics.Process.GetCurrentProcess();
                var result = await ParentChildSessionProbe.QueryAsync(native, checked((uint)current.SessionId), timeout.Token);
                var bytes = ParentChildSessionProbe.Encode(result);
                await pipe.WriteAsync(bytes, timeout.Token);
                return 0;
            }
            var options = SessionAgentOptions.Parse(arguments);
            var encodedSecret = await Console.In.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(encodedSecret))
                return 2;
            var secret = Convert.FromBase64String(encodedSecret);
            if (secret.Length != SessionProtocol.BootstrapSecretSize)
            {
                CryptographicOperations.ZeroMemory(secret);
                return 2;
            }

            try
            {
                using var scriptRunner = new JobObjectScriptRunner();
                var executor = new AutomationStepExecutor(
                    new WindowsSessionAutomationBackend(
                        expectedSessionId: options.Binding.WindowsSessionId,
                        hostSessionId: options.HostWindowsSessionId),
                    scriptRunner,
                    new FloatDesk.Core.Contracts.SystemClock(),
                    executable => StartupApplicationGuard.IsRunningInSession(
                        executable,
                        options.HostWindowsSessionId) ||
                    StartupApplicationGuard.IsRunningInSession(
                        executable,
                        options.Binding.WindowsSessionId));
                await SessionAgentServer.RunAsync(
                    options,
                    secret,
                    executor);
                return 0;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException)
        {
            return 2;
        }
    }

    /// <summary>
    /// One line per fact about this machine's child-session support. Support asks for it when a launch
    /// fails on someone else's PC: the settings page shows the same facts, and this is the version that
    /// can be pasted into a message.
    /// </summary>
    private static int ReportChildSessionState()
    {
        var native = new ChildSessionNative();
        Console.WriteLine($"supportsChildSessions={native.SupportsChildSessions}");
        var present = native.TryGetChildSessionId(out var childId);
        Console.WriteLine(
            $"childSession={(present ? childId.ToString() : "none")}");
        Console.WriteLine(native.TryGetEnabled(out var enabled)
            ? $"childSessionsEnabled={enabled}"
            : "childSessionsEnabled=unknown");
        var error = native.LastChildSessionQueryError;
        Console.WriteLine($"queryError={error}" +
            (error is 0 ? string.Empty : $" ({ChildSessionQueryFailure.Describe(error)})"));
        Console.WriteLine($"os={Environment.OSVersion.Version}");
        return 0;
    }
}
