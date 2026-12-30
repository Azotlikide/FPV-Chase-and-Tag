using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    private static void VerifyHostileDroneCacheBounds(
        string directoryPath,
        TelemetryFrame validFrame,
        DroneThumbnailCaptureResult capture)
    {
        var hostileRoot = Path.Combine(directoryPath, "hostile-drone-profiles");
        Directory.CreateDirectory(hostileRoot);
        for (var index = 0; index < 513; index++)
        {
            File.WriteAllBytes(
                Path.Combine(hostileRoot, $"profile-{index:X64}.json"),
                []);
        }
        var hostileCache = new DroneThumbnailCache(hostileRoot);
        var hostileCountBefore = Directory.GetFiles(
            hostileRoot,
            "profile-*.json",
            SearchOption.TopDirectoryOnly).Length;
        Equal(513, hostileCountBefore);
        Equal(false, hostileCache.TryStore(validFrame, capture));
        Equal(hostileCountBefore, Directory.GetFiles(
            hostileRoot,
            "profile-*.json",
            SearchOption.TopDirectoryOnly).Length);
        Equal(false, hostileCache.TryLoad(validFrame, out _));

        var boundedHostileRoot = Path.Combine(directoryPath, "bounded-hostile-drone-profiles");
        Directory.CreateDirectory(boundedHostileRoot);
        for (var index = 0; index < 512; index++)
        {
            File.WriteAllBytes(
                Path.Combine(boundedHostileRoot, $"profile-{index:X64}.json"),
                []);
        }
        var boundedHostileCache = new DroneThumbnailCache(boundedHostileRoot);
        Equal(true, boundedHostileCache.TryStore(validFrame, capture));
        var boundedHostileFiles = Directory.GetFiles(
            boundedHostileRoot,
            "profile-*.json",
            SearchOption.TopDirectoryOnly);
        Equal(DroneThumbnailCache.MaximumEntries, boundedHostileFiles.Length);
        Equal(true, boundedHostileFiles
            .Select(path => new FileInfo(path).Length)
            .Sum() <= DroneThumbnailCache.MaximumTotalBytes);
        Equal(true, boundedHostileCache.TryLoad(validFrame, out _));

        foreach (var entryCount in new[] { DroneThumbnailCache.MaximumEntries, 512 })
        {
            var futureRoot = Path.Combine(
                directoryPath,
                $"future-dated-{entryCount}-drone-profiles");
            Directory.CreateDirectory(futureRoot);
            var futureTimestamp = DateTime.UtcNow.AddDays(30);
            for (var index = 0; index < entryCount; index++)
            {
                var path = Path.Combine(futureRoot, $"profile-{index:X64}.json");
                File.WriteAllBytes(path, []);
                File.SetLastWriteTimeUtc(path, futureTimestamp.AddSeconds(index));
            }

            var futureCache = new DroneThumbnailCache(futureRoot);
            Equal(true, futureCache.TryStore(validFrame, capture));
            Equal(true, futureCache.TryLoad(validFrame, out _));
            Equal(DroneThumbnailCache.MaximumEntries, Directory.GetFiles(
                futureRoot,
                "profile-*.json",
                SearchOption.TopDirectoryOnly).Length);
        }
    }

    private static void VerifyRecoverableDroneCacheStorage(
        string directoryPath,
        TelemetryFrame frame,
        DroneThumbnailCaptureResult captured)
    {
        var recoverableRoot = Path.Combine(directoryPath, "recoverable-storage-drone-profiles");
        File.WriteAllText(recoverableRoot, "temporary blocker");
        var recoverableCache = new DroneThumbnailCache(recoverableRoot);
        Equal(false, recoverableCache.TryStore(frame, captured));
        Equal(false, recoverableCache.TryLoad(frame, out _));
        Equal("temporary blocker", File.ReadAllText(recoverableRoot));
        File.Delete(recoverableRoot);
        Equal(true, recoverableCache.TryStore(frame, captured));
        Equal(true, recoverableCache.TryLoad(frame, out var recovered));
        Equal(captured.Sha256, recovered!.Sha256);
    }
}
