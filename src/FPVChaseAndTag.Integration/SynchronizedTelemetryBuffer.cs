using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.Integration;

public readonly record struct TimestampedPlayerPosition(
    PlayerPositionUpdate Update,
    ulong Sequence,
    long HostTimestampMicroseconds);

public readonly record struct SynchronizedTelemetryFrame(
    long HostTimestampMicroseconds,
    IReadOnlyList<PlayerPositionUpdate> Positions);

public enum SynchronizedFrameStatus
{
    Ready,
    AwaitingSamples,
    NoNewCommonTime,
    Stale,
    FairnessGateClosed,
}

/// <summary>
/// Produces one host-timeline frame by interpolating every participant at the
/// same timestamp. It never interpolates through a boundary, epoch, map, or
/// validity change.
/// </summary>
public sealed class SynchronizedTelemetryBuffer
{
    public const int CapacityPerParticipant = 64;
    public const long MaximumFrameAgeMicroseconds = 500_000;
    public const long MaximumInterpolationSpanMicroseconds = 100_000;
    private readonly Dictionary<PlayerId, Queue<TimestampedPlayerPosition>> _samples;
    private readonly Dictionary<PlayerId, Queue<TimestampedPlayerPosition>> _pendingBoundaries;
    private readonly HashSet<PlayerId> _overflowed = [];
    private readonly Dictionary<PlayerId, ulong> _lastSequences;
    private long _lastFrameTimestamp = -1;

    public ulong DroppedSamples { get; private set; }

    public ulong CoalescedBoundaries { get; private set; }

