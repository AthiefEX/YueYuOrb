using System.Windows.Controls;
using FloatDesk.App.Views;

namespace FloatDesk.Ui.Tests;

/// <summary>
/// The settings window rebuilds its navigation at start-up: the orb and wheel tabs become one tab with
/// a category bar, and the pages are moved into it. A page that arrives with its own scroll host has to
/// lose it on the way in, because two nested hosts make the page look scrollable while the mouse wheel
/// does nothing.
/// </summary>
public sealed class SettingsNavigationTests
{
    [Fact(Timeout = 10_000)]
    public async Task AScrollHostOnAPageIsRemovedSoTheCategoryOwnsTheOnlyOne()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var body = new StackPanel();
                var page = new ScrollViewer { Content = body };

                Assert.Same(body, SettingsWindow.CategoryContent(page));
                Assert.Null(page.Content);

                // A page without a host is passed through untouched.
                var plain = new StackPanel();
                Assert.Same(plain, SettingsWindow.CategoryContent(plain));
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "STA test thread timed out.");
        await Task.CompletedTask;
        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }
}
