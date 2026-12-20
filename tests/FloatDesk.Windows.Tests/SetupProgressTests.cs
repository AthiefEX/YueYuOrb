using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class SetupProgressTests
{
    [Theory]
    [InlineData("PROGRESS:Role:37.5", true)]
    [InlineData("PROGRESS:Role:NaN", false)]
    [InlineData("PROGRESS:Role:101", false)]
    [InlineData("password=private", false)]
    public void OnlyBoundedNativePercentagesAreAccepted(string line, bool expected)
    {
        Assert.Equal(expected, SetupProgress.TryParse(line, out var progress));
        if (expected) Assert.Equal(37.5, progress!.Percent);
    }
    [Fact]
    public void StageWithoutMeasurementIsIndeterminate()
    {
        Assert.True(SetupProgress.TryParse("STAGE:Verify", out var progress));
        Assert.Null(progress!.Percent);
    }
}
