namespace FloatDesk.SessionAgent;

public static class SessionIsolationPolicy
{
    public static bool IsAutomationSessionAllowed(
        uint actualSession,
        uint expectedSession,
        uint hostSession) =>
        actualSession != 0 &&
        expectedSession != 0 &&
        hostSession != 0 &&
        expectedSession != hostSession &&
        actualSession == expectedSession;
}
