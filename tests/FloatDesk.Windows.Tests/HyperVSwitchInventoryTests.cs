using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class HyperVSwitchInventoryTests
{
    [Theory]
    [InlineData("ModuleUnavailable", "管理工具")]
    [InlineData("NoSwitches", "没有")]
    [InlineData("VmmsNotRunning", "服务")]
    public async Task MissingComponentsAndEmptyNetworkAreDifferentOutcomes(string code, string description)
    {
        var manager = new HyperVResourceManager((_, _) => Task.FromResult("{\"code\":\"" + code + "\",\"switches\":[]}"));
        var result = await manager.InspectSwitchesAsync(CancellationToken.None);
        Assert.Equal(code, result.Code); Assert.False(result.Ready); Assert.Empty(result.Switches);
        Assert.Contains(description, result.Description);
    }

    [Fact]
    public async Task ActualSwitchNamesAreReturnedAndReadinessDoesNotInventASwitch()
    {
        var manager = new HyperVResourceManager((_, _) => Task.FromResult("{\"code\":\"Ready\",\"switches\":[{\"name\":\"Default Switch\",\"type\":\"Internal\"}]}"));
        var result = await manager.InspectSwitchesAsync(CancellationToken.None);
        Assert.True(result.Ready); Assert.Equal("Default Switch", Assert.Single(result.Switches).Name);
    }

    [Fact]
    public async Task EmptySuccessIsNotReadyAndTechnicalFailureMetadataIsPreserved()
    {
        var manager = new HyperVResourceManager((_, _) => Task.FromResult("{\"code\":\"Ready\",\"switches\":[]}"));
        var result = await manager.InspectSwitchesAsync(CancellationToken.None);
        Assert.False(result.Ready); Assert.Equal("NoSwitches", result.Code);
        manager = new HyperVResourceManager((_, _) => Task.FromResult("{\"code\":\"QueryFailed\",\"switches\":[],\"errorType\":\"UnauthorizedAccessException\",\"hresult\":-2147024891}"));
        result = await manager.InspectSwitchesAsync(CancellationToken.None);
        Assert.Equal("UnauthorizedAccessException", result.ErrorType); Assert.Equal(-2147024891, result.HResult);
        Assert.DoesNotContain("UnauthorizedAccessException", result.Description);
    }
}
