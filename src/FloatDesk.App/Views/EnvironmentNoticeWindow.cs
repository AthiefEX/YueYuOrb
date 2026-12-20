using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using FloatDesk.Windows.Diagnostics;

namespace FloatDesk.App.Views;

internal enum EnvironmentNoticeChoice { Dismiss, Repair, Details }

internal sealed class EnvironmentNoticeWindow : Window
{
    public EnvironmentNoticeChoice Choice { get; private set; }
    public EnvironmentNoticeWindow(IReadOnlyList<EnvironmentHealthItem> issues, bool firstRun)
    {
        Title = firstRun ? "首次运行环境检查" : "功能环境需要修复";
        Width = 580; Height = Math.Min(340 + Math.Max(0, issues.Count - 1) * 82, Math.Min(600, SystemParameters.WorkArea.Height - 40));
        MinHeight = 300; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        SetResourceReference(ForegroundProperty, "SettingsInkBrush");
        SetResourceReference(FontFamilyProperty, "SettingsBodyFont");
        var layout = new Grid { Margin = new Thickness(22, 12, 22, 18) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var summary = new TextBlock { Text = firstRun
            ? "检测到部分功能所需环境缺失或未就绪。此首次提示只显示一次；后续仅在主动使用失败时提示。"
            : "刚才的功能未能正常启动，以下环境缺失或限制可能影响使用。其他功能可以继续使用。",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        layout.Children.Add(summary);
        var details = new StackPanel();
        foreach (var issue in issues)
        {
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = issue.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(new TextBlock { Text = issue.Detail, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 });
            var settingsPage = issue.Action switch { "open-language-settings" => "ms-settings:regionlanguage", "open-microphone-settings" => "ms-settings:privacy-microphone", "windows-update" => "ms-settings:windowsupdate", _ => null };
            if (settingsPage is not null)
            {
                var systemSettings = new Button { Content = issue.ActionLabel, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                systemSettings.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
                systemSettings.Click += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(settingsPage) { UseShellExecute = true }); }
                    catch (System.ComponentModel.Win32Exception) { systemSettings.Content = "请从 Windows 设置手动打开"; }
                };
                body.Children.Add(systemSettings);
            }
            var card = new Border { Child = body, Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10) };
            card.SetResourceReference(StyleProperty, "SettingsCardStyle"); details.Children.Add(card);
        }
        details.Children.Add(new TextBlock { Text = "一键修复仅处理可自动安装／开启的所列依赖。可能需要联网和 Windows 管理员确认；不会自动重启。无法自动恢复的系统组件请按说明处理。", TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, Margin = new Thickness(0, 4, 0, 10) });
        var scroll = new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SettingsWheelRouting.Enable(scroll); Grid.SetRow(scroll, 1); layout.Children.Add(scroll);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        Button Add(string text, EnvironmentNoticeChoice choice, bool primary = false)
        {
            var button = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0), MinWidth = 96 };
            button.SetResourceReference(StyleProperty, primary ? "PrimaryActionButtonStyle" : "ToolbarButtonStyle");
            AutomationProperties.SetName(button, text); button.Click += (_, _) => { Choice = choice; DialogResult = true; };
            buttons.Children.Add(button); return button;
        }
        Add("稍后处理", EnvironmentNoticeChoice.Dismiss).IsCancel = true;
        Add("环境修复", EnvironmentNoticeChoice.Details);
        Add("一键修复", EnvironmentNoticeChoice.Repair, true).IsEnabled = EnvironmentRepairPlan.Actions(issues).Count > 0;
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons); Content = layout;
        GlassWindowFrame.WrapStandardWindow(this);
    }
}
