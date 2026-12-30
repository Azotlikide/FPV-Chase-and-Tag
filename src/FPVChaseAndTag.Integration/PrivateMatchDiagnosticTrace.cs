using System.Numerics;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public enum PrivateMatchDiagnosticCategory
{
    Telemetry = 0,
    Transport,
    Clock,
    Synchronization,
    Capture,
    Connection,
    Match,
}

public enum PrivateMatchConnectionState
{
    Starting = 0,
    WaitingForPeer,
    SecureConnected,
    MatchFinishedConnectionRetained,
    RemoteGoodbye,
    Closed,
    Failed,
}

public enum PrivateMatchDiagnosticDirection
{
    None = 0,
    Local,
    Sent,
    Received,
}

public enum PrivateMatchDiagnosticDecision
{
    Observed = 0,
    Accepted,
    Rejected,
    AwaitingSamples,
    NoNewCommonTime,
    Stale,
    FairnessGateClosed,
    Boundary,
    OutsideRadius,
    RecaptureProtection,
    TimingAmbiguous,
}

public enum PrivateMatchParticipantSlot
{
    None = 0,
    Host,
    Client,
    Other,
}

public enum PrivateMatchTimestampUnit
{
    ProviderClockTicks = 0,
    NetworkMicroseconds,
}

public sealed record PrivateMatchDiagnosticEntry
{
    public required ulong Index { get; init; }
    public required PrivateMatchDiagnosticCategory Category { get; init; }
    public required PrivateMatchDiagnosticDecision Decision { get; init; }
    public PrivateMatchDiagnosticDirection Direction { get; init; }
    public long MonotonicTimestamp { get; init; }
    public PrivateMatchTimestampUnit TimestampUnit { get; init; }
    public ulong? ProtocolSequence { get; init; }
    public ulong? TrajectoryGeneration { get; init; }
    public ProtocolMessageType? MessageType { get; init; }
    public TelemetryDiagnosticKind? TelemetryKind { get; init; }
    public uint? SourceSequence { get; init; }
    public uint? SessionEpoch { get; init; }
    public uint? SpawnGeneration { get; init; }
    public float? X { get; init; }
    public float? Y { get; init; }
    public float? Z { get; init; }
    public bool? PositionIsCentimeters { get; init; }
    public bool? PositionValid { get; init; }
    public PositionBoundary? Boundary { get; init; }
    public TelemetryReadError? ReadError { get; init; }
    public long? MappedHostTimestampMicroseconds { get; init; }
    public long? FrameAgeMicroseconds { get; init; }
    public long? ClockOffsetMicroseconds { get; init; }
    public long? ClockUncertaintyMicroseconds { get; init; }
    public long? ClockRoundTripMicroseconds { get; init; }
    public PrivateMatchParticipantSlot Hunter { get; init; }
    public PrivateMatchParticipantSlot Evader { get; init; }
    public float? ClosestDistanceMeters { get; init; }
    public float? CaptureRadiusMeters { get; init; }
    public long? SegmentDurationTicks { get; init; }
    public PrivateMatchConnectionState? ConnectionState { get; init; }
    public string? DiagnosticCode { get; init; }
    public int? NativeEndReason { get; init; }
    public MatchPhase? MatchPhase { get; init; }
    public ulong? StateVersion { get; init; }
    public GameEventKind? GameEventKind { get; init; }
    public int? CaptureCountDelta { get; init; }
    public PrivateMatchParticipantSlot Actor { get; init; }
    public PrivateMatchParticipantSlot Target { get; init; }
    public long? RunningElapsedTicks { get; init; }
    public long? MatchRemainingTicks { get; init; }
}

public sealed record PrivateMatchDiagnosticRuntimeSnapshot
{
    public required DateTimeOffset CapturedAtUtc { get; init; }
    public required string FrameworkDescription { get; init; }
    public required string OperatingSystemDescription { get; init; }
    public required string ProcessArchitecture { get; init; }
    public required string OperatingSystemArchitecture { get; init; }
    public required int LogicalProcessorCount { get; init; }
    public required long ManagedHeapBytes { get; init; }
    public required long ProcessWorkingSetBytes { get; init; }
    public required long ProcessPrivateMemoryBytes { get; init; }
    public required long ProcessTotalProcessorTimeTicks { get; init; }
    public required int ProcessThreadCount { get; init; }
    public long? GcAvailableMemoryBytes { get; init; }

