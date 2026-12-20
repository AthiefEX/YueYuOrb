using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FloatDesk.App.Views;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class SettingsWheelRoutingTests
{
    [Fact]
    public void NestedControlsScrollThenHandOffToPageWithoutChangingValues()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var content = new StackPanel();
                var slider = new Slider { Minimum = 0, Maximum = 100, Value = 50 };
                content.Children.Add(slider);
                var inner = new ScrollViewer { Height = 100, Content = new Border { Height = 400 } };
                content.Children.Add(inner);
                content.Children.Add(new Border { Height = 1000 });
                var page = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                SettingsWheelRouting.Enable(page);
                page.Measure(new Size(500, 300)); page.Arrange(new Rect(0, 0, 500, 300)); page.UpdateLayout();
                Wheel(slider, -120);
                page.UpdateLayout();
                Assert.True(page.VerticalOffset > 0); Assert.Equal(50, slider.Value);
                page.ScrollToTop(); page.UpdateLayout();
                Wheel(inner, -120); inner.UpdateLayout();
                Assert.True(inner.VerticalOffset > 0); Assert.Equal(0, page.VerticalOffset);
                inner.ScrollToBottom(); inner.UpdateLayout();
                Wheel(inner, -120); page.UpdateLayout();
                Assert.True(page.VerticalOffset > 0);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static void Wheel(UIElement target, int delta) => target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta)
        { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = target });
}
