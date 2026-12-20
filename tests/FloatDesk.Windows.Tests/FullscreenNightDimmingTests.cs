using FloatDesk.Windows.Brightness;

namespace FloatDesk.Windows.Tests;

public sealed class FullscreenNightDimmingTests
{
    [Fact]
    public void ComposesExistingColorEffectAndRestoresExactBaseline()
    {
        var api = new FakeColorApi();
        api.Current[20] = .1f;
        var baseline = api.Current.ToArray();
        using var dimmer = new FullscreenNightDimming(api);
        Assert.True(dimmer.TryApply(60));
        Assert.Equal(.4f, api.Current[0], 5);
        Assert.Equal(.04f, api.Current[20], 5);
        Assert.Equal(1f, api.Current[18]);
        Assert.True(dimmer.TryApply(20));
        Assert.Equal(.8f, api.Current[0], 5); // No cumulative multiplication.
        dimmer.Restore();
        Assert.Equal(baseline, api.Current);
    }

    [Fact]
    public void NeverOverwritesAnotherApplicationsLaterEffect()
    {
        var api = new FakeColorApi();
        using var dimmer = new FullscreenNightDimming(api);
        Assert.True(dimmer.TryApply(40));
        api.Current[0] = .77f;
        var foreign = api.Current.ToArray();
        Assert.False(dimmer.TryApply(50));
        dimmer.Restore();
        Assert.Equal(foreign, api.Current);
    }

    [Fact]
    public void FailureReleasesInitializationAndCanFallBackWithoutAnEffect()
    {
        var api = new FakeColorApi { RejectWrites = true };
        using var dimmer = new FullscreenNightDimming(api);
        Assert.False(dimmer.TryApply(50));
        Assert.False(dimmer.IsActive);
        Assert.Equal(1, api.UninitializeCount);
    }

    [Fact]
    public void ResumeTakesANewBaselineAndDisposeIsIdempotent()
    {
        var api = new FakeColorApi();
        var dimmer = new FullscreenNightDimming(api);
        Assert.True(dimmer.TryApply(40));
        dimmer.Restore();
        api.Current[0] = .8f;
        Assert.True(dimmer.TryApply(50));
        Assert.Equal(.4f, api.Current[0], 5);
        dimmer.Dispose(); dimmer.Dispose();
        Assert.Equal(.8f, api.Current[0], 5);
        Assert.False(dimmer.TryApply(40));
    }

    private sealed class FakeColorApi : IFullscreenColorApi
    {
        public float[] Current { get; private set; } = Enumerable.Range(0,25).Select(i => i % 6 == 0 ? 1f : 0f).ToArray();
        public bool RejectWrites { get; init; }
        public int UninitializeCount { get; private set; }
        public bool Initialize() => true;
        public void Uninitialize() => UninitializeCount++;
        public bool TryGet(out float[] value) { value = Current.ToArray(); return true; }
        public bool TrySet(float[] value) { if (RejectWrites) return false; Current = value.ToArray(); return true; }
    }
}
