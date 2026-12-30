using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using FPVChaseAndTag.Updates;

// SIMULATION / DEMO. Only disposable packages and synthetic executables.
partial class Program
{
    static readonly ApplicationVersion UpdateVersion = new(1, 1, 0);

    static Task PortableUpdateHandlesLongPaths()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var parent = Path.Combine(root, new string('a', 96), new string('b', 96), "Données de vol 東京");
            var fixture = WritePortableUpdateFixture(parent);
            var folder = Directory.CreateDirectory(Path.Combine(fixture.Target, "Sauvegardes été", "空")).FullName;
            var note = Path.Combine(fixture.Target, "Sauvegardes été", "profil [1] 🎮.txt");
            True(note.Length > 260);
            File.WriteAllText(note, "preserve exactly");
            for (var attempt = 0; attempt < 2; attempt++)
            {
                PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0);
                Equal("preserve exactly", File.ReadAllText(note));
                True(Directory.Exists(folder));
                True(PortableUpdateInstaller.TryGetValidatedPackageFile(fixture.Target, "FPVChaseAndTag.exe", out _));
                False(Directory.EnumerateDirectories(parent, ".fpvct-*").Any());
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdatePreservesLastMinuteChanges()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var note = Path.Combine(fixture.Target, "notes.txt");
            File.WriteAllText(note, "original");
            var mover = new FaultInjectingDirectoryMover((source, destination, _) =>
            {
                if (IsInstalledPackageMove(source, destination))
                {
                    File.WriteAllText(note, "latest");
                    File.WriteAllText(Path.Combine(source, "other.txt"), "added");
                }
                return null;
            });
            PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0, mover);
            Equal("latest", File.ReadAllText(note));
            Equal("added", File.ReadAllText(Path.Combine(fixture.Target, "other.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateRefusesManagedDrift()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var application = Path.Combine(fixture.Target, "FPVChaseAndTag.exe");
            File.WriteAllText(application, "mod application");
            var manifest = File.ReadAllBytes(Path.Combine(fixture.Target, "MANIFEST.json"));
            AssertUpdateRefused(fixture);
            Equal("mod application", File.ReadAllText(application));
            EqualBytes(manifest, File.ReadAllBytes(Path.Combine(fixture.Target, "MANIFEST.json")));
            False(PortableUpdateInstaller.TryGetValidatedPackageFile(fixture.Target, "FPVChaseAndTag.exe", out _));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateRefusesLocalCollision()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var directory = Path.Combine(root, "package-fixture");
            var note = Path.Combine(fixture.Target, "notes.txt");
            File.WriteAllText(note, "personal");
            File.WriteAllText(Path.Combine(directory, "notes.txt"), "packaged");
            var names = new[] { "FPVChaseAndTag.exe", "notes.txt" };
            var files = names.Select(name =>
            {
                var bytes = File.ReadAllBytes(Path.Combine(directory, name));
                return new { name, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)) };
            });
            var archive = Path.Combine(root, "collision.zip");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
            {
                foreach (var name in names)
                    zip.CreateEntryFromFile(Path.Combine(directory, name), $"FPV Chase & Tag/{name}");
                using var manifest = zip.CreateEntry("FPV Chase & Tag/MANIFEST.json").Open();
                JsonSerializer.Serialize(manifest, new { schemaVersion = 1, version = "1.1.0", files });
            }
            AssertUpdateRefused((fixture.Target, archive, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(archive)))));
            Equal("personal", File.ReadAllText(note));
            Equal("old application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateChecksOwnershipBeforeMoving()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            File.Delete(Path.Combine(fixture.Target, "MANIFEST.json"));
            var mover = new FaultInjectingDirectoryMover((_, _, _) =>
                new InvalidOperationException("The installer tried to move an unmanaged directory."));
            try
            {
                PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0, mover);
                throw new InvalidOperationException("The update accepted a missing manifest.");
            }
            catch (InvalidDataException)
            {
                Equal("old application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
                False(Directory.EnumerateDirectories(root, ".fpvct-*").Any());
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static void AssertUpdateRefused((string Target, string Archive, string Digest) fixture)
    {
        try
        {
            PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0);
            throw new InvalidOperationException("A local file was replaced despite conflicting ownership.");
        }
        catch (InvalidDataException)
        {
            False(Directory.EnumerateDirectories(Path.GetDirectoryName(fixture.Target)!, ".fpvct-*").Any());
        }
    }

    static Task PortableUpdateRetainsLockedLocalFile()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var note = Path.Combine(fixture.Target, "locked.txt");
            File.WriteAllText(note, "busy");
            var mover = new FaultInjectingDirectoryMover((_, _, _) => null);
            using (File.Open(note, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try
                {
                    PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0, mover);
                    throw new InvalidOperationException("The locked local file did not stop the update.");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Equal("old application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
                    False(Directory.EnumerateDirectories(root, ".fpvct-*").Any());
                }
            }
            Equal("busy", File.ReadAllText(note));
            PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0);
            Equal("new application", File.ReadAllText(Path.Combine(fixture.Target, "FPVChaseAndTag.exe")));
            Equal("busy", File.ReadAllText(note));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateRetainsBlockedRollback()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var fixture = WritePortableUpdateFixture(root);
            var mover = new FaultInjectingDirectoryMover((source, destination, _) =>
                IsStagedPackageMove(source, destination) || IsRollbackMove(source, destination)
                    ? new IOException("SIMULATION / DEMO blocked swap and rollback")
                    : null);
            File.WriteAllText(Path.Combine(fixture.Target, "keep.txt"), "preserve");
            try
            {
                PortableUpdateInstaller.Apply(fixture.Archive, fixture.Digest, UpdateVersion, fixture.Target, 0, mover);
                throw new InvalidOperationException("A blocked swap was accepted.");
            }
            catch (IOException)
            {
                Equal(22, mover.Delays.Count);
                var backup = Directory.EnumerateDirectories(root, ".fpvct-backup-*").Single();
                True(PortableUpdateInstaller.TryGetValidatedPackageFile(backup, "FPVChaseAndTag.exe", out _));
                Equal("old application", File.ReadAllText(Path.Combine(backup, "FPVChaseAndTag.exe")));
                Equal("preserve", File.ReadAllText(Path.Combine(backup, "keep.txt")));
                False(Directory.EnumerateDirectories(root, ".fpvct-update-*").Any());
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task PortableUpdateRejectsWindowsAliases()
    {
        foreach (var name in new[]
            { "NUL", "AUX.txt", "con .log", "COM1/run.bin", "lpt9", "COM².log", "D:/setup.exe", "a/../b", "a:file" })
        {
            False(PortableUpdateInstaller.IsSafeRelativePath(name));
        }
        True(PortableUpdateInstaller.IsSafeRelativePath("Personal notes/Conrad.txt"));
        True(PortableUpdateInstaller.IsSafeRelativePath("COM10.log"));
        return Task.CompletedTask;
    }
}