    public SynchronizedTelemetryBuffer(IEnumerable<PlayerId> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);
        var ids = participants.Distinct().ToArray();
        if (ids.Length is < 2 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(participants));
        }
        _samples = ids.ToDictionary(id => id, _ => new Queue<TimestampedPlayerPosition>());
        _pendingBoundaries = ids.ToDictionary(id => id, _ => new Queue<TimestampedPlayerPosition>());
        _lastSequences = ids.ToDictionary(id => id, _ => 0UL);
    }

    public bool TryAdd(TimestampedPlayerPosition sample, out string error)
    {
        error = string.Empty;
        if (!_samples.TryGetValue(sample.Update.PlayerId, out var queue))
        {
            error = "unknown participant";
            return false;
        }
        if (sample.Sequence == 0 || sample.Sequence <= _lastSequences[sample.Update.PlayerId])
        {
            error = "position sequence is duplicate or out of order";
            return false;
        }
        var previousSequence = _lastSequences[sample.Update.PlayerId];
        var sequenceGap = previousSequence != 0 && previousSequence != ulong.MaxValue &&
            sample.Sequence > previousSequence + 1;
        if (sample.HostTimestampMicroseconds < 0 ||
            queue.TryPeek(out var first) && sample.HostTimestampMicroseconds <= queue.Last().HostTimestampMicroseconds)
        {
            error = "position timestamp is not increasing";
            return false;
        }
        if (!sample.Update.HasFinitePosition ||
            sample.Update.IsValid && string.IsNullOrWhiteSpace(sample.Update.MapId) ||
            sample.Update.MapId is { Length: > 128 } || !Enum.IsDefined(sample.Update.Boundary) ||
            sample.Update.TimingUncertaintyMicroseconds < 0)
        {
            error = "position values are invalid";
            return false;
        }

        if (sequenceGap && sample.Update.Boundary == PositionBoundary.None)
        {
            // A normalized sample can be rejected after its sequence has been
            // allocated. Never bridge the next accepted point across that
            // missing trajectory, even when the source-level guard did not see
            // the loss.
            sample = sample with { Update = sample.Update with { Boundary = PositionBoundary.Gap } };
        }
        else if (queue.Count > 0 &&
            sample.HostTimestampMicroseconds - queue.Last().HostTimestampMicroseconds >
                MaximumInterpolationSpanMicroseconds &&
            sample.Update.Boundary == PositionBoundary.None)
        {
            // A long clean chord can create or hide a tag. Treat missing
            // trajectory as a discontinuity for local and remote streams.
            sample = sample with { Update = sample.Update with { Boundary = PositionBoundary.Gap } };
        }

        _lastSequences[sample.Update.PlayerId] = sample.Sequence;
        if (queue.Count >= CapacityPerParticipant)
        {
            queue.Dequeue();
            DroppedSamples++;
            // The loss is at the head. Marking the incoming tail would
            // permit up to 63 earlier points to score across the lost path.
            _overflowed.Add(sample.Update.PlayerId);
        }
        queue.Enqueue(sample);
        if (!sample.Update.IsValid || sample.Update.Boundary != PositionBoundary.None)
        {
            var boundaries = _pendingBoundaries[sample.Update.PlayerId];
            boundaries.Enqueue(sample);
            while (boundaries.Count > CapacityPerParticipant)
            {
                boundaries.Dequeue();
                CoalescedBoundaries++;
            }
        }
        return true;
    }

    /// <summary>
    /// Drops samples from a completed match while preserving the per-peer
    /// sequence guards. The next match therefore requires fresh telemetry and
    /// cannot accept a replay from the previous one.
    /// </summary>
    public void ResetForRematch()
    {
        foreach (var queue in _samples.Values)
        {
            queue.Clear();
        }
        foreach (var queue in _pendingBoundaries.Values)
        {
            queue.Clear();
        }
        _overflowed.Clear();
        _lastFrameTimestamp = -1;
    }

    public SynchronizedFrameStatus TryBuildFrame(
        long hostNowMicroseconds,
        out SynchronizedTelemetryFrame frame)
    {
        frame = default;
        if (_samples.Values.Any(queue => queue.Count == 0))
        {
            return SynchronizedFrameStatus.AwaitingSamples;
        }

        var commonWatermark = _samples.Values.Min(queue => queue.Last().HostTimestampMicroseconds);
        if (hostNowMicroseconds < commonWatermark ||
            hostNowMicroseconds - commonWatermark > MaximumFrameAgeMicroseconds)
        {
            return SynchronizedFrameStatus.Stale;
        }
        if (commonWatermark <= _lastFrameTimestamp)
        {
            return SynchronizedFrameStatus.NoNewCommonTime;
        }

        // The first frame is only a baseline. Afterwards, evaluate the union
        // of every participant's source timestamps up to the common watermark.
        // No endpoint therefore gets to define the scored frame grid alone.
        var candidateTargets = _lastFrameTimestamp < 0
            ? [commonWatermark]
            : _samples.Values
                .SelectMany(queue => queue)
                .Select(sample => sample.HostTimestampMicroseconds)
                .Where(timestamp => timestamp > _lastFrameTimestamp && timestamp <= commonWatermark)
                .Distinct()
                .Order()
                .ToArray();
        var target = candidateTargets.FirstOrDefault(CanBuildAtTime, -1);
        if (target < 0)
        {
            return SynchronizedFrameStatus.AwaitingSamples;
        }

        var positions = new List<PlayerPositionUpdate>(_samples.Count);
        var emittedBoundaries = new List<(PlayerId Participant, int Count)>(_samples.Count);
        foreach (var (participant, queue) in _samples.OrderBy(pair => pair.Key.Value, StringComparer.Ordinal))
        {
            var boundaries = _pendingBoundaries[participant];
            var eligibleBoundaries = boundaries
                .TakeWhile(boundary => boundary.HostTimestampMicroseconds <= target)
                .ToArray();
            if (eligibleBoundaries.Length > 0)
            {
                // A discontinuity is an authoritative trajectory boundary, not
                // a point that may be skipped merely because the other peer did
                // not have a sample at the exact same instant. Surface it once
                // in a synchronized invalid frame so the rules engine clears its
                // previous segment before any post-boundary position is scored.
                positions.Add(WithOverflowBoundary(eligibleBoundaries[^1].Update));
                emittedBoundaries.Add((participant, eligibleBoundaries.Length));
                continue;
            }

            if (!TryAtTime(queue, target, out var position))
            {
                return SynchronizedFrameStatus.AwaitingSamples;
            }
            positions.Add(WithOverflowBoundary(position));
        }

        _lastFrameTimestamp = target;
        _overflowed.Clear();
        foreach (var (participant, count) in emittedBoundaries)
        {
            for (var index = 0; index < count; index++)
            {
                _pendingBoundaries[participant].Dequeue();
            }
            CoalescedBoundaries += checked((ulong)Math.Max(0, count - 1));
        }
        foreach (var queue in _samples.Values)
        {
            while (queue.Count > 2 && queue.ElementAt(1).HostTimestampMicroseconds <= target)
            {
                queue.Dequeue();
            }
        }
        frame = new SynchronizedTelemetryFrame(target, positions);
        return SynchronizedFrameStatus.Ready;
    }

    private PlayerPositionUpdate WithOverflowBoundary(PlayerPositionUpdate update) =>
        _overflowed.Contains(update.PlayerId) && update.Boundary == PositionBoundary.None
            ? update with { Boundary = PositionBoundary.Gap }
            : update;

    private bool CanBuildAtTime(long target)
    {
        foreach (var (participant, queue) in _samples)
        {
            if (_pendingBoundaries[participant]
                .Any(boundary => boundary.HostTimestampMicroseconds <= target))
            {
                continue;
            }
            if (!TryAtTime(queue, target, out _))
            {
                return false;
            }
        }
        return true;
    }

    private static bool TryAtTime(
        Queue<TimestampedPlayerPosition> queue,
        long target,
        out PlayerPositionUpdate update)
    {
        update = null!;
        TimestampedPlayerPosition? before = null;
        TimestampedPlayerPosition? after = null;
        foreach (var sample in queue)
        {
            if (sample.HostTimestampMicroseconds <= target)
            {
                before = sample;
            }
            if (sample.HostTimestampMicroseconds >= target)
            {
                after = sample;
                break;
            }
        }
        if (before is null || after is null)
        {
            return false;
        }
        if (before.Value.HostTimestampMicroseconds == target)
        {
            update = before.Value.Update;
            return true;
        }
        if (after.Value.HostTimestampMicroseconds == target)
        {
            update = after.Value.Update;
            return true;
        }

        var start = before.Value;
        var end = after.Value;
        if (!start.Update.IsValid || !end.Update.IsValid ||
            start.Update.Boundary != PositionBoundary.None || end.Update.Boundary != PositionBoundary.None ||
            start.Update.SessionEpoch != end.Update.SessionEpoch ||
            !string.Equals(start.Update.MapId, end.Update.MapId, StringComparison.Ordinal))
        {
            return false;
        }

        var span = end.HostTimestampMicroseconds - start.HostTimestampMicroseconds;
        if (span <= 0)
        {
            return false;
        }
        var fraction = (float)(target - start.HostTimestampMicroseconds) / span;
        update = start.Update with
        {
            PositionMeters = Vector3.Lerp(start.Update.PositionMeters, end.Update.PositionMeters, fraction),
            Boundary = PositionBoundary.None,
            TimingUncertaintyMicroseconds = Math.Max(
                start.Update.TimingUncertaintyMicroseconds,
                end.Update.TimingUncertaintyMicroseconds),
        };
        return true;
    }
}
