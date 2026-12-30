using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Coordinates ready and exact-schedule round trips before the host commits a
/// countdown instant. All timestamps produced here belong to the host
/// monotonic timeline.
/// </summary>
internal sealed class HostStartSynchronizer
{
    internal const long ProbeRetryMicroseconds = 2_000_000;
    internal const long MinimumScheduleLeadMicroseconds = 1_000_000;
    internal const long MaximumScheduleLeadMicroseconds = 5_000_000;
    internal const long MinimumScheduleAcknowledgementLeadMicroseconds = 250_000;

    private ulong _lastRequestId;
    private ulong? _pendingRequestId;
    private long _nextProbeAtMicroseconds;
    private StartScheduleMessage? _pendingSchedule;
    private bool _scheduleCommitted;
    private ulong? _committedRequestId;
    private StartScheduleMessage? _committedSchedule;

    public ulong? PendingRequestId => _pendingRequestId;

    public ulong? ActiveRequestId =>
        _pendingSchedule?.RequestId ?? _pendingRequestId ?? _committedRequestId;

    public StartScheduleMessage? CommittedSchedule => _committedSchedule;

    public StartReadinessProbeMessage? Tick(
        string matchId,
        long hostNowMicroseconds,
        bool startRequested,
        bool readyToStart)
    {
        ValidateMatchAndTime(matchId, hostNowMicroseconds);
        if (!startRequested || !readyToStart)
        {
            Reset();
            return null;
        }

        if (_scheduleCommitted)
        {
            return null;
        }

        if (_pendingSchedule is { } pendingSchedule)
        {
            var acknowledgementDeadline = pendingSchedule.CountdownStartHostMicroseconds -
                MinimumScheduleAcknowledgementLeadMicroseconds;
            if (hostNowMicroseconds < acknowledgementDeadline)
            {
                return null;
            }
            _pendingSchedule = null;
        }

        if (_pendingRequestId is not null && hostNowMicroseconds < _nextProbeAtMicroseconds)
        {
            return null;
        }

        _lastRequestId = checked(_lastRequestId + 1);
        _pendingRequestId = _lastRequestId;
        _nextProbeAtMicroseconds = SaturatingAdd(hostNowMicroseconds, ProbeRetryMicroseconds);
        return new StartReadinessProbeMessage(matchId, _lastRequestId);
    }

    public bool TryCommit(
        StartReadinessAcknowledgementMessage acknowledgement,
        string expectedMatchId,
        long hostNowMicroseconds,
        bool readyToStart,
        TimeSpan countdown,
        int roundTripMilliseconds,
        int maximumJitterMicroseconds,
        out StartScheduleMessage schedule)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);
        schedule = null!;
        ValidateMatchAndTime(expectedMatchId, hostNowMicroseconds);
        if (countdown < TimeSpan.Zero || countdown > TimeSpan.FromSeconds(60))
        {
            throw new ArgumentOutOfRangeException(nameof(countdown));
        }
        if (roundTripMilliseconds < 0 || maximumJitterMicroseconds < 0)
        {
            return false;
        }
        if (!readyToStart || _pendingRequestId != acknowledgement.RequestId ||
            !string.Equals(expectedMatchId, acknowledgement.MatchId, StringComparison.Ordinal))
        {
            return false;
        }

        var lead = CalculateScheduleLeadMicroseconds(roundTripMilliseconds, maximumJitterMicroseconds);
        var countdownStart = SaturatingAdd(hostNowMicroseconds, lead);
        var countdownDurationMicroseconds = checked(countdown.Ticks / 10);
        var runningStart = SaturatingAdd(countdownStart, countdownDurationMicroseconds);
        schedule = new StartScheduleMessage(
            expectedMatchId,
            acknowledgement.RequestId,
            countdownStart,
            runningStart);
        ClearPendingProbe();
        _pendingSchedule = schedule;
        return true;
    }

    public bool TryConfirmSchedule(
        StartScheduleAcknowledgementMessage acknowledgement,
        string expectedMatchId,
        long hostNowMicroseconds,
        bool readyToStart,
        out long countdownStartHostMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);
        ValidateMatchAndTime(expectedMatchId, hostNowMicroseconds);
        countdownStartHostMicroseconds = 0;
        if (_pendingSchedule is not { } schedule ||
            !readyToStart ||
            acknowledgement.RequestId != schedule.RequestId ||
            acknowledgement.CountdownStartHostMicroseconds != schedule.CountdownStartHostMicroseconds ||
            !string.Equals(acknowledgement.MatchId, expectedMatchId, StringComparison.Ordinal))
        {
            return false;
        }

        var acknowledgementDeadline = schedule.CountdownStartHostMicroseconds -
            MinimumScheduleAcknowledgementLeadMicroseconds;
        if (hostNowMicroseconds >= acknowledgementDeadline)
        {
            _pendingSchedule = null;
            return false;
        }

        countdownStartHostMicroseconds = schedule.CountdownStartHostMicroseconds;
        _pendingSchedule = null;
        _scheduleCommitted = true;
        _committedRequestId = schedule.RequestId;
        _committedSchedule = schedule;
        return true;
    }

    public bool TryCreateCancellation(
        string expectedMatchId,
        string reason,
        out StartScheduleCancellationMessage cancellation)
    {
        cancellation = null!;
        if (ActiveRequestId is not { } requestId)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(expectedMatchId) || expectedMatchId.Length > 64 ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 64)
        {
            throw new ArgumentException("The start cancellation is invalid.");
        }

        cancellation = new StartScheduleCancellationMessage(expectedMatchId, requestId, reason);
        Reset();
        return true;
    }

    public void Complete() => Reset();

    public void Reset()
    {
        ClearPendingProbe();
        _pendingSchedule = null;
        _scheduleCommitted = false;
        _committedRequestId = null;
        _committedSchedule = null;
    }

    private void ClearPendingProbe()
    {
        _pendingRequestId = null;
        _nextProbeAtMicroseconds = 0;
    }

    internal static long CalculateScheduleLeadMicroseconds(
        int roundTripMilliseconds,
        int maximumJitterMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(roundTripMilliseconds);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumJitterMicroseconds);
        var boundedRoundTrip = Math.Clamp((long)roundTripMilliseconds * 1_000L, 0, 120_000_000);
        var boundedJitter = Math.Clamp((long)maximumJitterMicroseconds, 0, 120_000_000);
        var measuredMargin = Math.Min(
            MaximumScheduleLeadMicroseconds - MinimumScheduleLeadMicroseconds,
            SaturatingAdd(boundedRoundTrip * 2, boundedJitter * 2));
        return MinimumScheduleLeadMicroseconds + measuredMargin;
    }

    private static void ValidateMatchAndTime(string matchId, long hostNowMicroseconds)
    {
        if (string.IsNullOrWhiteSpace(matchId) || matchId.Length > 64)
        {
            throw new ArgumentException("The match identity is invalid.", nameof(matchId));
        }
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
    }

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;
}

