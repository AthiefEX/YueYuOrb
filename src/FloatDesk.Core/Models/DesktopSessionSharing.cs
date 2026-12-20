namespace FloatDesk.Core.Models;

public static class DesktopSessionSharing
{
    public static DesktopSessionSettings UpdatePreferences(DesktopSessionSettings current, EnvironmentProfile source)
    {
        var target = current.Environments.FirstOrDefault(item => item.Id == source.Id);
        if (target is null || target.Backend != DesktopSessionBackendKind.HyperV || source.Backend != target.Backend ||
            !string.Equals(target.BackendProfileId, source.BackendProfileId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The shared virtual machine environment changed. Reload its settings.");
        return current with { Environments = current.Environments.Select(item => item.Id == source.Id ? CopyPreferences(item, source) : item).ToArray() };
    }

    public static IReadOnlyList<string> ActivePaths(EnvironmentProfile profile) => !profile.HostSharingEnabled ? [] :
        profile.HostSharedPaths.Except(profile.DisabledHostSharedPaths, StringComparer.OrdinalIgnoreCase).ToArray();

    public static EnvironmentProfile CopyPreferences(EnvironmentProfile target, EnvironmentProfile source) => target with
    {
        HostSharingEnabled = source.HostSharingEnabled,
        HostSharedPaths = source.HostSharedPaths.ToArray(),
        DisabledHostSharedPaths = source.DisabledHostSharedPaths.ToArray()
    };
}
