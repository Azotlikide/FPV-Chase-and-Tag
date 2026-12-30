using System.Diagnostics;
using System.Numerics;
using System.Text.Json;

namespace FPVChaseAndTag.Telemetry.Probe;

internal static class Program
{
    private static readonly JsonSerializerOptions ReportFormat = new() { WriteIndented = true };

    public static Task<int> Main(string[] args) =>
        RunAsync(args, AppContext.BaseDirectory, () => TelemetryPaths.GetUncrashedTelemetryFile());

    internal static async Task<int> RunAsync(string[] args, string baseDirectory, Func<string> resolveTelemetry)
    {
        try
        {
            var options = ProbeOptions.Parse(args);
            var root = FindProjectRoot(baseDirectory);
            await using var output = OpenReport(root, options.OutputPath);
            return await ObserveAsync(options, output, resolveTelemetry());
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine("Invalid probe options. Use 0.001 to 600 seconds and a new JSON report under artifacts.");
            return 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            Console.Error.WriteLine("Probe unavailable. Check local access and choose an unused report destination.");
            return 1;
        }
    }

    private static async Task<int> ObserveAsync(ProbeOptions options, Stream output, string telemetryPath)
    {
        using var cancellation = new CancellationTokenSource(options.Duration);
        var provider = new UncrashedTelemetryProvider(telemetryPath);
        var samples = new List<TelemetrySample>();
        var wallClock = Stopwatch.StartNew();

        try
        {
            await foreach (var sample in provider.ReadAllAsync(cancellation.Token))
            {
                samples.Add(sample);
                if (!options.Quiet)
                {
                    Console.WriteLine($"valid={sample.PositionValid} boundary={sample.Discontinuity}");
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Expected at the end of the bounded observation window.
        }

        wallClock.Stop();
        var validSamples = samples.Where(sample => sample.PositionValid).ToArray();
        var motion = CalculateMotion(validSamples);
        var readableAtEnd = UncrashedTelemetryFileReader.TryReadLatest(telemetryPath, out var finalFrame, out var finalReadError);
        var telemetryFile = new FileInfo(telemetryPath);
        telemetryFile.Refresh();
        var report = new
        {
            schemaVersion = 1,
            generatedAtUtc = DateTimeOffset.UtcNow,
            application = "FPV Chase & Tag",
            provider = provider.Name,
            simulation = provider.IsSimulation,
            requestedDurationSeconds = options.Duration.TotalSeconds,
            observedDurationSeconds = wallClock.Elapsed.TotalSeconds,
            sampleCount = samples.Count,
            validPositionCount = validSamples.Length,
            approximateFrequencyHz = CalculateFrequency(samples),
            sessions = samples.Select(sample => sample.SessionEpoch).Distinct().Select((_, index) => index + 1).ToArray(),
            spawnGenerations = samples.Select(sample => sample.SpawnGeneration).Distinct().ToArray(),
            maps = samples.Select(sample => sample.MapId).Where(map => map is not null)
                .Distinct().Select((_, index) => $"map-{index + 1}").ToArray(),
            discontinuities = samples.GroupBy(sample => sample.Discontinuity).ToDictionary(group => group.Key.ToString(), group => group.Count()),
            ipc = new
            {
                exists = telemetryFile.Exists,
                lengthBytes = telemetryFile.Exists ? telemetryFile.Length : (long?)null,
                readableAtEnd,
                readError = finalReadError.ToString(),
                finalSequence = finalFrame?.Sequence,
                ageSecondsAtEnd = telemetryFile.Exists
                    ? Math.Max(0, (DateTimeOffset.UtcNow - telemetryFile.LastWriteTimeUtc).TotalSeconds)
                    : (double?)null,
            },
            boundsMeters = validSamples.Length == 0 ? null : new
            {
                minimum = ToCoordinates(new Vector3(
                    validSamples.Min(sample => sample.PositionMeters.X),
                    validSamples.Min(sample => sample.PositionMeters.Y),
                    validSamples.Min(sample => sample.PositionMeters.Z))),
                maximum = ToCoordinates(new Vector3(
                    validSamples.Max(sample => sample.PositionMeters.X),
                    validSamples.Max(sample => sample.PositionMeters.Y),
                    validSamples.Max(sample => sample.PositionMeters.Z))),
            },
            motion,
            status = validSamples.Length > 0 ? "telemetry-observed" : "no-valid-telemetry",
        };

        await JsonSerializer.SerializeAsync(output, report, ReportFormat);
        await output.FlushAsync();
        Console.WriteLine(options.OutputPath is null
            ? "Private JSON report saved under artifacts/test-results."
            : "Private JSON report saved at the requested destination.");
        Console.WriteLine($"Status: {report.status}; samples: {report.sampleCount}; valid: {report.validPositionCount}; approximate Hz: {report.approximateFrequencyHz:F2}");
        return validSamples.Length > 0 ? 0 : 2;
    }

    private static FileStream OpenReport(string projectRoot, string? requestedPath)
    {
        if (requestedPath is not null)
        {
            foreach (var part in requestedPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            {
                if (part != "." && (part.EndsWith('.') || part.EndsWith(' ')))
                {
                    throw new ArgumentException("Invalid report path component.", nameof(requestedPath));
                }
            }
        }

        var root = Path.Combine(projectRoot, "artifacts") + Path.DirectorySeparatorChar;
        var outputPath = requestedPath is null
            ? Path.Combine(root, "test-results", $"telemetry-probe-{DateTime.UtcNow:yyyyMMdd-HHmmssfffffff}.json")
            : Path.GetFullPath(requestedPath, projectRoot);
        if (!outputPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(outputPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Invalid report destination.", nameof(requestedPath));
        }

        var relative = outputPath[root.Length..];
        foreach (var component in relative.Split(Path.DirectorySeparatorChar))
        {
            if (component.Length == 0 || component.AsSpan().ContainsAny(Path.GetInvalidFileNameChars()))
            {
                throw new ArgumentException("Invalid report path component.", nameof(requestedPath));
            }
        }

        var destination = Path.Combine(root, relative);
        var directories = new Stack<DirectoryInfo>();
        for (var directory = new FileInfo(destination).Directory; directory is not null; directory = directory.Parent)
        {
            directories.Push(directory);
        }
        foreach (var directory in directories)
        {
            if (!directory.Exists)
            {
                directory.Create();
                directory.Refresh();
            }
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException("Report directories must not be links.");
            }
        }

        // Reserve before observing so an existing file or link is never opened for writing.
        return new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    private static double CalculateFrequency(List<TelemetrySample> samples)
    {
        if (samples.Count < 2)
        {
            return 0;
        }

        var elapsedTicks = samples[^1].ReceivedTimestamp - samples[0].ReceivedTimestamp;
        return elapsedTicks <= 0 ? 0 : (samples.Count - 1) * Stopwatch.Frequency / (double)elapsedTicks;
    }

    private static object ToCoordinates(Vector3 vector) => new { x = vector.X, y = vector.Y, z = vector.Z };

    private static object? CalculateMotion(TelemetrySample[] samples)
    {
        if (samples.Length < 2)
        {
            return null;
        }

        var maximumDistance = 0d;
        var maximumSpeed = 0d;
        uint? fromSequence = null;
        uint? toSequence = null;
        object? fromPosition = null;
        object? toPosition = null;
        string? fromDiscontinuity = null;
        string? toDiscontinuity = null;
        double? elapsedMilliseconds = null;
        var comparablePairs = 0;
        var spatialJumpCandidates = 0;

        for (var index = 1; index < samples.Length; index++)
        {
            var previous = samples[index - 1];
            var current = samples[index];
            if (current.Discontinuity != TelemetryDiscontinuity.None ||
                previous.SessionEpoch != current.SessionEpoch ||
                previous.SpawnGeneration != current.SpawnGeneration ||
                !StringComparer.Ordinal.Equals(previous.MapId, current.MapId))
            {
                continue;
            }

            var elapsedTicks = current.ReceivedTimestamp - previous.ReceivedTimestamp;
            if (elapsedTicks <= 0)
            {
                continue;
            }

            comparablePairs++;
            var distance = Vector3.Distance(previous.PositionMeters, current.PositionMeters);
            var speed = distance * Stopwatch.Frequency / elapsedTicks;
            if (distance >= 5d && speed > 250d)
            {
                spatialJumpCandidates++;
            }
            if (distance <= maximumDistance)
            {
                continue;
            }

            maximumDistance = distance;
            maximumSpeed = speed;
            fromSequence = previous.Sequence;
            toSequence = current.Sequence;
            fromPosition = ToCoordinates(previous.PositionMeters);
            toPosition = ToCoordinates(current.PositionMeters);
            fromDiscontinuity = previous.Discontinuity.ToString();
            toDiscontinuity = current.Discontinuity.ToString();
            elapsedMilliseconds = elapsedTicks * 1_000d / Stopwatch.Frequency;
        }

        return new
        {
            comparablePairs,
            spatialJumpCandidates,
            maximumStepDistanceMeters = maximumDistance,
            apparentSpeedMetersPerSecond = maximumSpeed,
            elapsedMilliseconds,
            fromSequence,
            toSequence,
            fromPositionMeters = fromPosition,
            toPositionMeters = toPosition,
            fromDiscontinuity,
            toDiscontinuity,
            firstPositionMeters = ToCoordinates(samples[0].PositionMeters),
            lastPositionMeters = ToCoordinates(samples[^1].PositionMeters),
        };
    }

    private static string FindProjectRoot(string startingPath)
    {
        var directory = new DirectoryInfo(startingPath);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FPVChaseAndTag.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root could not be located.");
    }

    private sealed record ProbeOptions(TimeSpan Duration, string? OutputPath, bool Quiet)
    {
        public static ProbeOptions Parse(string[] args)
        {
            TimeSpan? duration = null;
            string? output = null;
            var quiet = false;

            for (var index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--duration-seconds" when duration is null && index + 1 < args.Length:
                        if (!double.TryParse(args[++index], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) ||
                            !double.IsFinite(seconds) || seconds is < 0.001 or > 600)
                        {
                            throw new ArgumentOutOfRangeException(nameof(args), "Duration must be between 0.001 and 600 seconds.");
                        }

                        duration = TimeSpan.FromSeconds(seconds);
                        break;
                    case "--output" when output is null && index + 1 < args.Length:
                        output = args[++index];
                        break;
                    case "--quiet" when !quiet:
                        quiet = true;
                        break;
                    default:
                        throw new ArgumentException("Unknown, repeated or incomplete argument.", nameof(args));
                }
            }

            return new ProbeOptions(duration ?? TimeSpan.FromSeconds(30), output, quiet);
        }
    }
}
