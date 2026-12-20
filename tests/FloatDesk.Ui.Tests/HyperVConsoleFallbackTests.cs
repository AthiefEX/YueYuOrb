using FloatDesk.App.DesktopSessions;
using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Ui.Tests;

public sealed class HyperVConsoleFallbackTests
{
    [Fact]
    public void OnlyGuestPreparationFailureUsesInteractiveConsoleFallback()
    {
        Assert.True(HyperVConsoleController.CanUseNativeFallback(new DesktopSessionOperationException("GuestOperationFailed", "GuestAdministration", "fixture")));
        Assert.False(HyperVConsoleController.CanUseNativeFallback(new OperationCanceledException()));
        Assert.False(HyperVConsoleController.CanUseNativeFallback(new System.Security.Authentication.AuthenticationException()));
        Assert.False(HyperVConsoleController.CanUseNativeFallback(new DesktopSessionOperationException("ForeignAutoLogon", "GuestAdministration", "fixture")));
    }
}
