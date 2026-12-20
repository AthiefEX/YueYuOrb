using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FloatDesk.App;
using FloatDesk.App.Views;
using FloatDesk.Core.Models;
using TabControl = System.Windows.Controls.TabControl;
using TabItem = System.Windows.Controls.TabItem;

namespace SettingsWindowProbe;

/// <summary>
/// Captures the desktop-session diagnostics page and prints the rows it shows. This is the page a user
/// is asked to read when a launch fails on their machine, so it has to name the problem and the fix
/// instead of repeating the launch error.
/// </summary>
internal static partial class Program
{
    private static string DesktopSessionDirectory =>
        Environment.GetEnvironmentVariable("FLOATDESK_PROBE_OUT") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.CurrentDirectory, "artifacts", "desktop-session-ui");

    private static async Task RunDesktopSessionUiProbeAsync()
    {
        Directory.CreateDirectory(DesktopSessionDirectory);
        var report = new StringBuilder();
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light })
        {
            ThemeService.Apply(theme);
            var settings = AppSettings.CreateDefault() with
            {
                General = new GeneralSettings(false, theme)
            };
            var window = new SettingsWindow(
                new FixedSettingsCoordinator(settings),
                new AppDataPaths(),
                currentAppPath: null,
                new NullCredentialStore(),
                new NullTranslationProviderFactory(),
                () => []);
            window.Show();
            await PumpAsync(500);

            var tabs = (TabControl?)typeof(SettingsWindow)
                .GetField(
                    "SettingsTabControl",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(window)
                ?? throw new InvalidOperationException("The settings window has no tab host.");
            var sessionTab = tabs.Items.OfType<TabItem>().FirstOrDefault(candidate =>
                System.Windows.Automation.AutomationProperties.GetName(candidate) == "桌面分身");
            if (sessionTab is null)
            {
                report.AppendLine($"# {theme}: the settings window has no 桌面分身 tab");
                window.Close();
                continue;
            }
            tabs.SelectedItem = sessionTab;
            await PumpAsync(500);
            window.UpdateLayout();

            // The page has its own strip: 本地分身与虚拟机 / 一键安装虚拟机 / 诊断. The rows live behind the
            // last one, so it has to be selected before anything is in the tree to capture.
            var sections = Descendants(window)
                .OfType<TabControl>()
                .FirstOrDefault(control => !ReferenceEquals(control, tabs));
            var diagnostics = sections?.Items
                .OfType<TabItem>()
                .FirstOrDefault(item =>
                    item.Header?.ToString()?.Contains("诊断", StringComparison.Ordinal) == true);
            if (sections is not null && diagnostics is not null)
            {
                sections.SelectedItem = diagnostics;
                await PumpAsync(500);
                window.UpdateLayout();
            }

            var shot = Path.Combine(DesktopSessionDirectory, $"settings-desktop-sessions-{theme}.png");
            CaptureProbeWindow(window, shot);
            report.AppendLine($"# {theme}");
            report.AppendLine();
            report.AppendLine("| row | state | detail |");
            report.AppendLine("|---|---|---|");
            // Each diagnostic renders as "name · state" followed by its detail, so the pairs are simply
            // adjacent text blocks in tree order.
            var texts = Descendants(window)
                .OfType<TextBlock>()
                .Select(block => block.Text)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToArray();
            for (var index = 0; index < texts.Length; index++)
            {
                var separator = texts[index].IndexOf(" · ", StringComparison.Ordinal);
                if (separator < 0)
                    continue;
                var detail = index + 1 < texts.Length ? texts[index + 1] : string.Empty;
                report.AppendLine(
                    $"| {texts[index][..separator]} | {texts[index][(separator + 3)..]} | {detail} |");
            }
            report.AppendLine();

            // The window would otherwise keep a visible handle on this thread and deactivate the next
            // window that activates.
            window.Close();
            await PumpAsync(200);
        }

        var path = Path.Combine(DesktopSessionDirectory, "desktop-sessions.md");
        File.WriteAllText(path, report.ToString());
        Console.WriteLine($"desktopSessions.report={path}");
    }
}
