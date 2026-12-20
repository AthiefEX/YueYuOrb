using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class ChildSessionNativeProbeTests
{
    [Theory]
    [InlineData(0,0)]
    [InlineData(1168,0)]
    [InlineData(5,5)]
    [InlineData(87,87)]
    [InlineData(1722,1722)]
    public void FailedNativeExistenceQueryPreservesOnlyRealErrors(int nativeError,int expected)
    {
        var native=new ChildSessionNative(()=> (false,uint.MaxValue,nativeError),_=> (true,0));
        Assert.False(native.TryGetChildSessionId(out _));
        Assert.Equal(expected,native.LastChildSessionQueryError);
    }

    [Fact]
    public void RefusedValidationDoesNotBecomeAnAbsentSessionAndNextSuccessClearsError()
    {
        var allowed=false;
        var native=new ChildSessionNative(()=> (true,42u,0),_=> (allowed,allowed?0:5));
        Assert.False(native.TryGetChildSessionId(out _));Assert.Equal(5,native.LastChildSessionQueryError);
        allowed=true;
        Assert.True(native.TryGetChildSessionId(out var id));Assert.Equal(42u,id);Assert.Equal(0,native.LastChildSessionQueryError);
    }
}
