using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FloatDesk.App.Views;

internal static class SettingsWheelRouting
{
    public static void Enable(UIElement root) => root.AddHandler(UIElement.PreviewMouseWheelEvent,
        new MouseWheelEventHandler(OnWheel), true);

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        // StaysOpen=false popups capture the mouse even while no button is pressed.
        // Only an active drag should suppress wheel forwarding.
        if (e.Handled || e.Delta == 0 || (Mouse.Captured is not null && Mouse.LeftButton == MouseButtonState.Pressed)) return;
        var ancestors = new List<DependencyObject>();
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = Parent(node))
        {
            ancestors.Add(node);
            if (ReferenceEquals(node, sender)) break;
        }
        if (ancestors.OfType<ComboBox>().Any(combo => combo.IsDropDownOpen) || ancestors.OfType<ScrollBar>().Any()) return;
        var lines = SystemParameters.WheelScrollLines;
        if (lines == 0) return;
        foreach (var scroll in ancestors.OfType<ScrollViewer>())
        {
            if (scroll.ScrollableHeight <= 0 || (e.Delta > 0 ? scroll.VerticalOffset <= 0 : scroll.VerticalOffset >= scroll.ScrollableHeight)) continue;
            var amount = lines < 0 ? scroll.ViewportHeight : lines * 16d;
            if (scroll.CanContentScroll && lines >= 0)
            {
                var count = Math.Max(1, (int)Math.Ceiling(Math.Abs(e.Delta) / 120d * lines));
                for (var index = 0; index < count; index++)
                    if (e.Delta > 0) scroll.LineUp(); else scroll.LineDown();
            }
            else scroll.ScrollToVerticalOffset(Math.Clamp(scroll.VerticalOffset - e.Delta / 120d * amount, 0, scroll.ScrollableHeight));
            e.Handled = true;
            return;
        }
        // At the page boundary do not turn a scroll gesture into a value edit.
        if (ancestors.OfType<ScrollViewer>().Any() && ancestors.Any(item => item is Slider or ComboBox)) e.Handled = true;
    }

    private static DependencyObject? Parent(DependencyObject item) => item is Visual || item is System.Windows.Media.Media3D.Visual3D
        ? VisualTreeHelper.GetParent(item) : (item as FrameworkContentElement)?.Parent ?? LogicalTreeHelper.GetParent(item);
}
