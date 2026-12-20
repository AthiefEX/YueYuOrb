using System.Text.Json;
using System.Text.Json.Nodes;
using FloatDesk.Core.Models;

namespace FloatDesk.Infrastructure.Settings;

public static class SettingsMigrator
{
    public static AppSettings Deserialize(string json, JsonSerializerOptions options)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("SchemaVersion", out var schema) &&
            !document.RootElement.TryGetProperty("schemaVersion", out schema))
        {
            throw new InvalidDataException("Settings schema version is missing.");
        }

        var version = schema.GetInt32();
        if (version > AppSettings.CurrentSchemaVersion)
            throw new NewerSettingsVersionException(version);
        if (version < 1)
            throw new InvalidDataException("Settings schema version is invalid.");

        var compatible = JsonNode.Parse(json);
        if (compatible is JsonObject root && root.FirstOrDefault(property =>
                string.Equals(property.Key, "hotkeys", StringComparison.OrdinalIgnoreCase)).Value is JsonObject savedHotkeys)
        {
            foreach (var key in savedHotkeys.Select(property => property.Key).ToArray())
                if (!Enum.TryParse<HotkeyAction>(key, ignoreCase: true, out var action) || !Enum.IsDefined(action))
                    savedHotkeys.Remove(key);
        }
        if (compatible is JsonObject settingsRoot &&
            !settingsRoot.Any(property => string.Equals(
                property.Key,
                "desktopSessions",
                StringComparison.OrdinalIgnoreCase)))
        {
            settingsRoot["desktopSessions"] = JsonSerializer.SerializeToNode(
                DesktopSessionSettings.CreateDefault(),
                options);
        }
        if (compatible is JsonObject browserSettingsRoot &&
            !browserSettingsRoot.Any(property => string.Equals(
                property.Key,
                "browserReleaseOnClose",
                StringComparison.OrdinalIgnoreCase)))
        {
            // Older profiles did not have a release policy; prefer reclaiming native browser resources.
            browserSettingsRoot["browserReleaseOnClose"] = true;
        }
        var result = compatible.Deserialize<AppSettings>(options)
            ?? throw new InvalidDataException("Settings JSON was empty.");
        if (result.CustomBackground is { } background && result.Assistant?.Window is { } assistantWindow &&
            compatible is JsonObject backgroundRoot &&
            (backgroundRoot.FirstOrDefault(property => string.Equals(property.Key, "customBackground", StringComparison.OrdinalIgnoreCase)).Value is not JsonObject savedBackground ||
             !savedBackground.Any(property => string.Equals(property.Key, "assistant", StringComparison.OrdinalIgnoreCase))))
        {
            result = result with
            {
                CustomBackground = background with
                {
                    Assistant = new() { Enabled = assistantWindow.BackgroundEnabled, Opacity = assistantWindow.BackgroundOpacity }
                }
            };
        }

        var hotkeys = new Dictionary<HotkeyAction, HotkeyChord>(result.Hotkeys);
        var defaultHotkeys = AppSettings.CreateDefault().Hotkeys;
        foreach (var action in new[]
                 {
                     HotkeyAction.TranslateSelection,
                     HotkeyAction.TranslateRegion,
                     HotkeyAction.ToggleSubtitles,
                     HotkeyAction.ExtractRegionText,
                     HotkeyAction.ToggleBrowserInteraction
                 })
        {
            hotkeys.TryAdd(action, defaultHotkeys[action]);
        }
        result = result with { Hotkeys = hotkeys };
        var errors = SettingsValidator.Validate(result);
        if (errors.Count > 0)
            throw new InvalidDataException(string.Join(" ", errors));
        return result;
    }
}

internal sealed class NewerSettingsVersionException(int version) :
    IOException($"Settings schema {version} was created by a newer app version.")
{
    public int Version { get; } = version;
}
