using System.Buffers.Binary;

namespace FloatDesk.Windows.DesktopSessions;

public sealed record ParentChildSessionProbeResult(uint ParentSessionId, bool Present, uint ChildSessionId, int NativeError);

public static class ParentChildSessionProbe
{
    public const int FrameSize = 20;
    private const uint Magic = 0x32504259; // YBP2, distinguish from the legacy four-byte result.
    public static byte[] Encode(ParentChildSessionProbeResult result)
    {
        var bytes = new byte[FrameSize];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), result.ParentSessionId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), result.ChildSessionId);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), result.NativeError);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), result.Present ? 1u : 0u);
        return bytes;
    }
    public static ParentChildSessionProbeResult Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != FrameSize || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic)
            throw new InvalidOperationException("ParentProbeProtocolMismatch");
        var parent = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        var child = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var error = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        var present = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
        if (parent is 0 or uint.MaxValue || error < 0 || present > 1 ||
            (present == 1 && (child is 0 or uint.MaxValue || error != 0)) || (present == 0 && child != uint.MaxValue))
            throw new InvalidOperationException("ParentProbeProtocolMismatch");
        return new(parent, present == 1, child, error);
    }
    public static void Validate(ParentChildSessionProbeResult result, uint parent, uint requested)
    {
        var code = result.ParentSessionId != parent ? "ParentProbePeerMismatch"
            : !result.Present ? result.NativeError == 0 ? "ParentProbeChildNotVisible" : "ParentProbeQueryFailed"
            : result.ChildSessionId != requested || result.ChildSessionId == parent ? "BrokerChildSessionMismatch" : null;
        if (code is null) return;
        throw new DesktopSessionOperationException(code, "BrokerParentProbe", code, result.NativeError)
        { ParentProbe = result, RequestedSessionId = requested };
    }
    public static async Task<ParentChildSessionProbeResult> QueryAsync(IChildSessionNative native, uint parent, CancellationToken token)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (native.TryGetChildSessionId(out var child)) return new(parent, true, child, 0);
            var error = native.LastChildSessionQueryError;
            // Retry only absence/transient creation. Access and other real failures are not hidden.
            if (error != 0 || System.Diagnostics.Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(2))
                return new(parent, false, uint.MaxValue, error);
            await Task.Delay(100, token).ConfigureAwait(false);
        }
    }
}
