using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class EnvironmentRestartTests
{
    private static readonly string[] ExpectedArguments = ["/r", "/t", "0"];
    [Fact]
    public void RestartNeverForcesUnsavedAppsOrUsesADelayedImplicitForce()
    {
        var command = EnvironmentRestart.CreateCommand();
        Assert.True(Path.IsPathFullyQualified(command.FileName));
        Assert.Equal("runas", command.Verb);
        Assert.Equal(ExpectedArguments, command.ArgumentList);
        Assert.DoesNotContain("/f", command.ArgumentList);
    }
}
