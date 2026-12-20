using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace FloatDesk.Windows.DesktopSessions;

/// <summary>Fixed-purpose elevation. Network changes start only after both peers validate the handshake.</summary>
public static class HyperVNetworkSetupElevation
{
    private const string Prefix = "YueYuHyperVNetwork-";
    public static async Task<HyperVNetworkSetupResult> PrepareAsync(Guid? adapter, CancellationToken token)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return await new HyperVNetworkSetup().PrepareAsync(adapter, token).ConfigureAwait(false);
        var name = Prefix + Guid.NewGuid().ToString("N");
        var security = new PipeSecurity(); security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            security.AddAccessRule(new PipeAccessRule(sid, PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
        using var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            4096, 4096, security, HandleInheritability.None);
        using var current = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in new[] { "--hyperv-network-helper", name, Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
            current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture), adapter?.ToString("D") ?? "-" }) start.ArgumentList.Add(argument);
        Process? process;
        try { process = await Task.Run(() => Process.Start(start), token).ConfigureAwait(false); }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { return new("Cancelled"); }
        using var helper = process ?? throw new IOException("NetworkHelperUnavailable");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromMinutes(4));
        await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) || pid != helper.Id) throw new UnauthorizedAccessException("NetworkHelperIdentityRejected");
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
        if (await ReadLineAsync(reader, timeout.Token).ConfigureAwait(false) != "READY/1") throw new InvalidDataException("NetworkHelperProtocolRejected");
        await writer.WriteLineAsync("CREATE".AsMemory(), timeout.Token).ConfigureAwait(false);
        var reply = await ReadLineAsync(reader, timeout.Token).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<HyperVNetworkSetupResult>(reply) ?? throw new InvalidDataException("NetworkHelperEmptyReply");
        await helper.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        if (helper.ExitCode != 0) throw new IOException("NetworkHelperExitedWithError");
        return result;
    }

    public static async Task<int> RunHelperAsync(string[] arguments)
    {
        if (arguments.Length != 5 || arguments[0] != "--hyperv-network-helper" || !arguments[1].StartsWith(Prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(arguments[1][Prefix.Length..], "N", out _) || !int.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var parentId) || parentId <= 0 ||
            !long.TryParse(arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out var started) || started <= 0) return 87;
        Guid? adapter = null;
        if (arguments[4] != "-")
        {
            if (!Guid.TryParseExact(arguments[4], "D", out var parsed) || parsed == Guid.Empty) return 87;
            adapter = parsed;
        }
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
        try
        {
            using var parent = Process.GetProcessById(parentId);
            if (!ValidateParent(parent, started, Environment.ProcessPath!)) return 5;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            using var pipe = new NamedPipeClientStream(".", arguments[1], PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(10000, timeout.Token).ConfigureAwait(false);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != parentId) return 5;
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
            await writer.WriteLineAsync("READY/1".AsMemory(), timeout.Token).ConfigureAwait(false);
            if (await ReadLineAsync(reader, timeout.Token).ConfigureAwait(false) != "CREATE" || parent.HasExited) return 5;
            HyperVNetworkSetupResult result;
            try { result = await new HyperVNetworkSetup().PrepareAsync(adapter, timeout.Token).ConfigureAwait(false); }
            catch (Exception error) { result = new("CreationFailed", ErrorType: error.GetType().Name, HResult: error.HResult); }
            await writer.WriteLineAsync(JsonSerializer.Serialize(result).AsMemory(), timeout.Token).ConfigureAwait(false);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or OperationCanceledException)
        { return 1; }
    }

    internal static bool ValidateParent(Process parent, long started, string image) => !parent.HasExited &&
        parent.StartTime.ToUniversalTime().Ticks == started && string.Equals(parent.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase);

    private static async Task<string> ReadLineAsync(StreamReader reader, CancellationToken token)
    {
        var text = new StringBuilder(); var buffer = new char[1];
        while (text.Length <= 256 * 1024)
        {
            if (await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false) == 0) throw new EndOfStreamException("NetworkHelperDisconnected");
            if (buffer[0] == '\n') return text.ToString().TrimEnd('\r');
            text.Append(buffer[0]);
        }
        throw new InvalidDataException("NetworkHelperReplyTooLarge");
    }

    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);
}
