using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Updates;

partial class Program
{
    static Task PortableUpdatePreservesLocalFiles()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var target = Path.Combine(root, "FPV Chase & Tag");
            Directory.CreateDirectory(target);
            WritePackageFiles(target, "1.0.0", "old application");
            if (OperatingSystem.IsWindows())
                File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.System);
            File.WriteAllText(Path.Combine(target, "personal-note.txt"), "keep me");
            var archive = Path.Combine(root, "release.zip");
            WritePortableArchive(archive, "1.1.0", "new application");
            using var stream = File.OpenRead(archive);
            var digest = Convert.ToHexString(SHA256.HashData(stream));
            PortableUpdateInstaller.Apply(archive, digest, new ApplicationVersion(1, 1, 0), target, 0);
            Equal("new application", File.ReadAllText(Path.Combine(target, "FPVChaseAndTag.exe")));
            Equal("keep me", File.ReadAllText(Path.Combine(target, "personal-note.txt")));
            if (OperatingSystem.IsWindows())
                True((File.GetAttributes(target) & FileAttributes.System) != 0);
            Equal(
                "1.1.0",
                JsonDocument.Parse(File.ReadAllText(Path.Combine(target, "MANIFEST.json")))
                    .RootElement.GetProperty("version").GetString());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateRetriesInstalledPackageMove() =>
        VerifyPortableUpdateMoveRetry((source, destination, attempt) =>
            IsInstalledPackageMove(source, destination) && attempt <= 2
                ? attempt == 1
                    ? new IOException("SIMULATION / DEMO transient file lock")
                    : new UnauthorizedAccessException("SIMULATION / DEMO transient access denial")
                : null);

    static Task PortableUpdateRetriesStagedPackageMove() =>
        VerifyPortableUpdateMoveRetry((source, destination, attempt) =>
            IsStagedPackageMove(source, destination) && attempt <= 2
                ? new IOException("SIMULATION / DEMO transient file lock")
                : null);

    static Task PortableUpdateRetriesRollbackMove()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var mover = new FaultInjectingDirectoryMover((source, destination, attempt) =>
            {
                if (IsStagedPackageMove(source, destination))
                    return new InvalidOperationException("SIMULATION / DEMO staged move failure");
                if (IsRollbackMove(source, destination) && attempt <= 2)
                    return new IOException("SIMULATION / DEMO transient rollback lock");
                return null;
            });

            var stagedMoveFailureObserved = false;
            try
            {
                PortableUpdateInstaller.Apply(
                    fixture.Archive,
                    fixture.Digest,
                    new ApplicationVersion(1, 1, 0),
                    fixture.Target,
                    0,
                    mover);
            }
            catch (InvalidOperationException exception) when (
                exception.Message.Contains("staged move failure", StringComparison.Ordinal))
            {
                stagedMoveFailureObserved = true;
            }

            True(stagedMoveFailureObserved);
            Equal("old application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
            Equal(2, mover.Delays.Count);
            Equal(TimeSpan.FromMilliseconds(50), mover.Delays[0]);
            Equal(TimeSpan.FromMilliseconds(100), mover.Delays[1]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateMoveRetriesAreBounded()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var mover = new FaultInjectingDirectoryMover((source, destination, _) =>
                IsInstalledPackageMove(source, destination)
                    ? new IOException("SIMULATION / DEMO persistent file lock")
                    : null);

            var persistentFailureObserved = false;
            try
            {
                PortableUpdateInstaller.Apply(
                    fixture.Archive,
                    fixture.Digest,
                    new ApplicationVersion(1, 1, 0),
                    fixture.Target,
                    0,
                    mover);
            }
            catch (IOException exception) when (
                exception.Message.Contains("persistent file lock", StringComparison.Ordinal))
            {
                persistentFailureObserved = true;
            }

            True(persistentFailureObserved);
            Equal(11, mover.Delays.Count);
            Equal(TimeSpan.FromMilliseconds(7_550), mover.Delays.Aggregate(TimeSpan.Zero, (sum, delay) => sum + delay));
            Equal("old application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task VerifyPortableUpdateMoveRetry(
        Func<string, string, int, Exception?> fault)
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var mover = new FaultInjectingDirectoryMover(fault);
            PortableUpdateInstaller.Apply(
                fixture.Archive,
                fixture.Digest,
                new ApplicationVersion(1, 1, 0),
                fixture.Target,
                0,
                mover);

            Equal("new application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
            Equal(2, mover.Delays.Count);
            Equal(TimeSpan.FromMilliseconds(50), mover.Delays[0]);
            Equal(TimeSpan.FromMilliseconds(100), mover.Delays[1]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static (string Target, string Archive, string Digest) WritePortableUpdateFixture(string root)
    {
        var target = Path.Combine(root, "FPV Chase & Tag");
        Directory.CreateDirectory(target);
        WritePackageFiles(target, "1.0.0", "old application");
        var archive = Path.Combine(root, "release.zip");
        WritePortableArchive(archive, "1.1.0", "new application");
        using var stream = File.OpenRead(archive);
        return (target, archive, Convert.ToHexString(SHA256.HashData(stream)));
    }

    static bool IsInstalledPackageMove(string source, string destination) =>
        Path.GetFileName(source).Equals("FPV Chase & Tag", StringComparison.Ordinal) &&
        Path.GetFileName(destination).StartsWith(".fpvct-backup-", StringComparison.Ordinal);

    static bool IsStagedPackageMove(string source, string destination) =>
        Path.GetFileName(source).StartsWith(".fpvct-update-", StringComparison.Ordinal) &&
        Path.GetFileName(destination).Equals("FPV Chase & Tag", StringComparison.Ordinal);

    static bool IsRollbackMove(string source, string destination) =>
        Path.GetFileName(source).StartsWith(".fpvct-backup-", StringComparison.Ordinal) &&
        Path.GetFileName(destination).Equals("FPV Chase & Tag", StringComparison.Ordinal);

    static Task PortableUpdateRejectsTraversal()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var target = Path.Combine(root, "FPV Chase & Tag");
            Directory.CreateDirectory(target);
            WritePackageFiles(target, "1.0.0", "old application");
            var archive = Path.Combine(root, "malicious.zip");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
            {
                using var writer = new StreamWriter(zip.CreateEntry("FPV Chase & Tag/../escape.txt").Open());
                writer.Write("escape");
            }
            using var stream = File.OpenRead(archive);
            var digest = Convert.ToHexString(SHA256.HashData(stream));
            try
            {
                PortableUpdateInstaller.Apply(archive, digest, new ApplicationVersion(1, 1, 0), target, 0);
                throw new InvalidOperationException("Unsafe archive was accepted.");
            }
            catch (InvalidDataException)
            {
            }
            Equal("old application", File.ReadAllText(Path.Combine(target, "FPVChaseAndTag.exe")));
            False(File.Exists(Path.Combine(root, "escape.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableHelperLookupRejectsMalformedManifest()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var target = Path.Combine(root, "FPV Chase & Tag");
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "FPVChaseAndTag.exe"), "application");
            File.WriteAllText(Path.Combine(target, "FPVChaseAndTag.Updater.exe"), "helper");
            File.WriteAllText(
                Path.Combine(target, "MANIFEST.json"),
                """
                {
                  "schemaVersion": 1,
                  "version": "1.0.0",
                  "files": [{ "bytes": 6, "sha256": "0000000000000000000000000000000000000000000000000000000000000000" }]
                }
                """);

            False(PortableUpdateInstaller.TryGetValidatedPackageFile(
                target,
                "FPVChaseAndTag.Updater.exe",
                out var resolved));
            Equal(string.Empty, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableHelperLookupVerifiesExecutable()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var target = Path.Combine(root, "FPV Chase & Tag");
            Directory.CreateDirectory(target);
            var applicationBytes = Encoding.UTF8.GetBytes("application");
            var helperBytes = Encoding.UTF8.GetBytes("dedicated helper");
            File.WriteAllBytes(Path.Combine(target, "FPVChaseAndTag.exe"), applicationBytes);
            var helperPath = Path.Combine(target, "FPVChaseAndTag.Updater.exe");
            File.WriteAllBytes(helperPath, helperBytes);
            File.WriteAllText(Path.Combine(target, "MANIFEST.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                version = "1.0.0",
                files = new[]
                {
                    new
                    {
                        name = "FPVChaseAndTag.exe",
                        bytes = applicationBytes.LongLength,
                        sha256 = Convert.ToHexString(SHA256.HashData(applicationBytes)),
                    },
                    new
                    {
                        name = "FPVChaseAndTag.Updater.exe",
                        bytes = helperBytes.LongLength,
                        sha256 = Convert.ToHexString(SHA256.HashData(helperBytes)),
                    },
                },
            }));

            True(PortableUpdateInstaller.TryGetValidatedPackageFile(
                target,
                "FPVChaseAndTag.Updater.exe",
                out var resolved));
            Equal(Path.GetFullPath(helperPath), resolved);

            File.WriteAllText(helperPath, "altered helper");
            False(PortableUpdateInstaller.TryGetValidatedPackageFile(
                target,
                "FPVChaseAndTag.Updater.exe",
                out resolved));
            Equal(string.Empty, resolved);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateResultRoundTripsOnce()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var resultPath = Path.Combine(root, PortableUpdateResultStore.ResultFileName);
            var expected = PortableUpdateResultStore.Create(
                PortableUpdateResultState.Installed,
                new ApplicationVersion(1, 2, 3),
                "installed",
                relaunchAttempted: true,
                relaunchSucceeded: true);

            True(PortableUpdateResultStore.TryWrite(resultPath, expected));
            var resultFile = new FileInfo(resultPath);
            True(resultFile.Exists && resultFile.Length is > 0 and <= 4096);
            True(PortableUpdateResultStore.TryConsume(resultPath, out var actual));
            True(actual is not null);
            Equal(PortableUpdateResultStore.CurrentSchemaVersion, actual!.SchemaVersion);
            Equal(PortableUpdateResultState.Installed, actual.State);
            Equal("1.2.3", actual.TargetVersion);
            Equal("installed", actual.ReasonCode);
            True(actual.RelaunchAttempted);
            True(actual.RelaunchSucceeded);
            False(File.Exists(resultPath));
            False(PortableUpdateResultStore.TryConsume(resultPath, out _));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateResultRejectsInvalidRecords()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var resultPath = Path.Combine(root, PortableUpdateResultStore.ResultFileName);
            var version = new ApplicationVersion(1, 2, 3);
            var valid = PortableUpdateResultStore.Create(
                PortableUpdateResultState.InstallFailed,
                version,
                "package-validation-failed");

            False(PortableUpdateResultStore.TryWrite(resultPath, null));
            False(PortableUpdateResultStore.TryWrite(
                Path.Combine(root, "wrong-name.json"),
                valid));
            False(PortableUpdateResultStore.TryWrite(
                resultPath,
                valid with { ReasonCode = "contains a space" }));
            False(PortableUpdateResultStore.TryWrite(
                resultPath,
                valid with { SchemaVersion = 2 }));
            False(PortableUpdateResultStore.TryWrite(
                resultPath,
                valid with { RelaunchSucceeded = true, RelaunchAttempted = false }));

            File.WriteAllText(resultPath, "{not-json");
            False(PortableUpdateResultStore.TryConsume(resultPath, out _));
            False(File.Exists(resultPath));

            File.WriteAllBytes(resultPath, new byte[4097]);
            False(PortableUpdateResultStore.TryConsume(resultPath, out _));
            False(File.Exists(resultPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static void WritePortableArchive(string archive, string version, string application)
    {
        var root = Path.Combine(Path.GetDirectoryName(archive)!, "package-fixture");
        Directory.CreateDirectory(root);
        WritePackageFiles(root, version, application);
        using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
        zip.CreateEntry("FPV Chase & Tag/");
        zip.CreateEntryFromFile(
            Path.Combine(root, "FPVChaseAndTag.exe"),
            "FPV Chase & Tag/FPVChaseAndTag.exe");
        zip.CreateEntryFromFile(
            Path.Combine(root, "MANIFEST.json"),
            "FPV Chase & Tag/MANIFEST.json");
    }

    static void WritePackageFiles(string directory, string version, string application)
    {
        var bytes = Encoding.UTF8.GetBytes(application);
        File.WriteAllBytes(Path.Combine(directory, "FPVChaseAndTag.exe"), bytes);
        File.WriteAllText(Path.Combine(directory, "MANIFEST.json"), JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            version,
            files = new[]
            {
                new
                {
                    name = "FPVChaseAndTag.exe",
                    bytes = bytes.LongLength,
                    sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                },
            },
        }));
    }

    sealed class FaultInjectingDirectoryMover(
        Func<string, string, int, Exception?> fault) : IPortableUpdateDirectoryMover
    {
        private readonly Dictionary<string, int> _attempts = new(StringComparer.OrdinalIgnoreCase);

        public List<TimeSpan> Delays { get; } = [];

        public void Move(string source, string destination)
        {
            var key = $"{Path.GetFileName(source)}|{Path.GetFileName(destination)}";
            var attempt = _attempts.GetValueOrDefault(key) + 1;
            _attempts[key] = attempt;
            var exception = fault(source, destination, attempt);
            if (exception is not null) throw exception;
            Directory.Move(source, destination);
        }

        public void Delay(TimeSpan delay) => Delays.Add(delay);
    }
}
