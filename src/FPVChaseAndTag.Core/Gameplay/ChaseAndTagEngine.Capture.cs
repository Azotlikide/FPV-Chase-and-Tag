using System.Numerics;

namespace FPVChaseAndTag.Core.Gameplay;

public sealed partial class ChaseAndTagEngine
{
    private CaptureCandidate[] FindCaptures(
        long startTimestamp,
        Dictionary<PlayerId, PlayerPositionUpdate> start,
        long endTimestamp,
        Dictionary<PlayerId, PlayerPositionUpdate> end,
        TimeSpan intervalDuration,
        out bool timingAmbiguous)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intervalDuration, TimeSpan.Zero);
        timingAmbiguous = false;
        var candidates = new List<CaptureCandidate>();
        foreach (var hunter in _players.Values
                     .Where(player => player.Role == PlayerRole.Hunter)
                     .OrderBy(player => player.PlayerId.Value, StringComparer.Ordinal))
        {
            foreach (var evader in _players.Values
                         .Where(player => player.Role == PlayerRole.Evader)
                         .OrderBy(player => player.PlayerId.Value, StringComparer.Ordinal))
            {
                var radiusAtStart = _rules.GetCaptureRadius(new CaptureRadiusContext(
                    evader.PlayerId,
                    hunter.CurrentHunterTenure,
                    hunter.TotalActiveEscape,
                    evader.TotalActiveEscape));
                var radiusAtEnd = _rules.GetCaptureRadius(new CaptureRadiusContext(
                    evader.PlayerId,
                    hunter.CurrentHunterTenure + intervalDuration,
                    hunter.TotalActiveEscape,
                    evader.TotalActiveEscape + (evader.HasActiveAttempt ? intervalDuration : TimeSpan.Zero)));
                if (IsProtected(hunter.PlayerId, evader.PlayerId))
                {
                    RecordCaptureDecision(
                        hunter.PlayerId,
                        evader.PlayerId,
                        startTimestamp,
                        endTimestamp,
                        null,
                        radiusAtStart,
                        CaptureDecisionReason.RecaptureProtection);
                    continue;
                }

                var hunterSegment = new MotionSegment(
                    startTimestamp,
                    endTimestamp,
                    start[hunter.PlayerId].PositionMeters,
                    end[hunter.PlayerId].PositionMeters,
                    Math.Max(
                        start[hunter.PlayerId].TimingUncertaintyMicroseconds,
                        end[hunter.PlayerId].TimingUncertaintyMicroseconds));
                var evaderSegment = new MotionSegment(
                    startTimestamp,
                    endTimestamp,
                    start[evader.PlayerId].PositionMeters,
                    end[evader.PlayerId].PositionMeters,
                    Math.Max(
                        start[evader.PlayerId].TimingUncertaintyMicroseconds,
                        end[evader.PlayerId].TimingUncertaintyMicroseconds));
                var outcome = SynchronizedCaptureDetector.Evaluate(
                    hunterSegment,
                    evaderSegment,
                    radiusAtStart,
                    radiusAtEnd,
                    out var detection);
                timingAmbiguous |= outcome == CaptureDetectionOutcome.TimingAmbiguous;
                var decisionRadius = radiusAtStart +
                    ((radiusAtEnd - radiusAtStart) * (float)detection.ClosestFraction);
                RecordCaptureDecision(
                    hunter.PlayerId,
                    evader.PlayerId,
                    startTimestamp,
                    endTimestamp,
                    detection.DistanceMeters,
                    decisionRadius,
                    outcome switch
                    {
                        CaptureDetectionOutcome.Captured => CaptureDecisionReason.Accepted,
                        CaptureDetectionOutcome.TimingAmbiguous => CaptureDecisionReason.TimingAmbiguous,
                        _ => CaptureDecisionReason.OutsideRadius,
                    });
                if (outcome == CaptureDetectionOutcome.Captured)
                {
                    candidates.Add(new CaptureCandidate(
                        hunter.PlayerId,
                        evader.PlayerId,
                        detection.ClosestTimestamp,
                        detection.ClosestFraction,
                        detection.DistanceMeters,
                        decisionRadius));
                }
            }
        }

        if (candidates.Count == 0)
        {
            return Array.Empty<CaptureCandidate>();
        }

        var firstTimestamp = candidates.Min(candidate => candidate.Timestamp);
        var simultaneous = candidates
            .Where(candidate => candidate.Timestamp == firstTimestamp)
            .OrderBy(candidate => candidate.Evader.Value, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Hunter.Value, StringComparer.Ordinal)
            .ToArray();
        if (_rules.GameMode == ChaseAndTagGameMode.Classic)
        {
            return [simultaneous.OrderBy(candidate => candidate, CaptureCandidateComparer.Instance).First()];
        }

        // Infection applies the earliest capture of each evader as one
        // externally indivisible host state. A tie between hunters is resolved
        // by stable participant id and never by dictionary iteration order.
        return simultaneous
            .GroupBy(candidate => candidate.Evader)
            .Select(group => group.OrderBy(candidate => candidate.Hunter.Value, StringComparer.Ordinal).First())
            .OrderBy(candidate => candidate.Evader.Value, StringComparer.Ordinal)
            .ToArray();
    }

    private void RecordCaptureDecision(
        PlayerId hunter,
        PlayerId evader,
        long startTimestamp,
        long endTimestamp,
        float? closestDistanceMeters,
        float captureRadiusMeters,
        CaptureDecisionReason reason)
    {
        if (_captureDecisions is null)
        {
            return;
        }

        _captureDecisions.Record(new CaptureDecision(
            hunter,
            evader,
            startTimestamp,
            endTimestamp,
            _clock.GetElapsedTime(startTimestamp, endTimestamp),
            closestDistanceMeters,
            captureRadiusMeters,
            reason));
    }

    private void ApplyCaptures(
        CaptureCandidate[] candidates,
        Dictionary<PlayerId, PlayerPositionUpdate> positions)
    {
        foreach (var candidate in candidates)
        {
            var hunter = GetPlayer(candidate.Hunter);
            var captured = GetPlayer(candidate.Evader);
            hunter.CapturesMade++;
            captured.CapturesSuffered++;
            captured.CompleteAttempt();
            captured.Role = PlayerRole.Hunter;
            captured.CurrentHunterTenure = TimeSpan.Zero;
            if (_rules.GameMode == ChaseAndTagGameMode.Classic)
            {
                hunter.Role = PlayerRole.Evader;
                hunter.CurrentHunterTenure = TimeSpan.Zero;
                hunter.BeginAttempt();
            }

            var pair = PlayerPair.Create(hunter.PlayerId, captured.PlayerId);
            // Accrue has reached the exact contact. Paused host time must
            // never spend this pair's remaining protection.
            _protections[pair] = new PairProtection(_runningElapsed);
            UpdateProtectionSeparation(pair, _protections[pair], positions);
        }

        var first = candidates[0];
        if (_rules.GameMode == ChaseAndTagGameMode.Infection &&
            _players.Values.All(player => player.Role == PlayerRole.Hunter))
        {
            // Keep the final capture batch as the authoritative last event so
            // replicas receive its exact count and role-audio cue. The phase
            // change is part of the same atomic state version.
            FinishInternal(
                MatchFinishReason.AllPlayersInfected,
                first.Timestamp,
                "all evaders infected",
                emitEvent: false);
        }
        Emit(
            GameEventKind.Capture,
            first.Timestamp,
            candidates.Length == 1 ? first.Hunter : null,
            candidates.Length == 1 ? first.Evader : null,
            candidates.Length == 1
                ? FormattableString.Invariant(
                    $"distance={first.DistanceMeters:F3}m radius={first.CaptureRadiusMeters:F3}m state-authoritative")
                : FormattableString.Invariant(
                    $"batch={candidates.Length} earliest-distance={first.DistanceMeters:F3}m state-authoritative"),
            candidates.Length);
    }

    private void UpdateProtections(long timestamp, Dictionary<PlayerId, PlayerPositionUpdate> positions)
    {
        foreach (var (pair, protection) in _protections)
        {
            if (protection.Rearmed)
            {
                continue;
            }

            UpdateProtectionSeparation(pair, protection, positions);
            var cooldownElapsed = protection.CapturedAtRunningElapsed is not { } capturedAt ||
                _runningElapsed - capturedAt >= _rules.RecaptureProtection;
            if (cooldownElapsed && protection.HasSeparated)
            {
                protection.Rearmed = true;
                if (protection.CaptureBased)
                {
                    Emit(GameEventKind.ProtectionRearmed, timestamp, pair.First, pair.Second, "cooldown and separation satisfied");
                }
            }
        }
    }

    private void UpdateProtectionSeparation(
        PlayerPair pair,
        PairProtection protection,
        Dictionary<PlayerId, PlayerPositionUpdate> positions)
    {
        if (protection.HasSeparated || !positions.TryGetValue(pair.First, out var first) || !positions.TryGetValue(pair.Second, out var second))
        {
            return;
        }

        if (Vector3.Distance(first.PositionMeters, second.PositionMeters) >= _rules.RearmDistanceMeters)
        {
            protection.HasSeparated = true;
        }
    }

    private bool IsProtected(PlayerId hunter, PlayerId evader) =>
        _protections.TryGetValue(PlayerPair.Create(hunter, evader), out var protection) && !protection.Rearmed;

    private void InitializeCaptureGates(Dictionary<PlayerId, PlayerPositionUpdate> positions)
    {
        var players = _players.Keys.OrderBy(player => player.Value, StringComparer.Ordinal).ToArray();
        for (var firstIndex = 0; firstIndex < players.Length; firstIndex++)
        {
            for (var secondIndex = firstIndex + 1; secondIndex < players.Length; secondIndex++)
            {
                var pair = PlayerPair.Create(players[firstIndex], players[secondIndex]);
                var protection = new PairProtection();
                _protections[pair] = protection;
                UpdateProtectionSeparation(pair, protection, positions);
                protection.Rearmed = protection.HasSeparated;
            }
        }
    }

    private void DisarmCapturePairs()
    {
        var players = _players.Keys.OrderBy(player => player.Value, StringComparer.Ordinal).ToArray();
        for (var firstIndex = 0; firstIndex < players.Length; firstIndex++)
        {
            for (var secondIndex = firstIndex + 1; secondIndex < players.Length; secondIndex++)
            {
                var pair = PlayerPair.Create(players[firstIndex], players[secondIndex]);
                if (_protections.TryGetValue(pair, out var existing) && existing.CaptureBased && !existing.Rearmed)
                {
                    existing.HasSeparated = false;
                    continue;
                }

                _protections[pair] = new PairProtection();
            }
        }
    }

    private readonly record struct CaptureCandidate(
        PlayerId Hunter,
        PlayerId Evader,
        long Timestamp,
        double Fraction,
        float DistanceMeters,
        float CaptureRadiusMeters);

    private sealed class CaptureCandidateComparer : IComparer<CaptureCandidate>
    {
        public static CaptureCandidateComparer Instance { get; } = new();

        public int Compare(CaptureCandidate left, CaptureCandidate right)
        {
            var timestamp = left.Timestamp.CompareTo(right.Timestamp);
            if (timestamp != 0)
            {
                return timestamp;
            }
            var evader = StringComparer.Ordinal.Compare(left.Evader.Value, right.Evader.Value);
            return evader != 0
                ? evader
                : StringComparer.Ordinal.Compare(left.Hunter.Value, right.Hunter.Value);
        }
    }
}