    internal static PrivateMatchDiagnosticRuntimeSnapshot Capture()
    {
        var availableMemory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        long workingSet = 0;
        long privateMemory = 0;
        long processorTimeTicks = 0;
        var threadCount = 0;
        try
        {
            using var process = Process.GetCurrentProcess();
            workingSet = Math.Max(0, process.WorkingSet64);
            privateMemory = Math.Max(0, process.PrivateMemorySize64);
            processorTimeTicks = Math.Max(0, process.TotalProcessorTime.Ticks);
            threadCount = Math.Clamp(process.Threads.Count, 0, 65_536);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or
                                          NotSupportedException)
        {
            // Runtime metadata is diagnostic only and must not prevent play.
        }

        return new()
        {
            CapturedAtUtc = DateTimeOffset.UtcNow,
            FrameworkDescription = Bound(RuntimeInformation.FrameworkDescription),
            OperatingSystemDescription = Bound(RuntimeInformation.OSDescription),
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            OperatingSystemArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            LogicalProcessorCount = Math.Clamp(Environment.ProcessorCount, 1, 4_096),
            ManagedHeapBytes = Math.Max(0, GC.GetTotalMemory(forceFullCollection: false)),
            ProcessWorkingSetBytes = workingSet,
            ProcessPrivateMemoryBytes = privateMemory,
            ProcessTotalProcessorTimeTicks = processorTimeTicks,
            ProcessThreadCount = threadCount,
            GcAvailableMemoryBytes = availableMemory > 0 ? availableMemory : null,
        };
    }

    private static string Bound(string value)
    {
        var clean = new string(value.Where(character => !char.IsControl(character)).Take(128).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? "unknown" : clean;
    }
}

public sealed record PrivateMatchDiagnosticTraceOptions
{
    public int Capacity { get; init; } = 32_768;

    public int MaximumSerializedBytes { get; init; } = 16 * 1024 * 1024;

    public string? ApplicationVersion { get; init; }

    public string? JournalDirectory { get; init; }

    public long MaximumJournalBytes { get; init; } = 192L * 1024 * 1024;

    public int JournalSegmentBytes { get; init; } = 8 * 1024 * 1024;

    internal void Validate()
    {
        if (Capacity is < 128 or > 131_072)
        {
            throw new ArgumentOutOfRangeException(nameof(Capacity));
        }
        if (MaximumSerializedBytes is < 64 * 1024 or > 64 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumSerializedBytes));
        }
        if (ApplicationVersion is { } version &&
            (version.Length is < 1 or > 64 || version.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '+' and not '_')))
        {
            throw new ArgumentException("The diagnostic application version is invalid.", nameof(ApplicationVersion));
        }
        if (JournalDirectory is { } directory &&
            (string.IsNullOrWhiteSpace(directory) || directory.Length > 1_024 || directory.Contains('\0')))
        {
            throw new ArgumentException("The diagnostic journal directory is invalid.", nameof(JournalDirectory));
        }
        if (MaximumJournalBytes is < 64 * 1024 or > 512L * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumJournalBytes));
        }
        if (JournalSegmentBytes is < 64 * 1024 or > 32 * 1024 * 1024 ||
            JournalSegmentBytes > MaximumJournalBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(JournalSegmentBytes));
        }
    }
}

/// <summary>
/// Explicitly opt-in, bounded evidence for private-match diagnosis. Callers may
/// provide a temporary journal directory to retain the complete sanitized
/// stream while keeping only a small recent window in memory. Entries contain
/// no names, Steam identifiers, invitation data, addresses, filesystem paths
/// or raw map identifiers.
/// </summary>
public sealed class PrivateMatchDiagnosticTrace : ITelemetryDiagnosticSink, ICaptureDecisionSink, IDisposable
{
    private const int MaximumJournalDocumentOverheadBytes = 64 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly object _sync = new();
    private readonly Queue<PrivateMatchDiagnosticEntry> _routineEntries = [];
    private readonly Queue<PrivateMatchDiagnosticEntry> _priorityEntries = [];
    private readonly PrivateMatchDiagnosticTraceOptions _options;
    private readonly DateTimeOffset _createdAtUtc;
    private readonly PrivateMatchDiagnosticJournal? _journal;
    private readonly PrivateMatchDiagnosticRuntimeSnapshot _runtimeAtStart;
    private int _exportLeaseCount;
    private bool _journalDeleteRequested;
    private ulong _nextIndex;
    private ulong _droppedEntries;
    private string? _sessionSide;
    private string? _correlationId;
    private PrivateMatchDiagnosticDecision? _lastSynchronizationDecision;
    private PositionBoundary _lastSynchronizationBoundary;
    private long _lastSynchronizationTimestampMicroseconds = -1;

