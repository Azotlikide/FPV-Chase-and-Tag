namespace FPVChaseAndTag.Networking.Timing;

public enum ClockSyncRefreshAction
{
    None,
    SendRequest,
    InitialSynchronizationFailed,
}

public readonly record struct ClockSyncRefreshDecision(
    ClockSyncRefreshAction Action,
    long ClientSendMicroseconds = 0);

/// <summary>
/// Schedules monotonic-clock synchronization without using wall-clock time.
/// At most one request is in flight. Initial synchronization fails after a
/// bounded number of attempts; a failed periodic refresh is deferred without
/// invalidating the last accepted mapping.
/// </summary>
public sealed class ClockSyncRefreshScheduler
{
    public const int RequiredInitialSamples = 4;
    public const int MaximumAttemptsPerCycle = 3;
    public const long RefreshIntervalMicroseconds = 10_000_000;
    public const long RequestTimeoutMicroseconds = 2_000_000;

    private long? _pendingClientSendMicroseconds;
    private long _pendingStartedAtMicroseconds;
    private long _nextRequestAtMicroseconds;
    private long _lastRequestTimestampMicroseconds = -1;
    private long _lastObservedNowMicroseconds = -1;
    private int _failedAttempts;

    public long? PendingClientSendMicroseconds => _pendingClientSendMicroseconds;
    public int FailedAttempts => _failedAttempts;

    public ClockSyncRefreshDecision Tick(long nowMicroseconds, int acceptedSampleCount)
    {
        ValidateInputs(nowMicroseconds, acceptedSampleCount);

        var initialSynchronization = acceptedSampleCount < RequiredInitialSamples;
        if (_pendingClientSendMicroseconds is not null)
        {
            if (nowMicroseconds - _pendingStartedAtMicroseconds < RequestTimeoutMicroseconds)
            {
                return default;
            }

            _pendingClientSendMicroseconds = null;
            _failedAttempts++;
        }

        if (_failedAttempts >= MaximumAttemptsPerCycle)
        {
            if (initialSynchronization)
            {
                return new(ClockSyncRefreshAction.InitialSynchronizationFailed);
            }

            // Keep using the last accepted mapping and wait for the next
            // bounded refresh cycle. Telemetry freshness checks remain active.
            _failedAttempts = 0;
            _nextRequestAtMicroseconds = SaturatingAdd(nowMicroseconds, RefreshIntervalMicroseconds);
            return default;
        }

        if (!initialSynchronization && nowMicroseconds < _nextRequestAtMicroseconds)
        {
            return default;
        }

        var requestTimestamp = Math.Max(nowMicroseconds, _lastRequestTimestampMicroseconds + 1);
        _lastRequestTimestampMicroseconds = requestTimestamp;
        _pendingClientSendMicroseconds = requestTimestamp;
        _pendingStartedAtMicroseconds = nowMicroseconds;
        return new(ClockSyncRefreshAction.SendRequest, requestTimestamp);
    }

    public bool IsPending(long clientSendMicroseconds) =>
        _pendingClientSendMicroseconds == clientSendMicroseconds;

    public bool TryComplete(
        long clientSendMicroseconds,
        long nowMicroseconds,
        int acceptedSampleCount)
    {
        ValidateInputs(nowMicroseconds, acceptedSampleCount);
        if (!IsPending(clientSendMicroseconds))
        {
            return false;
        }

        _pendingClientSendMicroseconds = null;
        _failedAttempts = 0;
        _nextRequestAtMicroseconds = acceptedSampleCount >= RequiredInitialSamples
            ? SaturatingAdd(nowMicroseconds, RefreshIntervalMicroseconds)
            : nowMicroseconds;
        return true;
    }

    public bool TryReject(
        long clientSendMicroseconds,
        long nowMicroseconds,
        int acceptedSampleCount)
    {
        ValidateInputs(nowMicroseconds, acceptedSampleCount);
        if (!IsPending(clientSendMicroseconds))
        {
            return false;
        }

        _pendingClientSendMicroseconds = null;
        _failedAttempts++;
        if (acceptedSampleCount >= RequiredInitialSamples &&
            _failedAttempts >= MaximumAttemptsPerCycle)
        {
            _failedAttempts = 0;
            _nextRequestAtMicroseconds = SaturatingAdd(nowMicroseconds, RefreshIntervalMicroseconds);
        }
        return true;
    }

    private void ValidateInputs(long nowMicroseconds, int acceptedSampleCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(nowMicroseconds);
        ArgumentOutOfRangeException.ThrowIfNegative(acceptedSampleCount);
        if (nowMicroseconds < _lastObservedNowMicroseconds)
        {
            throw new InvalidOperationException("The local monotonic clock moved backwards.");
        }
        _lastObservedNowMicroseconds = nowMicroseconds;
    }

    private static long SaturatingAdd(long value, long increment) =>
        value > long.MaxValue - increment ? long.MaxValue : value + increment;
}
