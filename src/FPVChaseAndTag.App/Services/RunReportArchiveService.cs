using System.IO;
using System.Text;
using FPVChaseAndTag.Persistence;

namespace FPVChaseAndTag.App.Services;

internal sealed record RunReportEntry(string FileName, string Side, DateTime ModifiedAt, long SizeBytes, string FullPath)
{
    public string Summary => $"{Side}  ·  {ModifiedAt:g}  ·  {Math.Max(1, SizeBytes / 1024)} KB";
}

internal static class RunReportArchiveService
{
    internal const int MaximumReportBytes = 2_000_000;
    private const string ReportPrefix = "FPVChaseAndTag-";
    private static readonly SafeArchiveStore Archive = CreateArchive(DirectoryPath);

    public static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "FPV Chase & Tag",
        "Reports");

    public static IReadOnlyList<RunReportEntry> List(int maximum = 100) =>
        Archive.List(maximum)
            .Select(entry => new RunReportEntry(
                entry.FileName,
                entry.FileName.Contains("-host-", StringComparison.OrdinalIgnoreCase) ? "Host" :
                    entry.FileName.Contains("-client-", StringComparison.OrdinalIgnoreCase) ? "Client" : "Peer",
                entry.ModifiedAt,
                entry.SizeBytes,
                entry.FullPath))
            .ToArray();

    public static void Export(RunReportEntry report, string destination)
    {
        ArgumentNullException.ThrowIfNull(report);
        Archive.Export(report.FileName, report.FullPath, destination);
    }

    internal static string SaveNew(string side, string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var normalizedSide = side is "host" or "client" ? side : "peer";
        var fileName = $"{ReportPrefix}{normalizedSide}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.json";
        return Archive.SaveNew(fileName, new UTF8Encoding(false).GetBytes(json));
    }

    internal static bool IsVerifiedReportForTest(string archiveRoot, string path) =>
        CreateArchive(archiveRoot).IsVerifiedFile(path);

    private static SafeArchiveStore CreateArchive(string root) =>
        new(root, ReportPrefix, ".json", MaximumReportBytes);
}
