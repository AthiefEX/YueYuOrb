using System.Diagnostics;
using System.Security.Principal;

namespace FloatDesk.App;

internal static class AdministratorStartup
{
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static bool ShouldRelaunch(bool enabled, bool elevated) => enabled && !elevated;

    internal static ProcessStartInfo BuildStartInfo(string executable, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(executable)! };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        if (!start.ArgumentList.Contains("--admin-relaunch")) start.ArgumentList.Add("--admin-relaunch");
        return start;
    }
}
