using System.Diagnostics;
using System.Text;

// SIMULATION / DEMO ONLY. This executable is a bounded process fixture. It is
// never product functionality and must never enter the primary package.
const string HoldArgument = "--hold-for-update-test";
const string HoldTransientLockArgument = "--hold-transient-lock-for-update-test";
const string VersionFileName = "probe-version.txt";
const string RelaunchResultFileName = "relaunch-result.txt";
const string UpdateResultEnvironmentVariable = "FPVCT_SIMULATION_DEMO_UPDATE_RESULT";
const string ConsumedUpdateResultFileName = "consumed-portable-update-result.json";

if (args is [HoldArgument, var releasePath])
{
    var fullReleasePath = Path.GetFullPath(releasePath);
    var stopwatch = Stopwatch.StartNew();
    while (!File.Exists(fullReleasePath) && stopwatch.Elapsed < TimeSpan.FromSeconds(30))
    {
        Thread.Sleep(25);
    }

    return File.Exists(fullReleasePath) ? 0 : 3;
}

if (args is [HoldTransientLockArgument, var lockedPath, var readyPath, var lockReleasePath])
{
    var fullLockedPath = Path.GetFullPath(lockedPath);
    var fullReadyPath = Path.GetFullPath(readyPath);
    var fullLockReleasePath = Path.GetFullPath(lockReleasePath);
    using var stream = new FileStream(
        fullLockedPath,
        FileMode.Open,
        FileAccess.Read,
        FileShare.None);
    File.WriteAllText(fullReadyPath, "ready", new UTF8Encoding(false));

    var stopwatch = Stopwatch.StartNew();
    while (!File.Exists(fullLockReleasePath) && stopwatch.Elapsed < TimeSpan.FromSeconds(30))
    {
        Thread.Sleep(25);
    }

    return File.Exists(fullLockReleasePath) ? 0 : 8;
}

if (args.Length != 0)
{
    return 2;
}

var baseDirectory = AppContext.BaseDirectory;
var versionPath = Path.Combine(baseDirectory, VersionFileName);
if (!File.Exists(versionPath))
{
    return 4;
}

var version = File.ReadAllText(versionPath, Encoding.UTF8).Trim();
if (version.Length is < 1 or > 32)
{
    return 5;
}

var updateResultPath = Environment.GetEnvironmentVariable(UpdateResultEnvironmentVariable);
if (!string.IsNullOrWhiteSpace(updateResultPath))
{
    var fullUpdateResultPath = Path.GetFullPath(updateResultPath);
    var updateResultDirectory = Path.GetDirectoryName(fullUpdateResultPath);
    if (updateResultDirectory is null ||
        !string.Equals(
            Path.GetFileName(fullUpdateResultPath),
            "portable-update-result.json",
            StringComparison.Ordinal))
    {
        return 6;
    }

    var stopwatch = Stopwatch.StartNew();
    while (!File.Exists(fullUpdateResultPath) && stopwatch.Elapsed < TimeSpan.FromSeconds(5))
    {
        Thread.Sleep(10);
    }
    if (!File.Exists(fullUpdateResultPath))
    {
        return 7;
    }

    File.Move(
        fullUpdateResultPath,
        Path.Combine(updateResultDirectory, ConsumedUpdateResultFileName),
        overwrite: true);
}

var resultPath = Path.Combine(baseDirectory, RelaunchResultFileName);
var temporaryPath = resultPath + ".tmp";
File.WriteAllText(temporaryPath, version, new UTF8Encoding(false));
File.Move(temporaryPath, resultPath, overwrite: true);
return 0;