/// <summary>
/// Validates that a proposed host schedule belongs to the probe the client
/// actually acknowledged and converts no timestamp until clock sync exists.
/// </summary>
internal sealed class ClientStartSynchronizer
{
    private ulong? _acknowledgedRequestId;
    private ulong? _acceptedRequestId;

    public ulong? ActiveRequestId => _acceptedRequestId ?? _acknowledgedRequestId;

    public bool TryAcknowledge(
        StartReadinessProbeMessage probe,
        string expectedMatchId,
        bool locallyReady,
        out StartReadinessAcknowledgementMessage acknowledgement)
    {
        ArgumentNullException.ThrowIfNull(probe);
        acknowledgement = null!;
        if (!locallyReady || !string.Equals(probe.MatchId, expectedMatchId, StringComparison.Ordinal))
        {
            return false;
        }

        _acknowledgedRequestId = probe.RequestId;
        acknowledgement = new StartReadinessAcknowledgementMessage(expectedMatchId, probe.RequestId);
        return true;
    }

    public bool TryAcceptSchedule(
        StartScheduleMessage schedule,
        string expectedMatchId,
        long estimatedHostNowMicroseconds,
        TimeSpan expectedCountdown,
        bool locallyReady,
        out StartScheduleAcknowledgementMessage acknowledgement,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        acknowledgement = null!;
        error = string.Empty;
        if (!locallyReady || estimatedHostNowMicroseconds < 0 || expectedCountdown < TimeSpan.Zero ||
            expectedCountdown > TimeSpan.FromSeconds(60))
        {
            error = "invalid local start timeline";
            return false;
        }

        var expectedDurationMicroseconds = expectedCountdown.Ticks / 10;
        var actualDurationMicroseconds = schedule.RunningStartHostMicroseconds -
            schedule.CountdownStartHostMicroseconds;
        var earliestAcceptedStart = Math.Max(0, estimatedHostNowMicroseconds - 100_000);
        var latestAcceptedStart = estimatedHostNowMicroseconds > long.MaxValue - HostStartSynchronizer.MaximumScheduleLeadMicroseconds
            ? long.MaxValue
            : estimatedHostNowMicroseconds + HostStartSynchronizer.MaximumScheduleLeadMicroseconds;
        if (!string.Equals(schedule.MatchId, expectedMatchId, StringComparison.Ordinal) ||
            _acknowledgedRequestId != schedule.RequestId ||
            actualDurationMicroseconds != expectedDurationMicroseconds ||
            schedule.CountdownStartHostMicroseconds < earliestAcceptedStart ||
            schedule.CountdownStartHostMicroseconds > latestAcceptedStart)
        {
            error = "start schedule does not match the acknowledged ready state";
            return false;
        }

        _acknowledgedRequestId = null;
        _acceptedRequestId = schedule.RequestId;
        acknowledgement = new StartScheduleAcknowledgementMessage(
            expectedMatchId,
            schedule.RequestId,
            schedule.CountdownStartHostMicroseconds);
        return true;
    }

    public bool TryCancel(
        StartScheduleCancellationMessage cancellation,
        string expectedMatchId,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        error = string.Empty;
        if (!string.Equals(cancellation.MatchId, expectedMatchId, StringComparison.Ordinal) ||
            ActiveRequestId != cancellation.RequestId)
        {
            error = "start cancellation does not match the active schedule";
            return false;
        }

        Reset();
        return true;
    }

    public void Reset()
    {
        _acknowledgedRequestId = null;
        _acceptedRequestId = null;
    }
}
