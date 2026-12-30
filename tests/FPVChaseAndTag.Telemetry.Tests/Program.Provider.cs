using System.Numerics;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void DefaultPathIsAppLocal()
    {
        using var fixture = new TelemetryPathFixture();
        var expected = Path.Combine(fixture.LocalRoot, "FPVChaseAndTag", "Telemetry", "uncrashed-v2.bin");
        Assert.Equal(Path.GetFullPath(expected), Path.GetFullPath(TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot)));
    }

    static void InstallManifestSelectsModuleIpc()
    {
        using var fixture = new TelemetryPathFixture();
        var expected = fixture.WriteManifest(useExpectedOutput: true);
        Assert.Equal(expected, TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
    }

    static void LegacyInstallManifestSelectsModuleIpc()
    {
        using var fixture = new TelemetryPathFixture();
        var expected = fixture.WriteManifest(useExpectedOutput: true, legacy: true);
        Assert.Equal(expected, TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
    }

    static void HostileManifestFallsBackAppLocal()
    {
        using var fixture = new TelemetryPathFixture();
        fixture.WriteManifest(useExpectedOutput: false);
        var expected = Path.Combine(fixture.LocalRoot, "FPVChaseAndTag", "Telemetry", "uncrashed-v2.bin");
        Assert.Equal(Path.GetFullPath(expected), Path.GetFullPath(TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot)));
    }

    static void ProtocolDriftManifestFallsBackAppLocal()
    {
        using var fixture = new TelemetryPathFixture();
        fixture.WriteManifest(useExpectedOutput: true, corruptProtocol: true);
        var expected = Path.Combine(fixture.LocalRoot, "FPVChaseAndTag", "Telemetry", "uncrashed-v2.bin");
        Assert.Equal(Path.GetFullPath(expected), Path.GetFullPath(TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot)));
    }

    static void MalformedManifestFallsBackAppLocal()
    {
        using var fixture = new TelemetryPathFixture();
        fixture.WriteManifest(useExpectedOutput: true);
        foreach (var text in new[]
        {
            "{}", "[]", "{", "null", """{"schemaVersion":9999999999999999}""",
            """{"schemaVersion":1,"application":"FPV Chase & Tag","game":{},"telemetry":{}}""",
        })
        {
            File.WriteAllText(fixture.ManifestPath, text);
            Assert.True(fixture.FallbackPath == TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
        }
    }

    static void AmbiguousManifestFallsBackAppLocal()
    {
        using var fixture = new TelemetryPathFixture();
        fixture.WriteManifest(useExpectedOutput: true);
        var original = File.ReadAllText(fixture.ManifestPath);
        foreach (var text in new[]
        {
            original.Insert(1, "\"schemaVersion\":2,"),
            original.Replace("\"protocol\":2", "\"protocol\":1,\"protocol\":2", StringComparison.Ordinal),
            original.Replace("Scripts", "Scripts/../Scripts", StringComparison.Ordinal),
            original + new string(' ', 1_048_576),
        })
        {
            Assert.False(original == text);
            File.WriteAllText(fixture.ManifestPath, text);
            Assert.True(fixture.FallbackPath == TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
        }
    }

    static void ProviderEmitsNormalizedSample()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        var provider = CreateObservedProvider(fixture, e =>
        {
            if (e.Kind == TelemetryDiagnosticKind.RawFrameAccepted && e.SourceSequence == 11)
            {
                fixture.WriteSlot(0, CreateFrame(sequence: 12));
            }
        });
        var sample = ReadSamplesAsync(provider, 1).GetAwaiter().GetResult()[0];
        Assert.Equal(12u, sample.Sequence);
        Assert.Equal(new Vector3(1, -2.5f, 10), sample.PositionMeters);
        Assert.Equal(TelemetryDiscontinuity.Started, sample.Discontinuity);
        Assert.False(sample.IsSimulation);
    }

    static void UnavailableIpcFailsWithoutCreatingFiles()
    {
        using var fixture = new TelemetryPathFixture();
        var path = fixture.WriteManifest(useExpectedOutput: true);
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out var error));
        Assert.Equal(TelemetryReadError.FileMissing, error);
        Assert.False(File.Exists(path));
        var data = TelemetryFrameCodec.Encode(CreateFrame());
        File.WriteAllBytes(path, [.. data, .. data]);
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out error));
            Assert.Equal(TelemetryReadError.IoFailure, error);
        }
        Assert.True(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out _));
        File.Delete(path);
        File.Delete(fixture.ManifestPath);
        Assert.True(TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot) == fixture.FallbackPath);
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out error));
        Assert.Equal(TelemetryReadError.FileMissing, error);
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(fixture.FallbackPath));
    }

    static void ReplacedScriptsDirectoryIsRejected()
    {
        using var fixture = new TelemetryPathFixture();
        var path = fixture.WriteManifest(useExpectedOutput: true);
        Assert.True(path == TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
        var scripts = Path.GetDirectoryName(path)!;
        var target = Directory.CreateDirectory(Path.Combine(fixture.LocalRoot, "foreign")).FullName;
        var bytes = TelemetryFrameCodec.Encode(CreateFrame());
        File.WriteAllBytes(Path.Combine(target, Path.GetFileName(path)), [.. bytes, .. bytes]);
        Directory.Delete(scripts);
        try
        {
            Directory.CreateSymbolicLink(scripts, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Console.WriteLine("SKIP directory symlink assertion when link creation is unavailable.");
            return;
        }

        Assert.True(fixture.FallbackPath == TelemetryPaths.GetUncrashedTelemetryFile(fixture.LocalRoot));
        Assert.False(UncrashedTelemetryFileReader.TryReadLatest(path, out _, out var error));
        Assert.Equal(TelemetryReadError.AccessDenied, error);
    }

    static void ProviderStopsWhileWaitingForProgress()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var observed = false;
        var provider = CreateObservedProvider(fixture, e =>
        {
            Assert.Equal(TelemetryDiagnosticKind.RawFrameAccepted, e.Kind);
            Assert.Equal(11u, e.SourceSequence);
            observed = true;
            stop.Cancel();
        });
        var enumerator = provider.ReadAllAsync(stop.Token).GetAsyncEnumerator();
        try
        {
            Assert.False(enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult());
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Cancelling a timer wait is expected and must release the stream.
        }
        finally
        {
            enumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        Assert.True(observed);
        using var exclusive = File.Open(fixture.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    static void ProviderRequiresProgressAfterRestart()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        var provider = CreateObservedProvider(fixture, e =>
        {
            if (e.Kind != TelemetryDiagnosticKind.RawFrameAccepted)
            {
                return;
            }
            switch (e.SourceSequence)
            {
                case 11:
                    fixture.WriteSlot(0, CreateFrame(sequence: 12));
                    break;
                case 12:
                    fixture.WriteSlot(1, CreateFrame(sequence: 1, epoch: 45));
                    fixture.WriteSlot(0, CreateFrame(sequence: 2, epoch: 45));
                    break;
                case 2:
                    fixture.WriteSlot(1, CreateFrame(sequence: 3, epoch: 45));
                    break;
            }
        });
        var samples = ReadSamplesAsync(provider, 2).GetAwaiter().GetResult();
        Assert.Equal(12u, samples[0].Sequence);
        Assert.Equal(3u, samples[1].Sequence);
        Assert.Equal(45u, samples[1].SessionEpoch);
        Assert.Equal(TelemetryDiscontinuity.SessionChanged, samples[1].Discontinuity);
    }

    static void ProviderRequiresProgressAfterFailure()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        var provider = CreateObservedProvider(fixture, e =>
        {
            if (e.Kind == TelemetryDiagnosticKind.ReadRejected)
            {
                Assert.Equal(TelemetryReadError.NoValidFrame, e.ReadError);
                fixture.WriteSlot(1, CreateFrame(sequence: 13));
            }
            if (e.Kind != TelemetryDiagnosticKind.RawFrameAccepted)
            {
                return;
            }
            switch (e.SourceSequence)
            {
                case 11:
                    fixture.WriteSlot(0, CreateFrame(sequence: 12));
                    break;
                case 12:
                    File.WriteAllBytes(fixture.Path, new byte[TelemetryFrameCodec.FileSize]);
                    break;
                case 13:
                    fixture.WriteSlot(0, CreateFrame(sequence: 14));
                    break;
            }
        });
        var samples = ReadSamplesAsync(provider, 2).GetAwaiter().GetResult();
        Assert.Equal(12u, samples[0].Sequence);
        Assert.Equal(14u, samples[1].Sequence);
        Assert.Equal(TelemetryDiscontinuity.Gap, samples[1].Discontinuity);
    }

    static void ProviderSubscriptionsAreIndependent()
    {
        using var fixture = new TelemetryFileFixture(CreateFrame(sequence: 10), CreateFrame(sequence: 11));
        var provider = CreateObservedProvider(fixture, e =>
        {
            if (e.Kind == TelemetryDiagnosticKind.RawFrameAccepted && e.SourceSequence is uint sequence)
            {
                fixture.WriteSlot((int)((sequence + 1) & 1), CreateFrame(sequence: sequence + 1));
            }
        });
        var first = ReadSamplesAsync(provider, 1).GetAwaiter().GetResult();
        var second = ReadSamplesAsync(provider, 1).GetAwaiter().GetResult();
        Assert.Equal(12u, first[0].Sequence);
        Assert.Equal(14u, second[0].Sequence);
        Assert.Equal(TelemetryDiscontinuity.Started, second[0].Discontinuity);
    }

    // Advance the fixture from observed reads. A slow scheduler cannot skip a test input.
    private static UncrashedTelemetryProvider CreateObservedProvider(
        TelemetryFileFixture fixture, Action<TelemetryDiagnosticEvent> observe)
    {
        var clock = new FakeClock();
        var sink = new FixtureDiagnosticSink(e =>
        {
            clock.Now += 10;
            observe(e);
        });
        return new UncrashedTelemetryProvider(fixture.Path, TimeSpan.FromMilliseconds(1), clock: clock, diagnostics: sink);
    }

    private static async Task<List<TelemetrySample>> ReadSamplesAsync(UncrashedTelemetryProvider provider, int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var samples = new List<TelemetrySample>();
        await foreach (var sample in provider.ReadAllAsync(timeout.Token))
        {
            samples.Add(sample);
            if (samples.Count == count)
            {
                return samples;
            }
        }
        throw new InvalidOperationException("The provider stopped early.");
    }
}
