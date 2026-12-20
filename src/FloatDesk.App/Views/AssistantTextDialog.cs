using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace FloatDesk.App.Views;

internal static class AssistantTextDialog
{
    public static string? Show(Window? owner, string title, string text, bool editable = true, bool confirmation = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var window = new Window { Owner = owner, Title = title, Width = 660, Height = 470, MinWidth = 440, MinHeight = 300, WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/YueYuOrb;component/Resources/SettingsWindowResources.xaml", UriKind.Relative) });
        window.SetResourceReference(Window.ForegroundProperty, "SettingsInkBrush");
        var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = editable || confirmation ? "取消" : "关闭", IsCancel = true, MinWidth = 82, Margin = new Thickness(0, 0, 8, 0) }; cancel.SetResourceReference(FrameworkElement.StyleProperty, "ToolbarButtonStyle"); actions.Children.Add(cancel);
        var accept = new Button { Content = editable ? "确认" : "同意本次操作", MinWidth = 108, IsDefault = !editable }; accept.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryActionButtonStyle"); accept.Click += (_, _) => window.DialogResult = true; if (editable || confirmation) actions.Children.Add(accept);
        Grid.SetRow(actions, 1); root.Children.Add(actions);
        var input = new TextBox { Text = text, IsReadOnly = !editable, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = editable ? 4000 : int.MaxValue };
        input.SetResourceReference(FrameworkElement.StyleProperty, "ToolWindowEditorStyle");
        input.SetResourceReference(TextElement.FontFamilyProperty, "SettingsBodyFont");
        root.Children.Add(input); window.Content = root; GlassWindowFrame.WrapStandardWindow(window);
        using var registration = token.Register(() => window.Dispatcher.BeginInvoke(() => { if (window.IsVisible) window.DialogResult = false; }));
        return window.ShowDialog() == true ? input.Text : null;
    }

    public static bool Confirm(Window? owner, string title, string text, CancellationToken token = default) => Show(owner, title, text, editable: false, confirmation: true, token: token) is not null;
}
