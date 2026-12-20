using System.Runtime.InteropServices;

namespace FloatDesk.Windows.Brightness;

internal interface IFullscreenColorApi
{
    bool Initialize();
    void Uninitialize();
    bool TryGet(out float[] value);
    bool TrySet(float[] value);
}

/// <summary>Post-composition dimming. Does not change zoom, cursor visibility or input transforms.</summary>
public sealed class FullscreenNightDimming : IDisposable
{
    private readonly IFullscreenColorApi _api;
    private readonly Mutex? _mutex;
    private float[]? _baseline;
    private float[]? _applied;
    private bool _initialized, _claimed, _disposed;
    public bool IsActive => _applied is not null;

    public FullscreenNightDimming() : this(new NativeColorApi())
    { _mutex = new Mutex(false, @"Local\YueYuOrb.NightColorEffect.v1"); }

    internal FullscreenNightDimming(IFullscreenColorApi api) => _api = api;

    public bool TryApply(int percent)
    {
        if (_disposed) return false;
        if (!_initialized)
        {
            try { if (_mutex is not null && !_mutex.WaitOne(0)) return false; }
            catch (AbandonedMutexException) { }
            _claimed = _mutex is not null;
            if (!_api.Initialize()) { ReleaseClaim(); return false; }
            _initialized = true;
            if (!_api.TryGet(out _baseline) || !IsValid(_baseline)) { Restore(); return false; }
        }
        if (_applied is not null && (!_api.TryGet(out var current) || !Equal(current, _applied)))
            return false; // An accessibility tool took ownership; do not overwrite its transform.
        var effect = (float[])_baseline!.Clone();
        var factor = 1f - Math.Clamp(percent, 0, 90) / 100f;
        // Matrix is row-vector oriented. Compose on RGB output columns, including offsets.
        for (var row = 0; row < 5; row++)
            for (var column = 0; column < 3; column++) effect[row * 5 + column] *= factor;
        if (!_api.TrySet(effect)) { Restore(); return false; }
        _applied = effect;
        return true;
    }

    public void Restore()
    {
        if (_initialized)
        {
            if (_baseline is not null && _applied is not null && _api.TryGet(out var current) && Equal(current, _applied))
                _api.TrySet(_baseline);
            _api.Uninitialize();
        }
        _initialized = false; _baseline = null; _applied = null;
        ReleaseClaim();
    }

    private void ReleaseClaim()
    { if (_claimed) { _mutex!.ReleaseMutex(); _claimed = false; } }
    private static bool IsValid(float[] values) => values.Length == 25 && values.All(float.IsFinite);
    private static bool Equal(float[] left, float[] right) => left.Length == right.Length &&
        left.Zip(right).All(pair => Math.Abs(pair.First - pair.Second) < .00001f);

    public void Dispose()
    {
        if (_disposed) return;
        Restore(); _disposed = true; _mutex?.Dispose();
    }

    private sealed class NativeColorApi : IFullscreenColorApi
    {
        public bool Initialize()
        {
            try { return MagInitialize(); }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return false; }
        }
        public void Uninitialize() => _ = MagUninitialize();
        public bool TryGet(out float[] value)
        {
            var effect = new ColorEffect { Values = new float[25] };
            var result = MagGetFullscreenColorEffect(ref effect);
            value = effect.Values; return result;
        }
        public bool TrySet(float[] value)
        { var effect = new ColorEffect { Values = value }; return MagSetFullscreenColorEffect(ref effect); }
        [StructLayout(LayoutKind.Sequential)]
        private struct ColorEffect { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)] public float[] Values; }
        [DllImport("Magnification.dll")] private static extern bool MagInitialize();
        [DllImport("Magnification.dll")] private static extern bool MagUninitialize();
        [DllImport("Magnification.dll")] private static extern bool MagGetFullscreenColorEffect(ref ColorEffect effect);
        [DllImport("Magnification.dll")] private static extern bool MagSetFullscreenColorEffect(ref ColorEffect effect);
    }
}
