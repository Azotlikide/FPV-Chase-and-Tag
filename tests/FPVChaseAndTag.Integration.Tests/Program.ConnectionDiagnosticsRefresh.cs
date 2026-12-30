using FPVChaseAndTag.Integration;

partial class Program
{
    static void ConnectionDiagnosticsRefreshIsBounded()
    {
        Equal(500_000L, PrivateMatchHostSession.ConnectionDiagnosticsIntervalMicroseconds);
        False(PrivateMatchHostSession.ShouldReportConnectionDiagnostics(500_000, -1));
        False(PrivateMatchHostSession.ShouldReportConnectionDiagnostics(499_999, 0));
        True(PrivateMatchHostSession.ShouldReportConnectionDiagnostics(500_000, 0));
        True(PrivateMatchHostSession.ShouldReportConnectionDiagnostics(1_500_000, 500_000));
        False(PrivateMatchHostSession.ShouldReportConnectionDiagnostics(499_999, 500_000));
    }
}
