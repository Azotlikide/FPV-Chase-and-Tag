using FPVChaseAndTag.Integration;

namespace FPVChaseAndTag.App.Services;

internal static class PrivateMatchReportStore
{
    public static string Save(PrivateMatchReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var side = report.Side is "host" or "client" ? report.Side : "peer";
        return RunReportArchiveService.SaveNew(side, report.ToJson());
    }
}
