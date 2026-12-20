using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.Infrastructure.Tests;

public sealed class EnvironmentFirstRunTests
{
    [Fact]
    public async Task AcknowledgementSurvivesRelaunchWithoutRecordingPrivateData()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYu-FirstRun-" + Guid.NewGuid().ToString("N"));
        try
        {
            var state = new EnvironmentFirstRunState(root);
            Assert.True(state.NeedsCheck);
            await state.AcknowledgeAsync(CancellationToken.None);
            Assert.False(new EnvironmentFirstRunState(root).NeedsCheck);
            Assert.Equal("1", File.ReadAllText(Path.Combine(root, "environment-check-v1.done")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