    public PrivateMatchDiagnosticTrace(PrivateMatchDiagnosticTraceOptions? options = null)
    {
        _options = options ?? new PrivateMatchDiagnosticTraceOptions();
        _options.Validate();
        _createdAtUtc = DateTimeOffset.UtcNow;
        _runtimeAtStart = PrivateMatchDiagnosticRuntimeSnapshot.Capture();
        if (_options.JournalDirectory is { } journalDirectory)
        {
            try
            {
                _journal = new PrivateMatchDiagnosticJournal(
                    journalDirectory,
                    _options.MaximumJournalBytes,
                    _options.JournalSegmentBytes);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                              SecurityException or InvalidOperationException or
                                              ArgumentException or NotSupportedException)
            {
                // Diagnostics must never prevent a private session from
                // starting. The bounded in-memory window remains available.
            }
        }
    }

    public int Count
    {
        get { lock (_sync) { return _routineEntries.Count + _priorityEntries.Count; } }
    }

    public ulong DroppedEntries
    {
        get { lock (_sync) { return _droppedEntries; } }
    }

    public long ExportEntryCount
    {
        get
        {
            lock (_sync)
            {
                return _journal?.RetainedEntries ?? _routineEntries.Count + _priorityEntries.Count;
            }
        }
    }

    public ulong ExportDroppedEntries
    {
        get
        {
            lock (_sync)
            {
                return _journal?.DroppedEntries ?? _droppedEntries;
            }
        }
    }

    public long MaximumExportBytes => _journal is null
        ? _options.MaximumSerializedBytes
        : checked(_options.MaximumJournalBytes + MaximumJournalDocumentOverheadBytes);

    public bool UsesTemporaryJournal => _journal is not null;

    /// <summary>
    /// Keeps the temporary journal alive for the duration of an asynchronous
    /// export. A concurrent session rollover or application shutdown may
    /// request deletion, but physical cleanup is deferred until the last lease
    /// is released.
    /// </summary>
    public IDisposable AcquireExportLease()
    {
        lock (_sync)
        {
            _exportLeaseCount = checked(_exportLeaseCount + 1);
            return new ExportLease(this);
        }
    }

    /// <summary>
    /// Adds only a role and a one-way correlation fingerprint to the export.
    /// The raw session and match identifiers are never retained.
    /// </summary>
    public void SetSessionContext(string side, string sessionId, string matchId)
    {
        if (side is not ("host" or "client") || sessionId.Length != 32 ||
            sessionId.Any(character => !Uri.IsHexDigit(character)) ||
            string.IsNullOrWhiteSpace(matchId) || matchId.Length > 64 || matchId.Any(char.IsControl))
        {
            throw new ArgumentException("The diagnostic session context is invalid.");
        }

        var material = Encoding.UTF8.GetBytes($"FPVCT-DIAGNOSTIC\0{sessionId}\0{matchId}");
        var fingerprint = Convert.ToHexString(SHA256.HashData(material).AsSpan(0, 12)).ToLowerInvariant();
        CryptographicOperations.ZeroMemory(material);
        lock (_sync)
        {
            if ((_sessionSide is not null && !string.Equals(_sessionSide, side, StringComparison.Ordinal)) ||
                (_correlationId is not null && !string.Equals(_correlationId, fingerprint, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("The diagnostic trace already belongs to another session.");
            }
            _sessionSide = side;
            _correlationId = fingerprint;
        }
    }

    public IReadOnlyList<PrivateMatchDiagnosticEntry> Snapshot()
    {
        lock (_sync)
        {
            return MergeEntriesUnsafe();
        }
    }

    public void Record(TelemetryDiagnosticEvent diagnosticEvent)
    {
        var position = Sanitize(diagnosticEvent.Position);
        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Telemetry,
            Decision = diagnosticEvent.Kind == TelemetryDiagnosticKind.ReadRejected
                ? PrivateMatchDiagnosticDecision.Rejected
                : PrivateMatchDiagnosticDecision.Observed,
            Direction = PrivateMatchDiagnosticDirection.Local,
            MonotonicTimestamp = diagnosticEvent.LocalMonotonicTimestamp,
            TimestampUnit = PrivateMatchTimestampUnit.ProviderClockTicks,
            TelemetryKind = diagnosticEvent.Kind,
            SourceSequence = diagnosticEvent.SourceSequence,
            SessionEpoch = diagnosticEvent.SessionEpoch,
            SpawnGeneration = diagnosticEvent.SpawnGeneration,
            X = position?.X,
            Y = position?.Y,
            Z = position?.Z,
            PositionIsCentimeters = diagnosticEvent.Position is null ? null : diagnosticEvent.PositionIsCentimeters,
            PositionValid = diagnosticEvent.Position is null ? null : diagnosticEvent.PositionValid,
            Boundary = diagnosticEvent.Discontinuity.ToPositionBoundary(),
            ReadError = diagnosticEvent.ReadError,
        });
    }

