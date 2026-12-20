using FloatDesk.Windows.DesktopSessions;

namespace FloatDesk.Windows.Tests;

/// <summary>
/// The child-session existence probe is called on a timer while a session is coming up, and on other
/// people's machines it can be refused outright. It must answer instead of throwing, and when it cannot
/// answer the message has to say what to do about it — the raw Win32 text ("Child session existence
/// query failed.") told the user nothing.
/// </summary>
public sealed class ChildSessionQueryFailureTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(87)]
    [InlineData(7022)]
    public void AMissingSessionIsNotAFailure(int error) =>
        Assert.True(ChildSessionQueryFailure.IsMissing(error));

    [Theory]
    [InlineData(5)]
    [InlineData(1008)]
    [InlineData(1722)]
    public void AnythingElseIsTheQueryBeingRefused(int error) =>
        Assert.False(ChildSessionQueryFailure.IsMissing(error));

    [Fact]
    public void AccessDeniedTellsTheUserToRunAsAdministrator()
    {
        var text = ChildSessionQueryFailure.Describe(
            ChildSessionQueryFailure.ErrorAccessDenied);

        Assert.Contains("管理员", text);
        Assert.Contains("Win32 5", text);
    }

    [Fact]
    public void AnUnknownCodeStillCarriesTheNumber()
    {
        var text = ChildSessionQueryFailure.Describe(1722);

        Assert.Contains("1722", text);
        Assert.NotEqual(ChildSessionQueryFailure.Describe(0), text);
    }

    [Fact]
    public void TheRefusalSaysItWillNotTakeOverAnUnknownSession()
    {
        var text = ChildSessionQueryFailure.ForRefusal(
            ChildSessionQueryFailure.ErrorAccessDenied);

        Assert.Contains("接管", text);
        Assert.Contains("管理员", text);
    }

    [Fact]
    public void TheWaitFailurePointsAtChildSessionsAndPolicy()
    {
        var text = ChildSessionQueryFailure.ForWait(1008);

        Assert.Contains("子会话", text);
        Assert.Contains("管理员", text);
        Assert.Contains("1008", text);
    }

    [Fact]
    public void EveryMessageIsNonEmptySoItCanBeShownAsIs()
    {
        foreach (var error in new[] { 0, 2, 5, 87, 1722, 7022 })
        {
            Assert.False(string.IsNullOrWhiteSpace(
                ChildSessionQueryFailure.Describe(error)));
            Assert.False(string.IsNullOrWhiteSpace(
                ChildSessionQueryFailure.ForRefusal(error)));
            Assert.False(string.IsNullOrWhiteSpace(
                ChildSessionQueryFailure.ForWait(error)));
        }
    }
}
