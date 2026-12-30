using System.Text.Json;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    private const string FirstModel = "2.5\" Kayou Mini";
    private const string SecondModel = "Air 65 II Champion";
    private static readonly DateTime SavedAt = new(2026, 11, 20, 23, 1, 44, DateTimeKind.Utc);
    private static readonly byte[] SavedDroneJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/" +
        "2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAgACADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/" +
        "8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/" +
        "8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/" +
        "9oADAMBAAIRAxEAPwDq6KKK/os/KgooooAKKKKACiiigD//2Q==");

    static void CurrentSavedDroneRequiresCoherentObservations()
    {
        using var files = new CurrentDroneFiles();
        files.WriteThumbnail(SavedDroneJpeg, SavedAt);
        files.WriteConfiguration(FirstModel, SavedAt.AddMilliseconds(476));
        var reader = new UncrashedSelectedDroneReader(files.Root);

        Assert.True(reader.Read() is null);
        var nameOnly = reader.Read();
        Assert.Equal(FirstModel, nameOnly?.DisplayName);
        Assert.True(nameOnly?.ThumbnailJpeg is null);

        var profile = reader.Read();
        Assert.Equal(FirstModel, profile?.DisplayName);
        Assert.True(profile?.ThumbnailJpeg is { } bytes && bytes.SequenceEqual(SavedDroneJpeg));
        Assert.Equal(nameOnly?.DroneId, profile?.DroneId);
        Assert.True(profile?.DroneId.StartsWith("drone-v1-", StringComparison.Ordinal) == true);
        Assert.True(ReferenceEquals(profile?.ThumbnailJpeg, reader.Read()?.ThumbnailJpeg));
    }

    static void CurrentSavedDroneDoesNotPairJpegWrittenBeforeNextConfiguration()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        files.WriteThumbnail(SavedDroneJpeg, SavedAt);
        files.WriteConfiguration(FirstModel, SavedAt.AddMilliseconds(476));
        reader.Read();
        reader.Read();
        var original = reader.Read();
        Assert.True(original?.ThumbnailJpeg is not null);

        // Add a valid JPEG comment to distinguish the two complete images.
        byte[] nextImage = [.. SavedDroneJpeg.AsSpan(0, 2), 0xff, 0xfe, 0x00, 0x03, 0x42, .. SavedDroneJpeg.AsSpan(2)];
        files.WriteThumbnail(nextImage, SavedAt.AddSeconds(1));
        var duringWrite = reader.Read();
        Assert.Equal(FirstModel, duringWrite?.DisplayName);
        Assert.True(duringWrite?.ThumbnailJpeg is null);

        files.WriteConfiguration(SecondModel, SavedAt.AddMilliseconds(1476));
        Assert.True(reader.Read() is null);
        Assert.True(reader.Read()?.ThumbnailJpeg is null);
        var next = reader.Read();
        Assert.Equal(SecondModel, next?.DisplayName);
        Assert.True(next?.ThumbnailJpeg is { } bytes && bytes.SequenceEqual(nextImage));
        Assert.False(original?.DroneId == next?.DroneId);
    }

    static void CurrentSavedDroneDoesNotRelabelExistingArtwork()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        files.WriteThumbnail(SavedDroneJpeg, SavedAt);
        files.WriteConfiguration(FirstModel, SavedAt.AddMilliseconds(476));
        reader.Read();
        reader.Read();
        Assert.True(reader.Read()?.ThumbnailJpeg is not null);

        files.WriteConfiguration(SecondModel, SavedAt.AddSeconds(1));
        Assert.True(reader.Read() is null);
        for (var observation = 0; observation < 3; observation++)
        {
            var profile = reader.Read();
            Assert.Equal(SecondModel, profile?.DisplayName);
            Assert.True(profile?.ThumbnailJpeg is null);
        }
    }

    static void PendingThumbnailCannotBeRelabelled()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        files.WriteThumbnail(SavedDroneJpeg, SavedAt);
        files.WriteConfiguration(FirstModel, SavedAt.AddMilliseconds(500));
        Assert.True(reader.Read() is null);
        Assert.Equal(FirstModel, reader.Read()?.DisplayName);
        // Change selection after just one matching image observation.
        files.WriteConfiguration(SecondModel, SavedAt.AddSeconds(1));
        Assert.True(reader.Read() is null);
        Assert.Equal(SecondModel, reader.Read()?.DisplayName);
        Assert.True(reader.Read()?.ThumbnailJpeg is null);
        files.WriteThumbnail(SavedDroneJpeg, SavedAt.AddSeconds(2));
        files.WriteConfiguration(SecondModel, SavedAt.AddMilliseconds(2400));
        reader.Read();
        reader.Read();
        Assert.True(reader.Read()?.ThumbnailJpeg is not null);
    }

    static void CurrentSavedDroneIdentityUsesStableAppearance()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        files.WriteConfiguration("1", SavedAt, component: "Frame-A", red: 0.5);
        reader.Read();
        var original = reader.Read();
        Assert.Equal("1", original?.DisplayName);

        files.WriteConfiguration("1", SavedAt.AddSeconds(1), component: "Frame-A", red: 0.5, saveTime: 100);
        var duringMetadataUpdate = reader.Read();
        Assert.Equal("1", duringMetadataUpdate?.DisplayName);
        Assert.Equal(original?.DroneId, duringMetadataUpdate?.DroneId);
        Assert.Equal(original?.DroneId, reader.Read()?.DroneId);

        files.WriteConfiguration("1", SavedAt.AddSeconds(2), component: "Frame-B", red: 0.5);
        reader.Read();
        var differentComponent = reader.Read();
        Assert.Equal("1", differentComponent?.DisplayName);
        Assert.False(original?.DroneId == differentComponent?.DroneId);

        files.WriteConfiguration("1", SavedAt.AddSeconds(3), component: "Frame-B", red: 0.8);
        reader.Read();
        Assert.False(differentComponent?.DroneId == reader.Read()?.DroneId);
    }

    static void CurrentSavedDroneRejectsHostileAndAmbiguousInput()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        foreach (var json in new[]
        {
            "{",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"Rookie\"}",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"Air75\\u202e\"}",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"Air75\",\"Name\":\"1\"}",
            "{\"SaveVersion\":2,\"Type\":0,\"Name\":\"Air75\"}",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"Air75\",\"Colors\":[{\"R\":1e400,\"G\":0,\"B\":0,\"A\":1}]}",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"" + new string('a', 65) + "\"}",
            "{\"SaveVersion\":1,\"Type\":0,\"Name\":\"Air75\",\"Unknown\":\"" + new string('a', 64 * 1024) + "\"}",
        })
        {
            File.WriteAllText(files.ConfigurationPath, json);
            Assert.True(reader.Read() is null);
            Assert.True(reader.Read() is null);
        }

        files.WriteConfiguration(FirstModel, SavedAt);
        reader.Read();
        Assert.Equal(FirstModel, reader.Read()?.DisplayName);
        var ambiguousAccount = Path.Combine(files.Root, "76561198000000002");
        Directory.CreateDirectory(ambiguousAccount);
        Assert.True(reader.Read() is null);

        Directory.Delete(ambiguousAccount);
        for (var index = 0; index < 64; index++)
        {
            File.WriteAllText(Path.Combine(files.Root, "unrelated-" + index), "");
        }
        Assert.True(reader.Read() is null);
    }

    static void CurrentSavedDroneRejectsLinkedConfiguration()
    {
        using var files = new CurrentDroneFiles();
        using var foreignFiles = new CurrentDroneFiles();
        foreignFiles.WriteConfiguration(FirstModel, SavedAt);
        try
        {
            File.CreateSymbolicLink(files.ConfigurationPath, foreignFiles.ConfigurationPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Console.WriteLine("SKIP profile symlink assertion when link creation is unavailable.");
            return;
        }

        var reader = new UncrashedSelectedDroneReader(files.Root);
        Assert.True(reader.Read() is null);
        Assert.True(reader.Read() is null);
    }

    static void CurrentSavedDroneRejectsUnsafeThumbnailButRetainsName()
    {
        using var files = new CurrentDroneFiles();
        var reader = new UncrashedSelectedDroneReader(files.Root);
        var largeFrame = SavedDroneJpeg.ToArray();
        var frame = largeFrame.AsSpan().IndexOf(new byte[] { 0xff, 0xc0 });
        Assert.True(frame >= 0);
        largeFrame[frame + 5] = 0x0a;
        largeFrame[frame + 7] = 0x0a;

        foreach (var invalidImage in new[] { largeFrame, SavedDroneJpeg[..^2], new byte[1024 * 1024 + 1] })
        {
            files.WriteThumbnail(invalidImage, SavedAt);
            files.WriteConfiguration(FirstModel, SavedAt.AddMilliseconds(476));
            reader.Read();
            Assert.Equal(FirstModel, reader.Read()?.DisplayName);
            Assert.True(reader.Read()?.ThumbnailJpeg is null);
        }

        files.WriteThumbnail(SavedDroneJpeg, SavedAt);
        files.WriteConfiguration(FirstModel, SavedAt.AddSeconds(4));
        reader.Read();
        Assert.Equal(FirstModel, reader.Read()?.DisplayName);
        Assert.True(reader.Read()?.ThumbnailJpeg is null);
    }

    private sealed class CurrentDroneFiles : IDisposable
    {
        public CurrentDroneFiles()
        {
            Root = Path.Combine(Path.GetTempPath(), "FPVChaseAndTag-drone-profile-" + Guid.NewGuid().ToString("N"));
            var directory = Path.Combine(Root, "76561198000000001", "Drone", "Current", "Current");
            Directory.CreateDirectory(directory);
            ConfigurationPath = Path.Combine(directory, "Current.drone");
            ThumbnailPath = Path.Combine(directory, "Thumbnail.jpg");
        }

        public string Root { get; }
        public string ConfigurationPath { get; }
        private string ThumbnailPath { get; }

        public void WriteConfiguration(
            string name,
            DateTime timestamp,
            string component = "Frame-A",
            double red = 0,
            long saveTime = 1)
        {
            File.WriteAllText(ConfigurationPath, JsonSerializer.Serialize(new
            {
                Name = name,
                Type = 1,
                SaveVersion = 1,
                BSC_Name = new[] { component, "Motor-A" },
                Colors = new[] { new { R = red, G = 0, B = 0, A = 1 } },
                UnixTime = saveTime,
                CreatorSteamID = "ignored-test-value",
            }));
            File.SetLastWriteTimeUtc(ConfigurationPath, timestamp);
        }

        public void WriteThumbnail(byte[] bytes, DateTime timestamp)
        {
            File.WriteAllBytes(ThumbnailPath, bytes);
            File.SetLastWriteTimeUtc(ThumbnailPath, timestamp);
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