    public void Record(CaptureDecision decision)
    {
        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Capture,
            Decision = decision.Reason switch
            {
                CaptureDecisionReason.Accepted => PrivateMatchDiagnosticDecision.Accepted,
                CaptureDecisionReason.OutsideRadius => PrivateMatchDiagnosticDecision.OutsideRadius,
                CaptureDecisionReason.TimingAmbiguous => PrivateMatchDiagnosticDecision.TimingAmbiguous,
                CaptureDecisionReason.RecaptureProtection => PrivateMatchDiagnosticDecision.RecaptureProtection,
                _ => PrivateMatchDiagnosticDecision.Rejected,
            },
            Direction = PrivateMatchDiagnosticDirection.Local,
            MonotonicTimestamp = decision.SegmentEndTimestamp,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            Hunter = ToSlot(decision.Hunter),
            Evader = ToSlot(decision.Evader),
            ClosestDistanceMeters = FiniteOrNull(decision.ClosestDistanceMeters),
            CaptureRadiusMeters = FiniteOrNull(decision.CaptureRadiusMeters),
            SegmentDurationTicks = decision.SegmentDuration.Ticks,
        });
    }

    public void RecordTransport(
        PrivateMatchDiagnosticDirection direction,
        ProtocolMessageType messageType,
        ulong sequence,
        long timestampMicroseconds,
        bool accepted)
    {
        if (direction is not (PrivateMatchDiagnosticDirection.Sent or PrivateMatchDiagnosticDirection.Received))
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }
        if (!Enum.IsDefined(messageType) || sequence == 0 || timestampMicroseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence));
        }

        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Transport,
            Decision = accepted ? PrivateMatchDiagnosticDecision.Accepted : PrivateMatchDiagnosticDecision.Rejected,
            Direction = direction,
            MonotonicTimestamp = timestampMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            ProtocolSequence = sequence,
            MessageType = messageType,
        });
    }

    public void RecordAuthoritativeState(
        PrivateMatchDiagnosticDirection direction,
        long timestampMicroseconds,
        AuthoritativeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (direction is not (PrivateMatchDiagnosticDirection.Local or
                              PrivateMatchDiagnosticDirection.Sent or
                              PrivateMatchDiagnosticDirection.Received) ||
            timestampMicroseconds < 0 || state.StateVersion == 0 || !Enum.IsDefined(state.Phase) ||
            state.RunningElapsedTicks < 0 || state.MatchRemainingTicks is < 0 ||
            state.Players is null || state.Players.Count is < 2 or > 8 ||
            state.LastEvent is { Kind: var kind, CaptureCountDelta: var captureCountDelta } &&
                (!Enum.IsDefined(kind) ||
                (kind == GameEventKind.Capture
                    ? captureCountDelta is < 0 or > 8
                    : captureCountDelta != 0)))
        {
            throw new ArgumentException("The authoritative diagnostic state is invalid.", nameof(state));
        }

        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Match,
            Decision = PrivateMatchDiagnosticDecision.Observed,
            Direction = direction,
            MonotonicTimestamp = timestampMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            MatchPhase = state.Phase,
            StateVersion = state.StateVersion,
            GameEventKind = state.LastEvent?.Kind,
            CaptureCountDelta = state.LastEvent?.CaptureCountDelta,
            Actor = ToSlot(state.LastEvent?.Actor),
            Target = ToSlot(state.LastEvent?.Target),
            RunningElapsedTicks = state.RunningElapsedTicks,
            MatchRemainingTicks = state.MatchRemainingTicks,
        });
    }

    /// <summary>
    /// Records a privacy-safe connection lifecycle transition. Diagnostic codes
    /// are deliberately constrained to bounded machine-readable identifiers;
    /// arbitrary native or exception text is never retained.
    /// </summary>
    public void RecordConnection(
        PrivateMatchConnectionState state,
        long timestampMicroseconds,
        string? diagnosticCode = null,
        int? nativeEndReason = null)
    {
        if (!Enum.IsDefined(state) || timestampMicroseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timestampMicroseconds));
        }

        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Connection,
            Decision = state == PrivateMatchConnectionState.Failed
                ? PrivateMatchDiagnosticDecision.Rejected
                : PrivateMatchDiagnosticDecision.Observed,
            Direction = PrivateMatchDiagnosticDirection.Local,
            MonotonicTimestamp = timestampMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            ConnectionState = state,
            DiagnosticCode = SanitizeDiagnosticCode(diagnosticCode),
            NativeEndReason = nativeEndReason is null or 0 ? null : nativeEndReason,
        });
    }

    public void RecordNormalizedTelemetry(
        PrivateMatchDiagnosticDirection direction,
        long timestampMicroseconds,
        ulong sourceSequence,
        Vector3 positionMeters,
        bool positionValid,
        PositionBoundary boundary,
        bool accepted,
        ulong? trajectoryGeneration = null)
    {
        if (direction is not (PrivateMatchDiagnosticDirection.Local or
                              PrivateMatchDiagnosticDirection.Sent or
                              PrivateMatchDiagnosticDirection.Received) ||
            timestampMicroseconds < 0 || sourceSequence == 0 || !Enum.IsDefined(boundary))
        {
            throw new ArgumentOutOfRangeException(nameof(timestampMicroseconds));
        }

        var position = Sanitize(positionMeters);
        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Telemetry,
            Decision = accepted ? PrivateMatchDiagnosticDecision.Accepted : PrivateMatchDiagnosticDecision.Rejected,
            Direction = direction,
            MonotonicTimestamp = timestampMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            SourceSequence = sourceSequence > uint.MaxValue ? null : (uint)sourceSequence,
            TrajectoryGeneration = trajectoryGeneration,
            X = position?.X,
            Y = position?.Y,
            Z = position?.Z,
            PositionIsCentimeters = false,
            PositionValid = positionValid,
            Boundary = boundary,
        });
    }

    public void RecordClockMapping(long timestampMicroseconds, ClockSyncSample sample, ClockSyncEstimator estimator)
    {
        ArgumentNullException.ThrowIfNull(estimator);
        if (timestampMicroseconds < 0 || sample.RoundTripMicroseconds < 0 || estimator.SampleCount == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timestampMicroseconds));
        }

        Add(new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Clock,
            Decision = PrivateMatchDiagnosticDecision.Accepted,
            Direction = PrivateMatchDiagnosticDirection.Local,
            MonotonicTimestamp = timestampMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            ClockOffsetMicroseconds = estimator.EstimatedHostMinusClientMicroseconds,
            ClockRoundTripMicroseconds = sample.RoundTripMicroseconds,
            ClockUncertaintyMicroseconds = estimator.BestRoundTripMicroseconds / 2,
        });
    }

    public void RecordSynchronizedFrame(
        long hostNowMicroseconds,
        long? frameTimestampMicroseconds,
        SynchronizedFrameStatus status,
        IReadOnlyList<PlayerPositionUpdate>? positions)
    {
        if (hostNowMicroseconds < 0 || frameTimestampMicroseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hostNowMicroseconds));
        }

        var boundary = positions?
            .Select(position => position.Boundary)
            .FirstOrDefault(value => value != PositionBoundary.None) ?? PositionBoundary.None;
        var entry = new PrivateMatchDiagnosticEntry
        {
            Index = 0,
            Category = PrivateMatchDiagnosticCategory.Synchronization,
            Decision = boundary != PositionBoundary.None
                ? PrivateMatchDiagnosticDecision.Boundary
                : status switch
                {
                    SynchronizedFrameStatus.Ready => PrivateMatchDiagnosticDecision.Accepted,
                    SynchronizedFrameStatus.AwaitingSamples => PrivateMatchDiagnosticDecision.AwaitingSamples,
                    SynchronizedFrameStatus.NoNewCommonTime => PrivateMatchDiagnosticDecision.NoNewCommonTime,
                    SynchronizedFrameStatus.Stale => PrivateMatchDiagnosticDecision.Stale,
                    SynchronizedFrameStatus.FairnessGateClosed =>
                        PrivateMatchDiagnosticDecision.FairnessGateClosed,
                    _ => PrivateMatchDiagnosticDecision.Rejected,
                },
            Direction = PrivateMatchDiagnosticDirection.Local,
            MonotonicTimestamp = hostNowMicroseconds,
            TimestampUnit = PrivateMatchTimestampUnit.NetworkMicroseconds,
            MappedHostTimestampMicroseconds = frameTimestampMicroseconds,
            FrameAgeMicroseconds = frameTimestampMicroseconds is { } timestamp
                ? hostNowMicroseconds - timestamp
                : null,
            Boundary = boundary,
            PositionValid = positions?.All(position => position.IsValid),
        };

        lock (_sync)
        {
            // The runtime polls the common-time buffer every few milliseconds.
            // Keep every real frame and boundary, but coalesce identical idle
            // states to a one-second heartbeat so useful source and wire data
            // retain the bounded trace capacity during a normal match.
            if (entry.Decision is not (PrivateMatchDiagnosticDecision.Accepted or
                                       PrivateMatchDiagnosticDecision.Boundary) &&
                _lastSynchronizationDecision == entry.Decision &&
                _lastSynchronizationBoundary == boundary &&
                _lastSynchronizationTimestampMicroseconds >= 0 &&
                hostNowMicroseconds - _lastSynchronizationTimestampMicroseconds < 1_000_000)
            {
                return;
            }

            _lastSynchronizationDecision = entry.Decision;
            _lastSynchronizationBoundary = boundary;
            _lastSynchronizationTimestampMicroseconds = hostNowMicroseconds;
            AddUnsafe(entry);
        }
    }

    public string ToJson()
    {
        using var stream = new MemoryStream();
        WriteJson(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public void WriteJson(Stream destination) =>
        WriteJson(destination, CancellationToken.None);

    public void WriteJson(Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The diagnostic destination must be writable.", nameof(destination));
        }

        if (_journal is null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(ToMemoryUtf8Json());
            return;
        }

        using var writer = new Utf8JsonWriter(destination);
        WriteJson(writer, cancellationToken);
        writer.Flush();
    }

    public void WriteJson(Utf8JsonWriter destination) =>
        WriteJson(destination, CancellationToken.None);

    public void WriteJson(Utf8JsonWriter destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        if (_journal is null)
        {
            using var document = JsonDocument.Parse(ToMemoryUtf8Json());
            document.RootElement.WriteTo(destination);
            return;
        }

        string? sessionSide;
        string? correlationId;
        int memoryWindowEntries;
        ulong memoryWindowDroppedEntries;
        PrivateMatchDiagnosticJournalSnapshot journalSnapshot;
        lock (_sync)
        {
            sessionSide = _sessionSide;
            correlationId = _correlationId;
            memoryWindowEntries = _routineEntries.Count + _priorityEntries.Count;
            memoryWindowDroppedEntries = _droppedEntries;
            journalSnapshot = _journal.SealForExport();
        }

        destination.WriteStartObject();
        destination.WriteNumber("schemaVersion", 4);
        destination.WriteString("createdAtUtc", _createdAtUtc);
        destination.WriteString("exportedAtUtc", DateTimeOffset.UtcNow);
        if (_options.ApplicationVersion is { } applicationVersion)
        {
            destination.WriteString("applicationVersion", applicationVersion);
        }
        else
        {
            destination.WriteNull("applicationVersion");
        }
        if (sessionSide is null)
        {
            destination.WriteNull("sessionSide");
        }
        else
        {
            destination.WriteString("sessionSide", sessionSide);
        }
        if (correlationId is null)
        {
            destination.WriteNull("correlationId");
        }
        else
        {
            destination.WriteString("correlationId", correlationId);
        }
        destination.WriteBoolean("publicShareSafe", false);
        destination.WriteBoolean("directIdentifiersRedacted", true);
        destination.WriteBoolean("containsExactTrajectory", true);
        destination.WriteBoolean("temporaryJournal", true);
        destination.WritePropertyName("runtimeAtStart");
        JsonSerializer.Serialize(destination, _runtimeAtStart, JsonOptions);
        destination.WritePropertyName("runtimeAtExport");
        JsonSerializer.Serialize(
            destination,
            PrivateMatchDiagnosticRuntimeSnapshot.Capture(),
            JsonOptions);
        destination.WriteNumber("memoryWindowEntries", memoryWindowEntries);
        destination.WriteNumber("memoryWindowDroppedEntries", memoryWindowDroppedEntries);
        destination.WriteStartArray("entries");
        var (writtenEntries, rejectedEntries) = _journal.WriteEntries(
            journalSnapshot,
            destination,
            JsonOptions,
            cancellationToken);
        destination.WriteEndArray();
        destination.WriteNumber("retainedEntries", writtenEntries);
        var exportedDrops = journalSnapshot.DroppedEntries > ulong.MaxValue - rejectedEntries
            ? ulong.MaxValue
            : journalSnapshot.DroppedEntries + rejectedEntries;
        destination.WriteNumber("droppedEntries", exportedDrops);
        destination.WriteEndObject();
    }

    private byte[] ToMemoryUtf8Json()
    {
        List<PrivateMatchDiagnosticEntry> entries;
        ulong dropped;
        string? sessionSide;
        string? correlationId;
        lock (_sync)
        {
            entries = MergeEntriesUnsafe();
            dropped = _droppedEntries;
            sessionSide = _sessionSide;
            correlationId = _correlationId;
        }

        while (true)
        {
            var document = new
            {
                schemaVersion = 3,
                createdAtUtc = _createdAtUtc,
                exportedAtUtc = DateTimeOffset.UtcNow,
                applicationVersion = _options.ApplicationVersion,
                sessionSide,
                correlationId,
                publicShareSafe = false,
                directIdentifiersRedacted = true,
                containsExactTrajectory = true,
                runtimeAtStart = _runtimeAtStart,
                runtimeAtExport = PrivateMatchDiagnosticRuntimeSnapshot.Capture(),
                retainedEntries = entries.Count,
                droppedEntries = dropped,
                entries,
            };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
            if (bytes.Length <= _options.MaximumSerializedBytes)
            {
                return bytes;
            }
            if (entries.Count == 0)
            {
                throw new InvalidOperationException("The diagnostic header exceeds the configured export limit.");
            }
            var routineIndex = entries.FindIndex(entry => !IsPriority(entry));
            entries.RemoveAt(routineIndex >= 0 ? routineIndex : 0);
            dropped++;
        }
    }

    private void Add(PrivateMatchDiagnosticEntry entry)
    {
        lock (_sync)
        {
            AddUnsafe(entry);
        }
    }

    private void AddUnsafe(PrivateMatchDiagnosticEntry entry)
    {
        var indexed = entry with { Index = ++_nextIndex };
        var priority = IsPriority(indexed);
        if (_journal is not null)
        {
            var serialized = JsonSerializer.SerializeToUtf8Bytes(indexed, JsonOptions);
            _journal.TryAppend(indexed.Index, serialized, flushImmediately: priority);
        }
        (priority ? _priorityEntries : _routineEntries).Enqueue(indexed);
        while (_routineEntries.Count + _priorityEntries.Count > _options.Capacity)
        {
            if (priority && _routineEntries.Count > 0)
            {
                _routineEntries.Dequeue();
            }
            else if (!priority && _routineEntries.Count > 0)
            {
                _routineEntries.Dequeue();
            }
            else
            {
                _priorityEntries.Dequeue();
            }
            _droppedEntries++;
        }
    }

    private List<PrivateMatchDiagnosticEntry> MergeEntriesUnsafe() =>
        _routineEntries
            .Concat(_priorityEntries)
            .OrderBy(entry => entry.Index)
            .ToList();

    private static bool IsPriority(PrivateMatchDiagnosticEntry entry) =>
        entry.Category is PrivateMatchDiagnosticCategory.Connection or PrivateMatchDiagnosticCategory.Clock ||
        entry.Category == PrivateMatchDiagnosticCategory.Capture &&
            entry.Decision == PrivateMatchDiagnosticDecision.Accepted ||
        entry.Category == PrivateMatchDiagnosticCategory.Telemetry &&
            (entry.Decision == PrivateMatchDiagnosticDecision.Rejected ||
             entry.Boundary is not null and not PositionBoundary.None ||
             entry.ReadError is not null and not TelemetryReadError.None) ||
        entry.Category == PrivateMatchDiagnosticCategory.Synchronization &&
            entry.Decision is PrivateMatchDiagnosticDecision.Boundary or PrivateMatchDiagnosticDecision.Stale ||
        entry.Category == PrivateMatchDiagnosticCategory.Match && entry.GameEventKind is not null ||
        entry.Category == PrivateMatchDiagnosticCategory.Transport && entry.MessageType is
            ProtocolMessageType.StartReadinessProbe or
            ProtocolMessageType.StartReadinessAcknowledgement or
            ProtocolMessageType.StartSchedule or
            ProtocolMessageType.StartScheduleAcknowledgement or
            ProtocolMessageType.RoleTransitionSchedule or
            ProtocolMessageType.RoleTransitionScheduleAcknowledgement or
            ProtocolMessageType.RoleTransitionCommit or
            ProtocolMessageType.RoleTransitionCommitAcknowledgement or
            ProtocolMessageType.RoleTransitionCancellation;

    public void Complete()
    {
        lock (_sync)
        {
            _journal?.Complete();
        }
    }

    public void DeleteTemporaryJournal()
    {
        lock (_sync)
        {
            if (_exportLeaseCount > 0)
            {
                _journalDeleteRequested = true;
                return;
            }
            _journal?.Delete();
        }
    }

    public void Dispose()
    {
        Complete();
        DeleteTemporaryJournal();
        GC.SuppressFinalize(this);
    }

    private void ReleaseExportLease()
    {
        lock (_sync)
        {
            if (_exportLeaseCount <= 0)
            {
                return;
            }

            _exportLeaseCount--;
            if (_exportLeaseCount == 0 && _journalDeleteRequested)
            {
                _journal?.Delete();
            }
        }
    }

    private sealed class ExportLease(PrivateMatchDiagnosticTrace owner) : IDisposable
    {
        private PrivateMatchDiagnosticTrace? _owner = owner;

        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _owner, null);
            current?.ReleaseExportLease();
        }
    }

    internal static bool IsPersistedEntryValid(PrivateMatchDiagnosticEntry? entry)
    {
        if (entry is null || entry.Index == 0 || entry.MonotonicTimestamp < 0 ||
            !Enum.IsDefined(entry.Category) || !Enum.IsDefined(entry.Decision) ||
            !Enum.IsDefined(entry.Direction) || !Enum.IsDefined(entry.TimestampUnit) ||
            entry.MessageType is { } messageType && !Enum.IsDefined(messageType) ||
            entry.TelemetryKind is { } telemetryKind && !Enum.IsDefined(telemetryKind) ||
            entry.Boundary is { } boundary && !Enum.IsDefined(boundary) ||
            entry.ReadError is { } readError && !Enum.IsDefined(readError) ||
            entry.ConnectionState is { } connectionState && !Enum.IsDefined(connectionState) ||
            !Enum.IsDefined(entry.Hunter) || !Enum.IsDefined(entry.Evader) ||
            entry.MatchPhase is { } matchPhase && !Enum.IsDefined(matchPhase) ||
            entry.StateVersion is 0 ||
            entry.GameEventKind is { } gameEventKind && !Enum.IsDefined(gameEventKind) ||
            entry.CaptureCountDelta is < 0 or > 8 ||
            !Enum.IsDefined(entry.Actor) || !Enum.IsDefined(entry.Target) ||
            entry.RunningElapsedTicks is < 0 || entry.MatchRemainingTicks is < 0 ||
            entry.X is { } x && !float.IsFinite(x) ||
            entry.Y is { } y && !float.IsFinite(y) ||
            entry.Z is { } z && !float.IsFinite(z) ||
            entry.ClosestDistanceMeters is { } distance && (!float.IsFinite(distance) || distance < 0) ||
            entry.CaptureRadiusMeters is { } radius && (!float.IsFinite(radius) || radius <= 0) ||
            entry.SegmentDurationTicks is < 0)
        {
            return false;
        }

        return entry.DiagnosticCode is null ||
            string.Equals(entry.DiagnosticCode, SanitizeDiagnosticCode(entry.DiagnosticCode), StringComparison.Ordinal);
    }

    private static Vector3? Sanitize(Vector3? value) => value is { } position &&
        float.IsFinite(position.X) && float.IsFinite(position.Y) && float.IsFinite(position.Z)
            ? position
            : null;

    private static float? FiniteOrNull(float? value) => value is { } number && float.IsFinite(number)
        ? number
        : null;

    private static string? SanitizeDiagnosticCode(string? value)
    {
        if (value is null)
        {
            return null;
        }

        return value.Length is >= 1 and <= 64 &&
               value.All(character => char.IsAsciiLetterLower(character) ||
                                      char.IsAsciiDigit(character) ||
                                      character == '-')
            ? value
            : "connection-failed";
    }

    private static PrivateMatchParticipantSlot ToSlot(PlayerId playerId) => playerId.Value switch
    {
        PrivateMatchOptions.HostParticipantId => PrivateMatchParticipantSlot.Host,
        PrivateMatchOptions.ClientParticipantId => PrivateMatchParticipantSlot.Client,
        _ => PrivateMatchParticipantSlot.Other,
    };

    private static PrivateMatchParticipantSlot ToSlot(string? playerId) => playerId switch
    {
        null => PrivateMatchParticipantSlot.None,
        PrivateMatchOptions.HostParticipantId => PrivateMatchParticipantSlot.Host,
        PrivateMatchOptions.ClientParticipantId => PrivateMatchParticipantSlot.Client,
        _ => PrivateMatchParticipantSlot.Other,
    };
}
