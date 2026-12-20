using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.Windows.Tests;

public sealed class HyperVManagementDetectionTests
{
    [Fact]
    public void VersionedPowerShellModuleIsNotReportedAsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "YueYuModule-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root,"Hyper-V","2.0.0.0"));
            File.WriteAllText(Path.Combine(root,"Hyper-V","2.0.0.0","Hyper-V.psd1"), "fixture");
            Assert.True(WindowsEnvironmentHealth.HasHyperVModule(root));
            Assert.False(WindowsEnvironmentHealth.HasHyperVModule(Path.Combine(root,"missing")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
