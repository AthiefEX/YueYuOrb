using System.Diagnostics;

namespace FloatDesk.Windows.Diagnostics;

public static class EnvironmentRestart
{
    public static ProcessStartInfo CreateCommand()
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
        { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        start.ArgumentList.Add("/r"); start.ArgumentList.Add("/t"); start.ArgumentList.Add("0");
        return start;
    }
}
