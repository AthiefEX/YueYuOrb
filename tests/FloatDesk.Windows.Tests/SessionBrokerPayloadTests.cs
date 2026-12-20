using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

public sealed class SessionBrokerPayloadTests
{
    [Fact]
    public void ServicePresenceCannotHideChangedAgentOrBrokerPayload()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuBrokerPayload-" + Guid.NewGuid().ToString("N"));
        var packaged = Path.Combine(root, "package"); var installed = Path.Combine(root, "installed");
        try
        {
            foreach (var name in SessionBrokerPayload.RequiredFiles)
                foreach (var folder in new[] { packaged, installed })
                { var file = Path.Combine(folder, name); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "fixture"); }
            Assert.True(SessionBrokerPayload.Matches(packaged, installed));
            File.WriteAllText(Path.Combine(installed, "agent", "YueYuOrb.SessionAgent.dll"), "old-version");
            Assert.False(SessionBrokerPayload.Matches(packaged, installed));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
