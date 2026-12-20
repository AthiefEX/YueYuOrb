using System.Globalization;

namespace FloatDesk.Windows.Diagnostics;

/// <summary>A measured percentage belongs to one phase, never to the whole installation.</summary>
public sealed record SetupProgress(string Stage, double? Percent)
{
    public static bool TryParse(string line, out SetupProgress? progress)
    {
        progress = null;
        if (line.Length > 100) return false;
        var parts = line.Split(':');
        if (parts.Length < 2 || !IsStage(parts[1])) return false;
        if (parts is ["STAGE", _]) { progress = new(parts[1], null); return true; }
        if (parts is ["PROGRESS", _, var value] &&
            double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent) &&
            double.IsFinite(percent) && percent is >= 0 and <= 100)
        { progress = new(parts[1], percent); return true; }
        return false;
    }

    private static bool IsStage(string value) => value is "Role" or "Tools" or "PowerShell" or "Boot" or "Verify" or "Network";
}
