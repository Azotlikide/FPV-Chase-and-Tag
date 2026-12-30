using System.Buffers.Binary;
using System.Numerics;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

internal sealed class FakeClock : IMonotonicClock
{
    public long Now { get; set; }

    public long GetTimestamp() => Now;

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
        TimeSpan.FromMilliseconds(endingTimestamp - startingTimestamp);
}

internal sealed class FixtureDiagnosticSink(Action<TelemetryDiagnosticEvent> observe) : ITelemetryDiagnosticSink
{
    public void Record(TelemetryDiagnosticEvent diagnosticEvent) => observe(diagnosticEvent);
}

internal sealed class TelemetryFileFixture : IDisposable
{
    public TelemetryFileFixture(TelemetryFrame first, TelemetryFrame second)
        : this(TelemetryFrameCodec.Encode(first), TelemetryFrameCodec.Encode(second))
    {
    }

    public TelemetryFileFixture(byte[] first, byte[] second)
    {
        if (first.Length != second.Length ||
            first.Length is not (TelemetryFrameCodec.FrameSize or TelemetryFrameCodec.LegacyFrameSize))
        {
            throw new ArgumentException("Telemetry fixture slots must use one supported frame size.");
        }
        Path = System.IO.Path.GetTempFileName();
        var bytes = new byte[first.Length * 2];
        first.CopyTo(bytes, 0);
        second.CopyTo(bytes, first.Length);
        File.WriteAllBytes(Path, bytes);
    }

    public string Path { get; }

    public void WriteSlot(int slot, TelemetryFrame frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, 1);
        using var stream = new FileStream(Path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        var bytes = TelemetryFrameCodec.Encode(frame);
        if (stream.Length != bytes.Length * 2)
        {
            throw new InvalidOperationException("The fixture frame size cannot change in place.");
        }
        stream.Position = slot * bytes.Length;
        stream.Write(bytes);
        stream.Flush(true);
    }

    public void Dispose() => File.Delete(Path);
}

internal sealed class TelemetryPathFixture : IDisposable
{
    public TelemetryPathFixture()
    {
        LocalRoot = Path.Combine(Path.GetTempPath(), "FPVChaseAndTag-path-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(LocalRoot);
    }

    public string LocalRoot { get; }
    public string ManifestPath => Path.Combine(LocalRoot, "FPVChaseAndTag", "Install", "install-manifest.json");
    public string FallbackPath => Path.Combine(TelemetryPaths.GetDataDirectory(LocalRoot), "uncrashed-v2.bin");

    public string WriteManifest(bool useExpectedOutput, bool legacy = false, bool corruptProtocol = false)
    {
        var binaryDirectory = Path.Combine(LocalRoot, "fake-game", "Uncrashed", "Binaries", "Win64");
        var expectedOutput = Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry", "Scripts",
            legacy ? "uncrashed-v1.bin" : "uncrashed-v2.bin");
        var output = useExpectedOutput ? expectedOutput : Path.Combine(LocalRoot, "foreign", "uncrashed-v2.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(expectedOutput)!);
        var telemetry = new Dictionary<string, object?>
        {
            ["outputPath"] = output,
        };
        if (!legacy)
        {
            telemetry["protocol"] = corruptProtocol ? 1 : 2;
            telemetry["fileSize"] = corruptProtocol ? TelemetryFrameCodec.LegacyFileSize : TelemetryFrameCodec.FileSize;
        }
        File.WriteAllText(ManifestPath, System.Text.Json.JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            application = "FPV Chase & Tag",
            game = new { binaryDirectory },
            telemetry,
        }));
        return Path.GetFullPath(expectedOutput);
    }

    public void Dispose() => Directory.Delete(LocalRoot, recursive: true);
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Expected true.");
        }
    }

    public static void False(bool condition, string? message = null) => True(!condition, message ?? "Expected false.");

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }
}
